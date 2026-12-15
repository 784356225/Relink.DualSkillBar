using System.Runtime.InteropServices;
using Reloaded.Hooks.Definitions;
using SharedHooks = Reloaded.Hooks.ReloadedII.Interfaces.IReloadedHooks;
using X64 = Reloaded.Hooks.Definitions.X64;
using static DualSkillBar.GameMemory;

namespace DualSkillBar;

public sealed partial class Mod
{
    [X64.Function(X64.CallingConventions.Microsoft), UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void CollectAbilities(nint database, nint result, uint owner, nint excluded);
    private IHook<CollectAbilities>? collectAbilities;
    private IHook<MenuRow>? pickerRow;
    private IHook<NativeEvent>? pickerStart, pickerEnd;
    private volatile bool pickerVisible;
    [ThreadStatic] private static nint collectingFor;

    private void EnablePicker(SharedHooks hooks)
    {
        collectAbilities = hooks.CreateHook<CollectAbilities>(CollectChoices, image + 0x32A710);
        pickerRow = hooks.CreateHook<MenuRow>(PaintChoice, image + 0x420E830);
        pickerStart = hooks.CreateHook<NativeEvent>(StartPicker, image + 0x3EEE420);
        pickerEnd = hooks.CreateHook<NativeEvent>(EndPicker, image + 0x3EEEC30);
        collectAbilities.Activate(); pickerRow.Activate(); pickerEnd.Activate(); pickerStart.Activate();
    }

    private void StartPicker(nint controller)
    {
        nint list = Ref(controller + 0x1b0);
        bool secondary = pickerSlot >= 0 && pickerCharacter == editingCharacter && Supported(pickerCharacter) &&
                         list != 0 && Ref(list) == image + 0x61059E0;
        pickerVisible = secondary;
        nint previous = collectingFor;
        collectingFor = secondary ? list + 0x340 : 0;
        try { pickerStart!.OriginalFunction(controller); }
        finally { collectingFor = previous; }
        if (!secondary) return;

        uint tag = preset[pickerSlot];
        nint header = Ref(controller + 0x1d0);
        if (header != 0) SetChoice(header, tag, list);
    }

    private void EndPicker(nint controller)
    {
        pickerEnd!.OriginalFunction(controller);
        if (!pickerVisible) return;
        pickerVisible = false;
        // On both cancel and confirm, restore the selected slot's detail view.
        repaint = editing != 0;
        editor.Toggle(false, false, false);
    }

    // Supply a private read-only exclusion vector only while the actual child
    // menu builds its rows. The game owns the result, sorting and navigation.
    private unsafe void CollectChoices(nint db, nint result, uint owner, nint excluded)
    {
        if (collectingFor == 0 || result != collectingFor || owner != pickerCharacter)
        {
            collectAbilities!.OriginalFunction(db, result, owner, excluded);
            return;
        }
        uint* omit = stackalloc uint[5];
        int count = primary.Exclusions(new Span<uint>(omit, 5), preset[pickerSlot], learned.Count);
        nint* vector = stackalloc nint[3] { (nint)omit, (nint)(omit + count), (nint)(omit + count) };
        collectAbilities!.OriginalFunction(db, result, owner, (nint)vector);
    }

    private void PaintChoice(nint list, nint row, int index)
    {
        pickerRow!.OriginalFunction(list, row, index);
        if (!pickerVisible || Id(list + 0x370) != pickerCharacter || (uint)index >= 64) return;
        nint tags = Ref(list + 0x340);
        if (tags == 0 || Ref(list + 0x348) - tags < 4 * (index + 1)) return;
        nint item = Ref(row + 0x10);
        if (item != 0) SetChoice(item, Id(tags + index * 4), list);
    }

    private void SetChoice(nint item, uint tag, nint list)
    {
        nint view = Ref(item + 0x28);
        if (view == 0 || Ref(view) != image + 0x5FD91D8) return;
        SetAbilityInfo(view, 0, tag, preset.Find(tag) >= 0);
        // The additional badge is separate from the red E (equipped) flag.
        nint start = Ref(list + 0x358), end = Ref(list + 0x360);
        bool badge = false;
        if (tag != EmptyTag && start != 0 && end - start <= 256 && (end - start) % 4 == 0)
            for (nint p = start; p < end; p += 4)
                if (Id(p) == tag) { badge = true; break; }
        Visible(Ref(item + 0x40), badge);
    }
}
