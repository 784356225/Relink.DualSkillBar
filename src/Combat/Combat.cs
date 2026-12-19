using static DualSkillBar.KeysDown;

namespace DualSkillBar;

internal readonly record struct Ability(uint Tag, uint Action, float Seconds, int Stocks)
{
    internal bool Valid => Loadout.Valid(Tag) && Action is > 0 and < int.MaxValue &&
        Seconds is >= 0.001f and <= 3600 && Stocks is >= 1 and <= 128;
    internal int Duration => (int)MathF.Round(Seconds * 1000);
}

// One entry per character and skill, not one timer per physical button.
// Charges recover serially; moving a skill never grants a free refill.
internal sealed class Combat
{
    private readonly Chords chords = new();
    private readonly Dictionary<(uint, uint), long> fullAt = new();
    private readonly Dictionary<uint, Ability> skills = new();
    private KeysDown consumed;
    private long last = -1, expires, quietUntil, guardUntil, requestedAt;
    private uint pending;
    private Ability awaiting;
    // Chord expiration is real time. Cooldowns must not run through a
    // suspended player update, menu, or focus loss.
    private long lastUpdate = -1, suspended;
    internal void Advance(long now, bool playing)
    {
        if (lastUpdate >= 0 && now > lastUpdate && (!playing || now - lastUpdate > 100)) suspended += now - lastUpdate;
        lastUpdate = now;
    }

    internal bool Awaiting => awaiting.Valid;
    internal uint Owner { get; private set; }
    internal Loadout Slots { get; private set; } = Loadout.Empty;
    internal void Bind(uint owner, Loadout slots, ReadOnlySpan<Ability> abilities)
    {
        var old = Slots; uint oldOwner = Owner;
        Owner = owner;
        skills.Clear();
        foreach (var skill in abilities)
            if (skill.Valid && slots.Find(skill.Tag) >= 0) skills.TryAdd(skill.Tag, skill);
        Slots = slots;
        for (int i = 0; i < 4; i++) if (!skills.ContainsKey(slots[i])) Slots = Slots.Put(i, Loadout.Blank);
        if (old != Slots || oldOwner != owner) Reset();
    }

    internal void Reset()
    {
        pending = 0; awaiting = default; consumed = None; chords.Update(null);
        last = -1; guardUntil = quietUntil = 0;
    }

    internal float Progress(uint tag, long now)
    {
        if (!skills.TryGetValue(tag, out var skill)) return 0;
        long remaining = fullAt.GetValueOrDefault((Owner, tag)) - (now - suspended) - (long)(skill.Stocks - 1) * skill.Duration;
        return Math.Clamp(1f - remaining / (float)skill.Duration, 0f, 1f);
    }

    internal KeysDown Filter(KeysDown buttons, long now)
    {
        if (last < 0 || now - last > 100 || now < last) { chords.Update(null); consumed = None; pending = 0; guardUntil = 0; }
        last = now;
        var face = chords.Update(buttons);
        consumed &= buttons;
        if (face != None)
        {
            consumed |= face;
            uint tag = Slots[face];
            if (Progress(tag, now) >= 1 && now >= quietUntil && !awaiting.Valid)
            {
                pending = tag; expires = now + 75; guardUntil = now + 180;
            }
        }
        if ((buttons & RB) != 0) pending = 0;
        buttons &= ~consumed;
        if (now < guardUntil && (buttons & RB) == 0) buttons &= ~LB;
        return buttons;
    }

    internal Ability Take(long now)
    {
        uint tag = pending; pending = 0;
        if (now > expires || !skills.TryGetValue(tag, out var skill) || awaiting.Valid || Progress(tag, now) < 1) return default;
        awaiting = skill; requestedAt = now;
        return skill;
    }

    internal void Reject() { awaiting = default; guardUntil = 0; }
#if AI_SECONDARY
    // Each party member owns a separate Combat. Only Observe consumes a charge.
    internal bool AiReady(Ability skill, long now, bool full = false) =>
        !Awaiting && now >= quietUntil && skill.Valid && Progress(skill.Tag, now) >= 1 &&
        (!full || fullAt.GetValueOrDefault((Owner, skill.Tag)) <= now - suspended);

    internal void BeginAi(Ability skill, long now)
    {
        awaiting = skill;
        requestedAt = now;
    }
#endif
    internal void Observe(uint action, uint tag, long now, uint derivedFrom)
    {
        if (!awaiting.Valid) return;
        if (now - requestedAt > 500 || now < requestedAt) { Reject(); return; }
        if (awaiting.Action != action && awaiting.Tag != tag && awaiting.Action != derivedFrom) return;
        var key = (Owner, awaiting.Tag);
        fullAt[key] = Math.Max(fullAt.GetValueOrDefault(key), requestedAt - suspended) + awaiting.Duration;
        quietUntil = requestedAt + 250;
        awaiting = default;
    }
}
