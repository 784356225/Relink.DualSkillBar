using static DualSkillBar.GameMemory;

namespace DualSkillBar;

public sealed partial class Mod
{
    private enum AiStage { Available, InRange, Request, Direct, Execute }
    private const uint ActionKey = 0x536E5D0F, DistanceKey = 0x94E8C907;
    private readonly record struct Candidate(Ability Skill, int Slot, float Range);

    private nint Method(nint self, int offset)
    {
        nint function = Ref(Ref(self) + offset);
        return function >= image + 0x1000 && function < image + 0x4A68000 ? function : 0;
    }

    // CB4F00 reads the owner handle and the range only. Use a local view so
    // checking secondary candidates cannot change a live behavior tree node.
    private unsafe bool InRange(int index, float distance)
    {
        if (!float.IsFinite(distance) || distance < 0) return false;
        nint handle = image + 0x712F900 + 24 * index;
        if (Id(handle) == 0) return false;
        long* view = stackalloc long[12];
        for (int i = 0; i < 3; ++i) view[2 + i] = Ref(handle + 8 * i);
        *(float*)((byte*)view + 0x4C) = distance;
        return ((delegate* unmanaged<nint, byte>)(image + 0xCB4F00))((nint)view) != 0;
    }

    private unsafe bool EligibleAi(AiMember member, int index, nint actor, nint table, int slot,
        AiStage stage, uint mask, nint node, bool full, long now, out Candidate result)
    {
        result = default;
        var skill = member.Abilities[slot];
        if (!member.Timer.AiReady(skill, now, full) || !IsLearned(member.Identity.Owner, skill.Tag)) return false;
        nint row = table + member.Rows[slot] * 0x358;
        if (NativeActor.ActionTag(row) != skill.Tag || NativeActor.ReadAbility(row, skill.Tag) != skill ||
            Id(actor + 0x1BA50) == skill.Action || Id(actor + 0x1BAFC) == skill.Action ||
            NativeActor.ActionTag(actor + 0x1BA48) == skill.Tag) return false;
        // A non-equipped skill must map to the game's unmapped action case.
        for (int button = 0; button < 14; button++)
            if (Id(actor + 0x1B628 + 8 * button) == skill.Action) return false;
        nint component = actor + 0x3340;
        nint check = Method(component, 0x50);
        if (check == 0 || Method(component, 0x10) != image + 0x9CC860 ||
            ((delegate* unmanaged<nint, uint, byte>)check)(component, skill.Action) == 0) return false;
        if (stage == AiStage.Direct && (Id(node + 0x5A) & 255) != 0)
        {
            if (Id(node + 0x3C) != skill.Action) return false;
        }
        else if (stage != AiStage.Execute)
        {
            nint match = Method(actor, 0x6A0);
            if (match == 0 || ((delegate* unmanaged<nint, nint, uint, byte>)match)(actor, row, mask) == 0) return false;
        }
        if (stage == AiStage.Direct)
        {
            // Slot-independent part of 1FEC910. Check the actual secondary
            // action record instead of indexing the primary button array.
            nint status = Ref(actor + 0x3278);
            if (status == 0 || !TryId(status + 0x454, out uint timer)) return false;
            if ((BitConverter.UInt32BitsToSingle(timer) > 0 || (Id(status + 0x469) & 255) == 0) &&
                (Id(row + 0x40) & 0x40) == 0 && Id(row + 0xC) != 0x2C) return false;
        }
        float range = BitConverter.UInt32BitsToSingle(Id(row + 0x80));
        if (!float.IsFinite(range)) return false;
        if ((stage == AiStage.InRange || (stage == AiStage.Direct && (Id(node + 0x55) & 255) != 0)) &&
            !InRange(index, range)) return false;
        result = new(skill, slot, range);
        return true;
    }

    private static float PrimarySeconds(nint table, int count, uint id, bool byTag)
    {
        for (int i = 0; i < count; ++i)
        {
            nint row = table + i * 0x358;
            if ((byTag ? NativeActor.ActionTag(row) : Id(row + 8)) == id)
                return BitConverter.UInt32BitsToSingle(Id(row + 0x58));
        }
        return float.NaN;
    }

