namespace DualSkillBar;

// Canonical order everywhere is the game's left, top, right, bottom (X/Y/B/A).
// A tag is an opaque uint, never a skill number, bit position, or array length.
internal readonly record struct Loadout(uint Left, uint Top, uint Right, uint Bottom)
{
    internal const uint Blank = 0x887AE0B0;
    internal static readonly Loadout Empty = new(Blank, Blank, Blank, Blank);
    internal static bool Valid(uint tag) => tag is not (0 or Blank or uint.MaxValue);
    internal uint this[int i] => i switch { 0 => Left, 1 => Top, 2 => Right, 3 => Bottom, _ => 0 };
    internal uint this[KeysDown button] => button switch
    {
        KeysDown.X => Left,
        KeysDown.Y => Top,
        KeysDown.B => Right,
        KeysDown.A => Bottom,
        _ => 0
    };
    internal int Find(uint tag)
    {
        if (Valid(tag)) for (int i = 0; i < 4; i++) if (this[i] == tag) return i;
        return -1;
    }

    internal Loadout Put(int i, uint tag) => i switch
    {
        0 => this with { Left = tag },
        1 => this with { Top = tag },
        2 => this with { Right = tag },
        3 => this with { Bottom = tag },
        _ => this
    };
    internal Loadout Swap(int i, int j) => (uint)i < 4 && (uint)j < 4 ? Put(i, this[j]).Put(j, this[i]) : this;
    internal Loadout Select(int i, uint tag, Loadout primary, IReadOnlySet<uint> learned)
    {
        if ((uint)i >= 4 || !Valid(tag) || primary.Find(tag) >= 0 || !learned.Contains(tag)) return this;
        int j = Find(tag);
        return j < 0 ? Put(i, tag) : Swap(i, j);
    }

    internal Loadout Active(Loadout primary, IReadOnlySet<uint> learned)
    {
        var result = Empty;
        for (int i = 0; i < 4; i++)
            if (Find(this[i]) == i) result = result.Select(i, this[i], primary, learned);
        return result;
    }

    // Editing an unrelated slot must not delete a temporarily hidden skill.
    internal Loadout ApplyChanges(Loadout visible, Loadout edited)
    {
        var result = this;
        for (int i = 0; i < 4; i++) if (visible[i] != edited[i]) result = result.Put(i, edited[i]);
        return result;
    }

    internal int Exclusions(Span<uint> output, uint current, int available)
    {
        int count = 0;
        for (int i = 0; i < 4; i++) if (Find(this[i]) == i) output[count++] = this[i];
        if (Valid(current) && available > 1) output[count++] = current;
        return count;
    }
}
