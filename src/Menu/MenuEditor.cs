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

    // Localized display name only. Never append to a previously decorated label.
    internal static string Caption(string name, bool secondary, string locale) => locale switch
    {
        "圣德芬" => name + (secondary ? " · 副栏" : " · 主栏"),
        "聖德芬" => name + (secondary ? " · 副欄" : " · 主欄"),
        _ => name + (secondary ? " · II" : " · I")
    };

    // Native visual order after the game sorts confirm / back for the device.
    internal static bool IsAbilityFooter(ReadOnlySpan<uint> tags) => tags.Length == 4 &&
        tags[0] == 0x9D421D16 && tags[1] == 0xA5B6BF75 &&
        (tags[2], tags[3]) is (0x5978DA86, 0x5A901832) or (0x5A901832, 0x5978DA86);

    internal static ReadOnlySpan<byte> SwitchHint(string name) => name switch
    {
        "圣德芬" => "切换主副栏"u8,
        "聖德芬" => "切換主副欄"u8,
        _ => "Switch bars"u8
    };

    // AbilityInfo takes a bool followed by the native diamond index (not the
    // skill ID). The index controls the left/top/right/bottom key indicator.
    internal static long DisplayOptions(int slot, bool equipped) => (equipped ? 1L : 0L) | ((long)slot << 32);
}
