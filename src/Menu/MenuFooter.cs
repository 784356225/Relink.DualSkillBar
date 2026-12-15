using Reloaded.Hooks.Definitions;
using SharedHooks = Reloaded.Hooks.ReloadedII.Interfaces.IReloadedHooks;
using static DualSkillBar.GameMemory;

namespace DualSkillBar;

public sealed partial class Mod
{
    private IHook<MenuSlot>? layoutFooter;
    private bool hintAvailable, hintFailed;
    private string hintLanguage = "";

    private void EnableFooter(SharedHooks hooks)
    {
        layoutFooter = hooks.CreateHook<MenuSlot>(FinishFooter, image + 0x23AF6E0);
        layoutFooter.Activate();
        Log("Ability footer enabled");
    }

    // The pause UI hides every slot, repopulates the active guides and then
    // calls ControllerFrameFooter's layout method. Decorate only this render;
    // the next native pass resets the slots, including on picker/party changes.
    private void FinishFooter(nint footer, int type)
    {
        layoutFooter!.OriginalFunction(footer, type);
        if (!hintAvailable || hintFailed || failed || pickerVisible) return;
        try
        {
            if (Ref(footer) == image + 0x5ACC118) DrawHint(footer);
        }
        catch (Exception e)
        {
            hintFailed = true;
            Log("Ability footer disabled: " + e.GetType().Name);
        }
    }

    private static int GuideCount(nint vector)
    {
        nint begin = Ref(vector), length = Ref(vector + 8) - begin;
        return begin != 0 && length > 0 && length <= 16 * 32 && length % 32 == 0 ? (int)length / 32 : 0;
    }

    private unsafe void DrawHint(nint footer)
    {
        if (GuideCount(footer + 0x248) < 5) return;
        nint entries = Ref(footer + 0x248);
        Span<nint> guides = stackalloc nint[5];
        Span<uint> tags = stackalloc uint[4];
        for (int i = 0; i < guides.Length; ++i)
        {
            nint entry = entries + i * 32, obj = Ref(entry + 8), guide = Ref(entry + 16);
            if (obj == 0 || guide == 0 || Ref(guide) != image + 0x5ACCF58) return;
            if (((Id(obj + 0x1D0) & 0x100) != 0) != (i < 4)) return;
            guides[i] = guide;
            if (i < 4) tags[i] = Id(guide + 0x1A0);
        }
        if (!MenuEditor.IsAbilityFooter(tags)) return;

        nint input = Ref(image + 0x7D2AD10);
        if (input == 0 || Id(input + 0x1500) > 1 || Ref(image + 0x7D1BA18) == 0) return;
        bool keyboard = Id(input + 0x1500) == 1;
        nint first = guides[0], icons = Ref(first + 0x40), labels = Ref(first + 0x70);
        int iconCount = GuideCount(first + 0x40), labelCount = GuideCount(first + 0x70);
        if (iconCount == 0 || labelCount == 0) return;
        nint keyboardAtlas = 0;
        if (keyboard)
        {
            nint node = LookupNode(image + 0x74B7D08, Id(image + 0x70A9B88));
            if (node == 0) return;
            keyboardAtlas = node + 0x20;
        }
        // Validate all bindings before changing any visible element. Only the
        // sprites change; don't remap a game action or edit a shared definition.
        Span<nint> sprites = stackalloc nint[iconCount];
        for (int i = 0; i < iconCount; i++)
        {
            nint icon = Ref(icons + i * 32 + 16);
            if (icon == 0 || Ref(icon) != image + 0x6254DE8 || Ref(icon + 0x60) == 0) return;
            // Native keyboard atlas F=5; controller atlas right stick click=15.
            sprites[i] = Sprite(keyboard ? keyboardAtlas : Ref(icon + 0x58), keyboard ? 5 : 15);
            if (sprites[i] == 0) return;
        }
        for (int i = 0; i < labelCount; i++)
            if (Ref(Ref(labels + i * 32 + 16)) != image + 0x5B95E58) return;

        // The native guide strip is right-aligned, with slot zero leftmost.
        // Keep the game's four labels, key bindings and confirm/back ordering.
        Visible(Ref(entries + 4 * 32 + 8), true);
        for (int i = 4; i > 0; --i)
        {
            ((delegate* unmanaged<nint, byte, void>)(image + 0x23B40D0))(guides[i], (byte)Id(footer + 0x264));
            ((delegate* unmanaged<nint, uint, byte, void>)(image + 0x23B34F0))(guides[i], tags[i - 1], 1);
            ((delegate* unmanaged<nint, byte, void>)(image + 0x23B3FE0))(guides[i], 1);
        }
        for (int i = 0; i < iconCount; i++)
        {
            nint icon = Ref(icons + i * 32 + 16);
            SetSprite(icon, sprites[i]);
            if (keyboard) continue;
            // Pad-style buttons may also have an outline in a parallel atlas.
            int layers = GuideCount(icon + 0x68);
            for (int j = 0; j < layers; j++)
            {
                nint layer = Ref(Ref(icon + 0x68) + j * 32 + 16);
                if (layer != 0 && Ref(Ref(layer) + 0x88) == image + 0x39E87A0)
                    SetSprite(layer, Sprite(Ref(layer + 0x58), 15));
            }
        }
        ReadOnlySpan<byte> caption = MenuEditor.SwitchHint(hintLanguage);
        fixed (byte* data = caption)
        {
            nint* text = stackalloc nint[2] { (nint)data, caption.Length };
            for (int i = 0; i < labelCount; i++)
                ((delegate* unmanaged<nint, nint*, uint, int, void>)(image + 0x2A53260))
                    (Ref(labels + i * 32 + 16), text, EmptyTag, -1);
        }
    }

    private static nint Sprite(nint atlas, int index)
    {
        if (atlas == 0) return 0;
        nint start = Ref(atlas), length = Ref(atlas + 8) - start;
        return start != 0 && length > index * 16 && length <= 65536 && length % 16 == 0 ? start + index * 16 : 0;
    }

    private unsafe void SetSprite(nint icon, nint sprite)
    {
        if (sprite != 0) ((delegate* unmanaged<nint, nint, byte, void>)(image + 0x39E87A0))(icon, sprite, 0);
    }
}
