using System.Buffers.Binary;
using System.Numerics;
using static DualSkillBar.GameMemory;

namespace DualSkillBar;

internal static class NativeActor
{
    internal static uint Owner(nint actor) => Id(actor + 0x1AED0);
    internal static Loadout Equipped(nint actor) => new(Id(actor + 0x1AEB4), Id(actor + 0x1AEB8),
                                                       Id(actor + 0x1AEBC), Id(actor + 0x1AEC0));
    internal static bool Offline(nint manager) => manager != 0 && TryId(manager + 4, out var mode) && mode < 3;
    internal static bool IsControlled(nint entity, nint actor) =>
        actor != 0 && entity != 0 && Ref(entity + 0x70) == actor && Ref(actor + 0x1320) == actor && Ref(actor + 0x3350) == actor;

    internal static Loadout Eligible(Loadout saved, Loadout equipped, Loadout active)
    {
        var result = saved;
        for (int i = 0; i < 4; i++)
            if (equipped.Find(saved[i]) >= 0 || active.Find(saved[i]) >= 0) result = result.Put(i, Loadout.Blank);
        return result;
    }

    // ActionInfo contains a zero-terminated AB_PLxxxx_nn string. Reproduce
    // the short-key path of the game's hash; no game calls during enumeration.
    private static uint Tag(ReadOnlySpan<byte> key)
    {
        if (key.Length != 12 || !key.StartsWith("AB_PL"u8) || key[9] != '_') return 0;
        unchecked
        {
            uint h = 0x178a54a4 + 12;
            for (int i = 0; i < 12; i += 4)
                h = BitOperations.RotateLeft(h + BinaryPrimitives.ReadUInt32LittleEndian(key[i..]) * 0xC2B2AE3Du, 17) * 0x27D4EB2Fu;
            h = (h ^ (h >> 15)) * 0x85EBCA77u;
            h = (h ^ (h >> 13)) * 0xC2B2AE3Du;
            return h ^ (h >> 16);
        }
    }

    internal static uint ActionTag(nint record)
    {
        Span<byte> key = stackalloc byte[16];
        BinaryPrimitives.WriteInt64LittleEndian(key, Ref(record + 0x10));
        if (!key.StartsWith("AB_PL"u8)) return 0;
        BinaryPrimitives.WriteInt64LittleEndian(key[8..], Ref(record + 0x18));
        return key[12] == 0 ? Tag(key[..12]) : 0;
    }

    internal static bool TryTable(nint actor, out nint first, out int count)
    {
        nint table = Ref(actor + 0x15380);
        first = Ref(table); nint bytes = Ref(table + 8) - first;
        count = 0;
        if (table == 0 || first == 0 || bytes <= 0 || bytes > 2048 * 0x358 || bytes % 0x358 != 0) return false;
        count = (int)(bytes / 0x358);
        return true;
    }

#if AI_SECONDARY
    internal
#else
    private
#endif
    static Ability ReadAbility(nint row, uint tag) => new(tag, Id(row + 8),
        BitConverter.UInt32BitsToSingle(Id(row + 0x58)), (int)Id(row + 0x50));

    // UseAbilityAction selects the FIRST matching tag, not the lowest action
    // number. Preserve that rule for chains, variants and follow-up attacks.
    internal static void Resolve(nint first, int count, Loadout slots, Span<Ability> output, Span<int> rows = default)
    {
        output.Clear();
        if (slots == Loadout.Empty) return;
        for (int i = 0; i < count; i++)
        {
            nint row = first + i * 0x358;
            uint tag = ActionTag(row);
            int slot = slots.Find(tag);
            if (slot < 0 || output[slot].Tag != 0) continue;
            output[slot] = ReadAbility(row, tag);
            if (!rows.IsEmpty) rows[slot] = i;
        }
    }

    internal static Loadout Current(nint actor)
    {
        var active = Loadout.Empty;
        for (int i = 0; i < 4; i++)
        {
            nint slot = actor + 0x3358 + 80 * i;
            if ((Id(slot + 0x34) & 255) == 1) active = active.Put(i, Id(slot + 0x38));
        }
        return active;
    }

    internal static Loadout PrimaryActions(nint actor) => new(Id(actor + 0x1B650), Id(actor + 0x1B658),
        Id(actor + 0x1B660), Id(actor + 0x1B668));
    internal static bool OccupiesPrimary(nint actor, uint action)
    {
        return PrimaryActions(actor).Find(action) >= 0;
    }
}
