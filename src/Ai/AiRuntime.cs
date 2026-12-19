using static DualSkillBar.GameMemory;

namespace DualSkillBar;

internal sealed class AiMember
{
    internal readonly Combat Timer = new();
    internal readonly Ability[] Abilities = new Ability[4];
    internal readonly int[] Rows = new int[4];
    internal (nint Actor, uint Owner, nint Entity, nint Generation) Identity;
    internal (nint Table, int Count, Loadout Equipped, Loadout Active, Loadout Primary, Loadout Saved) Binding;
    internal long RefreshAt, Seen;
    internal (Ability Skill, int Slot, long Started) Requested;
    internal bool Busy;
}

public sealed partial class Mod
{
    private readonly AiMember[] party = [new(), new(), new(), new()];
    private volatile bool aiEnabled;

    // Steam 2.1.1 party handles at 712F900, followed by the four actor pointers.
    // Never classify arbitrary non-controlled actors (e.g. quest NPCs) as allies.
    private int PartyIndex(nint actor)
    {
        if (actor == 0 || failed || !Offline()) return -1;
        nint leader = Ref(image + 0x712F908);
        nint manual = Ref(leader + 0x70);
        if (manual == 0 || manual == actor) return -1;
        for (int i = 0; i < 4; i++)
        {
            if (Ref(image + 0x712F960 + 8 * i) != actor) continue;
            nint entity = Ref(image + 0x712F908 + 24 * i);
            if (entity != leader && NativeActor.IsControlled(entity, actor)) return i;
        }
        return -1;
    }

    private bool AiPlaying() => aiEnabled && !failed && !insideEditor && !pickerVisible && Focused();

    private void TickAi(nint actor, long now)
    {
        try
        {
            if (!aiEnabled) return;
            int i = PartyIndex(actor);
            if (i < 0) return;
            var member = party[i];
            if (!Monitor.TryEnter(member)) return;
            try
            {
                if (member.Busy) return;
                uint owner = NativeActor.Owner(actor);
                if (!Loadout.Valid(owner)) return;
                nint handle = image + 0x712F900 + 24 * i;
                var identity = (actor, owner, Ref(handle + 8), Ref(handle + 16));
                if (member.Identity != identity)
                {
                    member.Identity = identity;
                    member.Binding = default;
                    member.Timer.Reset();
                    member.Requested = default;
                }
                bool playing = AiPlaying();
                member.Timer.Advance(now, playing);
                ConfirmAi(member, actor, now);
                if (!playing || now - member.Seen > 200)
                {
                    member.Requested = default;
                    member.RefreshAt = 0;
                }
                member.Seen = playing ? now : 0;
                if (playing) RefreshAi(member, actor, owner, now);
            }
            finally { Monitor.Exit(member); }
        }
        catch (Exception) { aiEnabled = false; }
    }

    private void RefreshAi(AiMember member, nint actor, uint owner, long now)
    {
        if (!profiles.TryGet(owner, out var saved) || saved == Loadout.Empty ||
            !NativeActor.TryTable(actor, out var table, out int count))
        {
            member.Requested = default;
            member.RefreshAt = 0;
            return;
        }
        var equipped = NativeActor.Equipped(actor);
        var active = NativeActor.Current(actor);
        var primary = NativeActor.PrimaryActions(actor);
        var next = (table, count, equipped, active, primary, saved);
        if (member.Binding == next && now < member.RefreshAt) return;
        if (member.Binding != next)
        {
            member.Requested = default;
            member.Timer.Reset();
        }
        var slots = NativeActor.Eligible(saved, equipped, active);
        Array.Clear(member.Abilities);
        // Cache row indices only. The live actor supplies the current table on every use.
        for (int j = 0; j < count; j++)
        {
            nint row = table + j * 0x358;
            uint tag = NativeActor.ActionTag(row);
            int slot = slots.Find(tag);
            if (slot < 0 || member.Abilities[slot].Tag != 0) continue;
            var skill = NativeActor.ReadAbility(row, tag);
            member.Rows[slot] = j;
            member.Abilities[slot] = skill;
        }
        for (int j = 0; j < 4; ++j)
        {
            var skill = member.Abilities[j];
            if (!skill.Valid || primary.Find(skill.Action) >= 0 || !IsLearned(owner, skill.Tag))
                member.Abilities[j] = default;
        }
        member.Timer.Bind(owner, slots, member.Abilities);
        member.Binding = next;
        member.RefreshAt = now + 500;
    }

    private static void ConfirmAi(AiMember member, nint actor, long now)
    {
        if (!member.Timer.Awaiting) return;
        nint current = actor + 0x1BA48;
        if (TryId(current + 8, out uint action))
            member.Timer.Observe(action, NativeActor.ActionTag(current), now, Id(current + 0xB4));
    }
}
