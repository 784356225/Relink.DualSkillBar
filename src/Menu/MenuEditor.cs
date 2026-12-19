namespace DualSkillBar;

internal sealed class MenuEditor
{
    private bool armed;
    internal bool Toggle(bool available, bool f, bool r3)
    {
        bool down = f || r3;
        bool press = available && down && armed;
        armed = available && !down;
        return press;
    }

    // Native visual order after the game sorts confirm / back for the device.
    internal static bool IsAbilityFooter(ReadOnlySpan<uint> tags) => tags.Length == 4 &&
        tags[0] == 0x9D421D16 && tags[1] == 0xA5B6BF75 &&
        (tags[2], tags[3]) is (0x5978DA86, 0x5A901832) or (0x5A901832, 0x5978DA86);

    // AbilityInfo takes a bool followed by the native diamond index (not the
    // skill ID). The index controls the left/top/right/bottom key indicator.
    internal static long DisplayOptions(int slot, bool equipped) => (equipped ? 1L : 0L) | ((long)slot << 32);
}
