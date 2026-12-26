using System.Runtime.InteropServices;
using Reloaded.Hooks.Definitions;
using X64 = Reloaded.Hooks.Definitions.X64;
using static DualSkillBar.GameMemory;

namespace DualSkillBar;

public sealed partial class Mod
{
    [X64.Function(X64.CallingConventions.Microsoft), UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void SpendAbility(nint component, uint slot, nint record);
    [X64.Function(X64.CallingConventions.Microsoft), UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate byte PrimaryInput(nint input, uint index);
    private IHook<SpendAbility>? spendAbility;
    private IHook<PrimaryInput>? primaryInput;

    // Both dispatch (9DC105) and delayed activation (9F7EB1) can charge
    // the native slot. Only the secondary timer owns this particular cast.
    private void SpendPrimary(nint component, uint slot, nint record)
    {
        if (!failed && slot is >= 5 and <= 8 && record != 0)
        {
            lock (gate)
            {
                if (gate.Tracking && binding.Actor + 0x3340 == component)
                {
                    uint action = Id(record + 8);
                    if (binding.PrimaryIds.Find(action) < 0 &&
                        gate.OwnsCost(slot, action, NativeActor.ActionTag(record), Id(record + 0xB4))) return;
                }
            }
        }
        spendAbility!.OriginalFunction(component, slot, record);
    }

    // The native input buffer can run the primary selector during a chain
    // even without Show Abilities. 5A7FB40 orders its slots right/down/up/left.
    private byte TryPrimary(nint input, uint index)
    {
        if (!failed && index < 4)
        {
            lock (gate)
            {
                ReadOnlySpan<int> slots = [2, 3, 1, 0];
                if (binding.Actor + 0x1310 == input && (priorButtons & KeysDown.RB) == 0 &&
                    gate.ActiveSlot == slots[(int)index]) return 0;
            }
        }
        return primaryInput!.OriginalFunction(input, index);
    }
}
