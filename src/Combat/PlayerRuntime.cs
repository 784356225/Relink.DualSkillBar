using static DualSkillBar.GameMemory;

namespace DualSkillBar;

public sealed partial class Mod
{
    // Identity tokens are compared only. All dereferences use the current
    // actor callback, never an actor retained from a previous scene.
    private (nint Actor, uint Owner, nint Table, int Count, Loadout Equipped, Loadout Active, Loadout PrimaryIds, Loadout Saved) binding;
    private long nextCheck;
    private bool Offline()
    {
        // Reject unreadable/unknown modes.
        nint manager = Ref(image + 0x7D596B0);
        return NativeActor.Offline(manager);
    }

    private bool Manual(nint actor)
    {
        nint entity = Ref(image + 0x712F908);
        return NativeActor.IsControlled(entity, actor) && Offline() && !insideEditor && !pickerVisible && Focused();
    }

    private void UpdatePlayer(nint actor)
    {
        playerTick!.OriginalFunction(actor);
        long now = Environment.TickCount64;
#if AI_SECONDARY
        if (!failed && actor != 0 && Ref(Ref(image + 0x712F908) + 0x70) != actor)
        {
            TickAi(actor, now);
            return;
        }
#endif
        if (failed || actor == 0 || Ref(Ref(image + 0x712F908) + 0x70) != actor) return;
        try
        {
            Ability request;
            int slot;
            lock (gate)
            {
                if (!Manual(actor) || !RefreshCombat(actor, now))
                {
                    gate.Advance(now, false);
                    Volatile.Write(ref activeUntil, 0);
                    nextCheck = 0;
                    ResetInput();
                    return;
                }
                gate.Advance(now, true);
                if (now > activeUntil) ResetInput();
                Volatile.Write(ref activeUntil, now + 100);
                Confirm(actor, now);
#if AI_SECONDARY
                UpdateLeaderAi(now);
#endif
                request = gate.Take(now);
                if (!request.Valid) return;
                if (!CanDispatch(actor, request)) { gate.Reject(); return; }
                slot = gate.Slots.Find(request.Tag);
            }
            // Never hold the input/HUD lock across a call back into the game.
            bool accepted = InvokeAbility(actor, request, slot);
            lock (gate)
            {
                if (binding.Actor != actor || !gate.Awaiting) return;
                if (!accepted) { gate.Reject(); return; }
                Confirm(actor, now);
            }
        }
        catch (Exception) { failed = true; }
    }

    private void Confirm(nint actor, long now)
    {
        if (!gate.Tracking) return;
        uint action = Id(actor + 0x1BA50), tag = NativeActor.ActionTag(actor + 0x1BA48);
        // Untagged follow-ups can replace the initiating action within one frame.
        gate.ObservePlayer(action, tag, Id(actor + 0x1BA48 + 0xB4), Id(actor + 0x1BDA0), now);
    }

    private bool RefreshCombat(nint actor, long now)
    {
        uint owner = NativeActor.Owner(actor);
        if (!Loadout.Valid(owner) || !NativeActor.TryTable(actor, out var table, out int count)) return false;
        var selected = NativeActor.Equipped(actor);
        var current = NativeActor.Current(actor);
        if (!profiles.TryGet(owner, out var saved)) return false;
        var primaryIds = NativeActor.PrimaryActions(actor);
        var next = (actor, owner, table, count, selected, current, primaryIds, saved);
        if (binding == next && now < nextCheck) return true;
        var slots = NativeActor.Eligible(saved, selected, current);
        // A form change can replace the four actions independently of the
        // user's primary loadout. Never make a second copy of an active skill.
        for (int i = 0; i < 4; i++)
        {
            uint tag = slots[i];
            if (!IsLearned(owner, tag))
                slots = slots.Put(i, Loadout.Blank);
        }
        Span<Ability> abilities = stackalloc Ability[4];
#if AI_SECONDARY
        NativeActor.Resolve(table, count, slots, abilities, party[0].Rows);
#else
        NativeActor.Resolve(table, count, slots, abilities);
#endif
        for (int i = 0; i < 4; i++)
            if (abilities[i].Valid && primaryIds.Find(abilities[i].Action) >= 0) abilities[i] = default;
        // Never carry a queued cast over a form change, but do not flicker
        // the held guide or discard its independent cooldowns for this actor.
        if (binding != next) ResetInput(keepGuide: actor == binding.Actor && owner == binding.Owner);
        gate.Bind(owner, slots, abilities);
#if AI_SECONDARY
        abilities.CopyTo(party[0].Abilities);
#endif
        binding = next;
        nextCheck = now + 500;
        return true;
    }

    private bool CanDispatch(nint actor, Ability ability)
    {
        if (!Manual(actor) || NativeActor.Owner(actor) != gate.Owner || !IsLearned(gate.Owner, ability.Tag) ||
            NativeActor.Equipped(actor).Find(ability.Tag) >= 0 || NativeActor.Current(actor).Find(ability.Tag) >= 0 ||
            NativeActor.OccupiesPrimary(actor, ability.Action) || Id(actor + 0x1BA50) == ability.Action ||
            Id(actor + 0x1BA48 + 0xB4) == ability.Action || NativeActor.ActionTag(actor + 0x1BA48) == ability.Tag || !NativeActor.TryTable(actor, out var first, out int count)) return false;
        // Revalidate the actual record immediately before the synchronous request.
        Span<Ability> resolved = stackalloc Ability[4];
        NativeActor.Resolve(first, count, gate.Slots, resolved);
        int slot = gate.Slots.Find(ability.Tag);
        return slot >= 0 && resolved[slot] == ability;
    }

    private unsafe bool InvokeAbility(nint actor, Ability skill, int slot = -1)
    {
        // PlayerCheckCanUseAbilityCondition (2239871): ask this character's
        // ability component about the action ID, not a borrowed primary slot.
        nint component = actor + 0x3340, vtable = Ref(component);
        nint check = Ref(vtable + 0x50);
        if (Ref(vtable + 0x10) != image + 0x9CC860 || check < image + 0x1000 || check >= image + 0x4A68000 ||
            ((delegate* unmanaged<nint, uint, byte>)check)(component, skill.Action) == 0) return false;
        // AI has no physical input. Preserve its original tag dispatch.
        if (slot < 0) return ((delegate* unmanaged<nint, uint, byte>)(image + 0xA0B1F0))(actor, skill.Tag) != 0;

        // A0B1F0 would infer slot 9 for an unequipped ability. Its input
        // is 0x7FFF. Use the same dispatch as 1FEC7AB with the actual slot
        // so charge and combo checks read 15/18/16/17 from the player sample.
        return ((delegate* unmanaged<nint, uint, int, byte, byte, byte>)(image + 0x9DBC70))
            (actor, skill.Action, slot + 5, 0, 1) != 0;
    }
}
