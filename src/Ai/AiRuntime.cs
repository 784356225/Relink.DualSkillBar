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

    // 1C7EE8D sets +11 for either assist mode and +12 for Full Assist.
    // Mirror the combat exclusions at 9ED7A6 and the full-AI flag at 9EDAD2.
    // The saved preference alone can remain enabled in restricted quests.
    private bool FullAssist()
    {
        nint flags = Ref(image + 0x712BEA0);
        return flags != 0 && TryId(flags + 0x11, out uint mode) && (mode & 0x101) == 0x101 &&
            TryId(flags + 1, out uint first) && (first & 1) == 0 &&
            TryId(flags + 0x1E, out uint second) && (second & 1) == 0 &&
            TryId(flags + 0xB, out uint third) && (third & 1) == 0;
    }

    // Steam 2.1.1 party handles at 712F900, followed by the four actor pointers.
    // Never classify arbitrary non-controlled actors (e.g. quest NPCs) as allies.
    private int PartyIndex(nint actor)
    {
        if (actor == 0 || failed || !Offline()) return -1;
        nint leader = Ref(image + 0x712F908);
        nint manual = Ref(leader + 0x70);
        if (manual == 0) return -1;
        if (manual == actor)
            return Ref(image + 0x712F960) == actor && NativeActor.IsControlled(leader, actor) && FullAssist() ? 0 : -1;
        for (int i = 1; i < 4; i++)
        {
            if (Ref(image + 0x712F960 + 8 * i) != actor) continue;
            nint entity = Ref(image + 0x712F908 + 24 * i);
            if (entity != leader && NativeActor.IsControlled(entity, actor)) return i;
        }
        return -1;
    }

    private bool AiPlaying() => aiEnabled && !failed && !insideEditor && !pickerVisible && Focused();

    // PlayerRuntime already advanced the clock, validated the loadout and
    // confirmed casts. Publish that same snapshot to the AI under gate.
    private void UpdateLeaderAi(long now)
    {
        var member = party[0];
        if (!aiEnabled || gate.Slots == Loadout.Empty || !FullAssist())
        {
            member.Seen = 0;
            member.Requested = default;
            return;
        }
        var identity = (binding.Actor, binding.Owner, Ref(image + 0x712F908), Ref(image + 0x712F910));
        if (member.Identity != identity || now - member.Seen > 200 || gate.ManualBusy)
            member.Requested = default;
        member.Identity = identity;
        member.Binding = (binding.Table, binding.Count, binding.Equipped, binding.Active, binding.PrimaryIds, binding.Saved);
        member.RefreshAt = nextCheck;
        member.Seen = now;
    }

    private void TickAi(nint actor, long now)
    {
        try
        {
            if (!aiEnabled) return;
            int i = PartyIndex(actor);
            if (i <= 0) return; // Slot zero is updated by UpdateLeaderAi.
            var member = party[i];
            if (!Monitor.TryEnter(member.Timer)) return;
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
            finally { Monitor.Exit(member.Timer); }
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
        NativeActor.Resolve(table, count, slots, member.Abilities, member.Rows);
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
