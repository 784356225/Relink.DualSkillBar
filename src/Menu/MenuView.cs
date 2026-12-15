using static DualSkillBar.GameMemory;

namespace DualSkillBar;

public sealed partial class Mod
{
    private const uint EmptyTag = Loadout.Blank;
    private readonly record struct MenuCell(nint Row, nint Item, uint Tag, nint Definition);

    // The native row callback receives &entry[8], not the owning vector entry.
    // Resolve all four before painting. No edits to the character, skill tables,
    // save slots or the game's vector of available skills, even temporarily.
    private bool RefreshRows(nint menu, int selected)
    {
        nint first = Ref(menu + 0x58), bytes = Ref(menu + 0x60) - first;
        if (first == 0 || bytes < 4 * 0x48 || bytes > 16 * 0x48 || bytes % 0x48 != 0 ||
            Ref(menu + 0x348) - Ref(menu + 0x340) < 4 * 0x20) return false;
        Span<MenuCell> cells = stackalloc MenuCell[4];
        int found = 0;
        for (nint entry = first; entry < first + bytes; entry += 0x48)
        {
            int slot = (int)Id(entry + 0x40);
            if ((uint)slot >= 4) continue;
            if ((found & (1 << slot)) != 0 || !ResolveCell(entry + 8, slot, out cells[slot])) return false;
            found |= 1 << slot;
        }
        if (found != 15) return false;
        for (int i = 0; i < 4; i++)
        {
            if (editing == menu) ShowCell(menu, i, cells[i]);
            else menuRow!.OriginalFunction(menu, cells[i].Row, i);
        }
        uint tag = editing == menu ? cells[selected].Tag :
            Id(Lookup(Ref(image + 0x7D28478) + 0xEDA98, editingCharacter) + 0x59e4 + selected * 4);
        if (tag != 0) ShowDetails(tag);
        return true;
    }

    private bool ResolveCell(nint row, int slot, out MenuCell cell)
    {
        uint tag = preset[slot];
        nint item = Ref(row + 0x10);
        nint definition = tag == EmptyTag ? 0 : Lookup(Ref(image + 0x7D26548) + 0x14d0, tag);
        cell = new(row, item, tag, definition);
        if (item == 0 || tag == 0 || (tag != EmptyTag && (definition == 0 || Id(definition + 0x38) == 0))) return false;
        nint names = Ref(item + 0x78), count = Ref(item + 0x80) - names;
        return names != 0 && count >= 32 && count <= 512 && count % 32 == 0;
    }

    private void PaintRow(nint menu, nint row, int index)
    {
        menuRow!.OriginalFunction(menu, row, index);
        if (index == 0) pageDirty = true;
        if (menu == editing && Id(menu + 0x358) == editingCharacter && ResolveCell(row, index, out var cell))
            ShowCell(menu, index, cell);
    }

