using System.Runtime.InteropServices;
using Reloaded.Hooks.Definitions;
using SharedHooks = Reloaded.Hooks.ReloadedII.Interfaces.IReloadedHooks;
using X64 = Reloaded.Hooks.Definitions.X64;
using static DualSkillBar.GameMemory;

namespace DualSkillBar;

public sealed partial class Mod
{
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [X64.Function(X64.CallingConventions.Microsoft), UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void MenuSlot(nint self, int index);
    [X64.Function(X64.CallingConventions.Microsoft), UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void MenuSwap(nint self, int from, int to);
    [X64.Function(X64.CallingConventions.Microsoft), UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void MenuRow(nint self, nint row, int index);
    private IHook<NativeEvent>? menuTick, menuClose;
    private IHook<MenuSlot>? menuSelect, menuOpen, menuChoose, menuRemove;
    private IHook<MenuRow>? menuRow;
    private IHook<MenuSwap>? menuSwap;
    private readonly MenuEditor editor = new();
    // Identity tokens only. Never dereference a menu from an earlier callback.
    private nint editing;
    private uint editingCharacter, pickerCharacter;
    private int pickerSlot = -1;
    private bool repaint;
    private bool pageDirty = true;
    private long pageRetry;
    private Loadout primary, preset = Loadout.Empty;
    private readonly HashSet<uint> learned = new();
    private uint menuCharacter;
    private volatile bool insideEditor;
    private nint PauseUI => Ref(image + 0x7D4E8E0);

    private void EnableMenu(SharedHooks hooks)
    {
        EnablePicker(hooks);
        // Install every write guard before allowing entry into secondary mode.
        menuSwap = hooks.CreateHook<MenuSwap>(SwapSlots, image + 0x420D000);
        menuRemove = hooks.CreateHook<MenuSlot>(RemoveSlot, image + 0x420D1E0);
        menuChoose = hooks.CreateHook<MenuSlot>(ChooseAbility, image + 0x420EAA0);
        menuOpen = hooks.CreateHook<MenuSlot>(OpenPicker, image + 0x420CA90);
        menuRow = hooks.CreateHook<MenuRow>(PaintRow, image + 0x420C320);
        menuSelect = hooks.CreateHook<MenuSlot>(SelectSlot, image + 0x420CD30);
        menuClose = hooks.CreateHook<NativeEvent>(CloseEditor, image + 0x3EE8C20);
        menuTick = hooks.CreateHook<NativeEvent>(TickEditor, image + 0x2A47370);
        menuSwap.Activate(); menuRemove.Activate(); menuChoose.Activate(); menuOpen.Activate();
        menuRow.Activate(); menuSelect.Activate(); menuClose.Activate(); menuTick.Activate();
        try { EnableFooter(hooks); }
        catch (Exception e) { Log("Ability hint unavailable: " + e.GetType().Name); }
        Log("Ability editor enabled: R3 / F");
    }

    // Read-only lookup in the game's character and ability tables. 'head'
    // addresses the sentinel field. Bound even malformed collision chains.
    private static nint Lookup(nint head, uint key)
    {
        nint node = LookupNode(head, key);
        return node == 0 ? 0 : Ref(node + 0x18);
    }

    private static nint LookupNode(nint head, uint key)
    {
        nint end = Ref(head), buckets = Ref(head + 0x10);
        uint mask = Id(head + 0x28);
        if (end == 0 || buckets == 0 || mask > 0xffffff) return 0;
        nint bucket = buckets + (int)(key & mask) * 16;
        nint last = Ref(bucket), node = Ref(bucket + 8);
        for (int i = 0; i < 64 && node != 0 && node != end; i++)
        {
            if (Id(node + 0x10) == key) return node;
            if (node == last) break;
            node = Ref(node + 8);
        }
        return 0;
    }

    private bool Supported(uint character) => Loadout.Valid(character) && Id(PauseUI + 0x5a8) == character &&
        Lookup(Ref(image + 0x7D28478) + 0xEDA98, character) != 0;

    private static Loadout ReadSlots(nint p) => new(Id(p), Id(p + 4), Id(p + 8), Id(p + 12));

    private bool IsLearned(uint owner, uint tag)
    {
        if (!Loadout.Valid(tag)) return false;
        nint db = Ref(image + 0x7D26548);
        if (db == 0) return false;
        nint definition = Lookup(db + 0x14D0, tag), status = Lookup(db + 0x1490, tag);
        return definition != 0 && Id(definition + 0x34) == owner && status != 0 && (Id(status + 4) & 1) != 0;
    }

    // Follow the same owner and learned-status fields as the native picker.
    // The original routine still builds and sorts the actual list.
    // Its vtable+0x18 exclusion is Loadout.Blank on this build.
    private bool RefreshLearned(uint owner)
    {
        if (!Offline() || !Supported(owner)) return false;
        nint character = Lookup(Ref(image + 0x7D28478) + 0xEDA98, owner);
        nint db = Ref(image + 0x7D26548);
        if (character == 0 || db == 0) return false;
        var current = ReadSlots(character + 0x59e4);
        nint head = Ref(db + 0x14D0);
        if (head == 0) return false;
        var valid = new HashSet<uint>();
        int limit = 4096;
        for (nint node = Ref(head); node != head; node = Ref(node))
        {
            if (node == 0 || --limit == 0) return false;
            nint def = Ref(node + 0x18);
            if (def == 0 || Id(def + 0x34) != owner) continue;
            uint tag = Id(node + 0x10);
            if (current.Find(tag) < 0 && IsLearned(owner, tag)) valid.Add(tag);
        }
        if (!profiles.TryGet(owner, out var saved)) return false;
        primary = current;
        preset = saved.Active(current, valid);
        learned.Clear(); learned.UnionWith(valid);
        return true;
    }

    private void SetEditorOpen(bool open)
    {
        if (insideEditor == open) return;
        lock (gate)
        {
            insideEditor = open;
            Volatile.Write(ref activeUntil, 0);
            nextCheck = 0;
            ResetInput();
        }
    }

    private void CloseEditor(nint controller)
    {
        SetEditorOpen(false);
        hintAvailable = false;
        // A child picker may open while the parent controller is hidden.
        // Its separate write guard is retained until the next slot selection.
        if (editing != 0 && Ref(controller + 0x1b0) == editing)
        {
            editing = 0;
            repaint = false;
        }
        pageDirty = true;
        pageRetry = 0;
        editor.Toggle(false, false, false);
        menuClose!.OriginalFunction(controller);
    }

    private void TickEditor(nint menu)
    {
        if (Marshal.ReadIntPtr(menu) == image + 0x6105290)
        {
            hintAvailable = false;
            try { PollEditor(menu); }
            catch (Exception e) { Log("Ability menu input: " + e.GetType().Name); }
        }
        menuTick!.OriginalFunction(menu);
    }

    private void PollEditor(nint menu)
    {
        uint character = Id(menu + 0x358);
        int index = (int)Id(menu + 0x2e4);
        if (menuCharacter != character || (editing != 0 && menu != editing))
        {
            menuCharacter = character;
            editing = 0;
            if (!pickerVisible) pickerSlot = -1;
            preset = Loadout.Empty;
            editor.Toggle(false, false, false);
            repaint = false;
            pageDirty = true;
            pageRetry = 0;
        }
        bool active = !failed && (uint)index < 4 && Id(menu + 0x9c) == 4 &&
            (Id(menu + 0x20) & 5) == 5 && Marshal.ReadByte(menu + 0x24) == 0 &&
            Marshal.ReadByte(menu + 0x335) != 0 && Id(menu + 0x90) != 0 && Focused();
        if (active) SetEditorOpen(true);
        bool canToggle = active && (editing != 0 || Offline()) && Supported(character) && !pickerVisible && Id(menu + 0x2fc) == uint.MaxValue;
        hintAvailable = canToggle;
        bool toggle = editor.Toggle(canToggle,
            active && GetAsyncKeyState(0x46) < 0, active && (Id(image + 0x712BC28) & 0x8000) != 0);
        if (!active || !Supported(character) || pickerVisible) return;
        if (!toggle && !repaint)
        {
            // The character panel can finish its own redraw after the four rows.
            // Re-check once after it settles, not on every input frame.
            long now = Environment.TickCount64;
            if (pageDirty || (pageRetry != 0 && now >= pageRetry))
            {
                pageRetry = pageDirty ? now + 250 : 0;
                pageDirty = false;
                SyncPage(menu, character);
            }
            return;
        }
        if (toggle)
        {
            if (editing == 0 && !RefreshLearned(character)) return;
            editing = editing == 0 ? menu : 0;
            editingCharacter = character;
            pickerSlot = -1;
        }
        repaint = false;
        if (!RefreshRows(menu, index))
        {
            Log($"Ability rows unavailable: size={Ref(menu + 0x60) - Ref(menu + 0x58):X}");
            if (toggle) editing = editing == 0 ? menu : 0;
            return;
        }
        pageDirty = false;
        pageRetry = Environment.TickCount64 + 250;
        SyncPage(menu, character);
    }

    private void OpenPicker(nint menu, int index)
    {
        hintAvailable = false;
        pickerSlot = -1;
        if (menu == editing)
        {
            int slot = (int)Id(PauseUI + 0x5b8);
            if ((uint)slot >= 4 || Id(menu + 0x358) != editingCharacter || !Supported(editingCharacter)) return;
            if (!RefreshLearned(editingCharacter) || learned.Count == 0) { Log("No learned secondary abilities"); return; }
            pickerCharacter = editingCharacter;
            pickerSlot = slot;
        }
        menuOpen!.OriginalFunction(menu, index);
    }

    private void ChooseAbility(nint list, int index)
    {
        // Never fall through to the game's equip operation on a secondary
        // selection, including invalid rows, transitions and failed saves.
        if (pickerSlot < 0 && editing == 0) { menuChoose!.OriginalFunction(list, index); return; }
        if (pickerSlot < 0 || Id(list + 0x370) != pickerCharacter || !Supported(pickerCharacter) ||
            Id(PauseUI + 0x5b8) != pickerSlot || Ref(list) != image + 0x61059E0) return;
        nint tags = Ref(list + 0x340), length = Ref(list + 0x348) - tags;
        if (tags == 0 || length <= 0 || length > 256 || (uint)index >= length / 4) return;
        if (pickerCharacter != editingCharacter) return;
        uint tag = Id(tags + index * 4);
        SelectSecondary(pickerCharacter, pickerSlot, tag);
    }

    private void SelectSecondary(uint owner, int slot, uint tag)
    {
        if (!RefreshLearned(owner)) return;
        SaveChoice(owner, preset.Select(slot, tag, primary, learned));
    }

    private void SwapSlots(nint menu, int from, int to)
    {
        if (menu != editing) { menuSwap!.OriginalFunction(menu, from, to); return; }
        if (Id(menu + 0x358) != editingCharacter || !Supported(editingCharacter)) return;
        if (!RefreshLearned(editingCharacter)) return;
        SaveChoice(editingCharacter, preset.Swap(from, to));
    }

    private void RemoveSlot(nint menu, int index)
    {
        if (menu != editing) { menuRemove!.OriginalFunction(menu, index); return; }
        if (Id(menu + 0x358) != editingCharacter || !Supported(editingCharacter)) return;
        if (!RefreshLearned(editingCharacter)) return;
        SaveChoice(editingCharacter, preset.Put(index, EmptyTag));
    }

    private void SaveChoice(uint owner, Loadout next)
    {
        try
        {
            if (failed || !Focused()) return;
            if (next == preset) return;
            if (!profiles.TryGet(owner, out var saved)) return;
            profiles.Save(owner, saved.ApplyChanges(preset, next));
            preset = next;
            repaint = editing != 0;
        }
        catch (Exception e) { Log("Secondary save failed: " + e.GetType().Name); }
    }
}
