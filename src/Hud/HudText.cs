using System.Text;

namespace DualSkillBar;

// The game supplies localized character and skill names. Only these labels are ours.
internal sealed class HudText(string primary, string secondary, string switchHint)
{
    internal static readonly HudText English = new("Primary", "Secondary", "Switch Bars");
    private static readonly HudText SimplifiedChinese = new("主栏", "副栏", "切换主副栏");
    private static readonly HudText TraditionalChinese = new("主欄", "副欄", "切換主副欄");

    // Indices in the game's display-language table (not Steam language IDs).
    internal static HudText ForLanguage(byte language) => language switch
    {
        1 => English,
        7 => SimplifiedChinese,
        8 => TraditionalChinese,
        _ => English
    };

    internal string Caption(string name, bool isSecondary) =>
        name + " · " + (isSecondary ? secondary : primary);

    // The native string view excludes the trailing NUL from its byte count.
    private readonly byte[] hint = Encoding.UTF8.GetBytes(switchHint + "\0");
    internal ReadOnlySpan<byte> SwitchHint => hint.AsSpan(0, hint.Length - 1);
}