    // Called at the two post-filter sites. Never append to a native four-entry
    // buffer. If the larger pool picks a primary, route the original draw to
    // that same primary by adjusting only the transient list of eligible IDs.
    private unsafe bool ChooseAi(AiMember member, int index, nint actor, nint table, long now,
        AiStage stage, uint mask, nint node, nint begin, nint end, nint tags, nint board, bool full)
    {
        if (end < begin || end - begin > 16 || ((end - begin) & 3) != 0 || (begin == 0 && end != 0)) return false;
        int n = (int)(end - begin) / 4;
        Span<Candidate> extra = stackalloc Candidate[4];
        int added = 0;
        for (int slot = 0; slot < 4; ++slot)
        {
            // BEDC00's +718 exemption takes a native button (5..8). An extra
            // ability has no such button, so keep the requested full-charge rule.
            if (!EligibleAi(member, index, actor, table, slot, stage, mask, node, full, now, out var entry)) continue;
            if (stage is AiStage.Available or AiStage.InRange) return true;
            extra[added++] = entry;
        }
        if (added == 0 || !TryId(image + 0x7CB27A4, out uint mode) || mode > 1) return false;
        bool byTag = stage == AiStage.Request;
        Span<float> seconds = stackalloc float[8];
        for (int i = 0; i < n; i++)
        {
            if (!TryId(begin + i * 4, out uint value)) return false;
            int j = byTag ? (int)value : (int)value - 5;
            if ((uint)j >= 4) return false;
            if (mode == 0) continue;
            uint id = byTag ? Id(tags + 0x34 + j * 4) : member.Binding.Primary[j];
            seconds[i] = PrimarySeconds(table, member.Binding.Count, id, byTag);
            if (!float.IsFinite(seconds[i])) return false;
        }
        for (int j = 0; j < added; ++j) seconds[n + j] = extra[j].Skill.Seconds;
        if (!TryId(actor + 0x43D8, out uint seed)) return false;
        uint draw = AiChoice.Next(seed);
        int pick = AiChoice.Pick(mode, draw, seconds[..(n + added)], n);
        if (pick < n)
        {
            if (pick >= 0 && mode == 0)
            {
                int native = AiChoice.Index(draw, n);
                if (native != pick) ((uint*)begin)[native] = ((uint*)begin)[pick];
            }
            return false;
        }
        var selected = extra[pick - n];
        if (byTag)
        {
            if (board == 0) return false;
            ((delegate* unmanaged<nint, uint, uint, void>)(image + 0xC7B720))(board, ActionKey, selected.Skill.Action);
            ((delegate* unmanaged<nint, uint, float, void>)(image + 0xC7BC30))(board, DistanceKey, selected.Range);
            member.Requested = (selected.Skill, selected.Slot, now);
        }
        else
        {
            nint control = actor + 0x3268, ready = Method(control, 0x98);
            if (ready == 0 || ((delegate* unmanaged<nint, byte>)ready)(control) == 0) return false;
            DispatchAi(member, actor, selected, now, node);
        }
        // Native selection is skipped only for a secondary result.
        if (mode == 0 && Id(actor + 0x43D8) == seed) *(uint*)(actor + 0x43D8) = draw;
        return true;
    }

    private void DispatchAi(AiMember member, nint actor, Candidate selected, long now, nint node)
    {
        member.Requested = default;
        member.Timer.BeginAi(selected.Skill, now);
        // The reservation prevents another cast while native code runs. The
        // leader timer is also the input/HUD lock, so don't hold it here.
        bool leader = member.Timer == gate;
        if (leader) Monitor.Exit(gate);
        bool accepted;
        try { accepted = SubmitAi(actor, selected, node); }
        finally { if (leader) Monitor.Enter(gate); }
        if (member.Identity.Actor != actor || !member.Timer.Awaiting) return;
        if (!accepted) member.Timer.Reject();
        else ConfirmAi(member, actor, Environment.TickCount64);
    }

    private unsafe bool SubmitAi(nint actor, Candidate selected, nint node)
    {
        if (node == 0) return InvokeAbility(actor, selected.Skill);
        // The direct AI submitter reads the owner handle and the action.
        // 9 is the native fallback in A0B1F0 for an unmapped action. Never
        // feed it to native slot/charge checks (they alias primary slot 0).
        byte* view = stackalloc byte[0x60];
        Buffer.MemoryCopy((void*)node, view, 0x60, 0x60);
        *(uint*)(view + 0x3C) = selected.Skill.Action;
        *(uint*)(view + 0x40) = 9;
        *(float*)(view + 0x4C) = selected.Range;
        ((delegate* unmanaged<nint, void>)(image + 0xCB4CE0))((nint)view);
        return true;
    }
}
