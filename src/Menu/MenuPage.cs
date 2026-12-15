using System.Text;
using static DualSkillBar.GameMemory;

namespace DualSkillBar;

public sealed partial class Mod
{
    private void SyncPage(nint menu, uint character)
    {
        if (Id(PauseUI + 0x5a8) != character) return;
        bool secondary = menu == editing;
        SetCaption(menu, character, secondary);
        SetDiamond(character, secondary);
    }

    private unsafe void SetCaption(nint menu, uint character, bool secondary)
    {
        // MenuAbilityEquip's picker callback holds ControllerAbilityEquip.
        // Verify the binding in both directions before using its name label.
        if (Ref(menu + 0x360) != image + 0x6073C80) return;
        nint controller = Ref(menu + 0x368);
        if (controller == 0 || Ref(controller) != image + 0x60733F8 || Ref(controller + 0x1b0) != menu) return;
        nint label = Ref(controller + 0x1d0), manager = Ref(image + 0x7D28478);
        if (manager == 0 || label == 0 || Ref(label) != image + 0x5B95E58) return;

        // Use the game's original localized character name, not the mutable
        // text currently displayed. The setter copies this UTF-8 string view.
        nint* text = stackalloc nint[2];
        ((delegate* unmanaged<nint, nint*, uint, void>)(image + 0x2DBA70))(manager, text, character);
        if (text[0] == 0 || text[1] <= 0 || text[1] > 96) return;
        string name = Encoding.UTF8.GetString((byte*)text[0], (int)text[1]);
        // Resolve the same localization sample independently of the edited character.
        ((delegate* unmanaged<nint, nint*, uint, void>)(image + 0x2DBA70))(manager, text, 0x718E1A14);
        hintLanguage = text[0] != 0 && text[1] > 0 && text[1] <= 96
            ? Encoding.UTF8.GetString((byte*)text[0], (int)text[1]) : "";
        byte[] caption = Encoding.UTF8.GetBytes(MenuEditor.Caption(name, secondary, hintLanguage) + "\0");
        fixed (byte* data = caption)
        {
            text[0] = (nint)data;
            text[1] = caption.Length - 1;
            ((delegate* unmanaged<nint, nint*, uint, int, void>)(image + 0x2A53260))(label, text, EmptyTag, -1);
        }
    }

    private void SetDiamond(uint character, bool secondary)
    {
        // The lower diamond belongs to ControllerAbilityParameter, not to the
        // MenuAbilityEquip rows. Its four AbilityInfo components are also used
        // by the native selection animation. Keep their original slot numbers.
        nint controller = FindController(0x4669A1D8, 0x6075DC8);
        if (controller == 0 || Id(controller + 0x1c0) != character) return;
        nint panel = Ref(controller + 0x1b0);
        if (panel == 0) return;
        nint first = Ref(panel + 0x448), end = Ref(panel + 0x450);
        if (first == 0 || end - first != 4 * 0x20) return;
        Span<nint> views = stackalloc nint[4];
        Span<uint> tags = stackalloc uint[4];
        nint actor = Lookup(Ref(image + 0x7D28478) + 0xEDA98, character);
        if (actor == 0) return;
        Loadout current = preset;
        for (int i = 0; i < 4; i++)
        {
            nint view = Ref(first + i * 0x20 + 0x10);
            if (view == 0 || Ref(view) != image + 0x5FD91D8) return;
            views[i] = view;
            tags[i] = secondary ? current[i] : Id(actor + 0x59e4 + 4 * i);
            if (tags[i] == 0) return;
        }
        for (int i = 0; i < 4; i++) SetAbilityInfo(views[i], i, tags[i]);
    }
}