    // Use the same synchronous icon, category, element and localized label
    // setters as MenuAbilityEquip. Strings are borrowed only for this call.
    private unsafe void ShowCell(nint menu, int slot, MenuCell cell)
    {
        nint item = cell.Item;
        bool empty = cell.Tag == EmptyTag;
        Visible(Ref(item + 0x20), !empty);
        nint guides = Ref(menu + 0x340);
        if (guides != 0 && Ref(menu + 0x348) - guides >= 4 * 0x20)
        {
            nint guide = Ref(guides + slot * 0x20 + 0x10);
            if (guide != 0)
            {
                Visible(Ref(guide + 0x20), empty);
                Visible(Ref(guide + 0x40), !empty);
            }
        }
        nint icon = Ref(item + 0x48), category = Ref(item + 0x28);
        if (!empty && icon != 0) ((delegate* unmanaged<nint, uint, void>)(image + 0x3EC8BA0))(icon, cell.Tag);
        if (!empty && category != 0) ((delegate* unmanaged<nint, int, uint, int, void>)(image + 0x3A040D0))
            (category, 0, Id(cell.Definition + 0x54), 0);
        nint begin = Ref(item + 0x90), end = Ref(item + 0x98);
        if (begin != 0 && end - begin <= 512 && (end - begin) % 32 == 0)
            for (nint p = begin; p < end; p += 32)
            {
                nint element = Ref(p + 0x10);
                if (element != 0) ((delegate* unmanaged<nint, uint, byte, void>)(image + 0x3A0B130))
                    (element, empty ? 0x80000000u : Id(cell.Definition + 0x58), 1);
            }
        if (empty)
        {
            begin = Ref(item + 0x78); end = Ref(item + 0x80);
            if (begin == 0 || end - begin > 512 || (end - begin) % 32 != 0) return;
            for (nint p = begin; p < end; p += 32)
            {
                nint label = Ref(p + 0x10);
                if (label != 0) ((delegate* unmanaged<nint, uint, int, void>)(image + 0x2A594F0))(label, 0xFA7366FE, -1);
            }
            return;
        }
        nint strings = Ref(image + 0x7D4B890);
        if (strings == 0) return;
        nint* text = stackalloc nint[2];
        ((delegate* unmanaged<nint, nint*, uint, uint, void>)(image + 0x2AEE90))
            (strings, text, Id(cell.Definition + 0x38), EmptyTag);
        if (text[0] == 0 || text[1] <= 0) return;
        begin = Ref(item + 0x78); end = Ref(item + 0x80);
        if (begin == 0 || end - begin > 512 || (end - begin) % 32 != 0) return;
        for (nint p = begin; p < end; p += 32)
        {
            nint label = Ref(p + 0x10);
            if (label == 0) continue;
            ((delegate* unmanaged<nint, nint*, uint, int, void>)(image + 0x2A53260))(label, text, EmptyTag, -1);
            if (p == begin) ((delegate* unmanaged<nint, void>)(image + 0x2A59D60))(label);
        }
    }

    private void SelectSlot(nint menu, int index)
    {
        menuSelect!.OriginalFunction(menu, index);
        if (menu == editing && Id(menu + 0x358) == editingCharacter && (uint)index < 4)
            ShowDetails(preset[index]);
    }

    // Resolve the current UI objects on the menu thread. Only the panel and
    // component identifiers are stable; no handles survive a character change.
    private unsafe nint FindController(uint panelId, int vtable)
    {
        nint manager = Ref(image + 0x7D29108), panel = 0;
        if (manager == 0) return 0;
        ((delegate* unmanaged<nint, nint*, uint, void>)(image + 0xAA2D40))(manager, &panel, panelId);
        if (panel == 0) return 0;
        nint begin = Ref(panel + 0x18), end = Ref(panel + 0x20);
        if (begin == 0 || end - begin > 4096 || (end - begin) % 16 != 0) return 0;
        for (nint p = begin; p < end; p += 16)
        {
            nint controller = Ref(p);
            if (controller != 0 && Ref(controller) == image + vtable) return controller;
        }
        return 0;
    }

    private unsafe void Visible(nint obj, bool visible)
    {
        if (obj != 0) ((delegate* unmanaged<nint, byte, void>)(image + 0x2676430))(obj, visible ? (byte)1 : (byte)0);
    }

    private unsafe void SetAbilityInfo(nint view, int slot, uint tag, bool equipped = true)
    {
        long options = MenuEditor.DisplayOptions(slot, equipped && tag != EmptyTag);
        ((delegate* unmanaged<nint, long*, uint, void>)(image + 0x3A00230))(view, &options, tag);
    }

    private void ShowDetails(uint tag)
    {
        nint controller = FindController(0x6BB317B2, 0x6074BE8);
        if (controller == 0) return;
        nint view = Ref(controller + 0x1b0);
        if (view != 0 && Ref(view) == image + 0x5FD91D8) SetAbilityInfo(view, 0, tag);
    }
}
