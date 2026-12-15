using System.Runtime.InteropServices;

namespace DualSkillBar;

// Only the four hashes consumed by the game's command-guide row refresh.
// Native order is left, top, RIGHT, BOTTOM. The preset uses the same order.
[StructLayout(LayoutKind.Explicit, Size = 0x44)]
internal struct GuideSlots
{
    [FieldOffset(0x34)] internal uint Left;
    [FieldOffset(0x38)] internal uint Top;
    [FieldOffset(0x3c)] internal uint Right;
    [FieldOffset(0x40)] internal uint Bottom;

    internal void Set(Loadout slots) { Left = slots.Left; Top = slots.Top; Right = slots.Right; Bottom = slots.Bottom; }
}

internal readonly record struct GuideRows(nint Left, nint Top, nint Right, nint Bottom)
{
    internal int Index(nint row) => row == 0 ? -1 : row == Left ? 0 : row == Top ? 1 : row == Right ? 2 : row == Bottom ? 3 : -1;
}
