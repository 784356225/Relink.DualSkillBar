using System.Runtime.InteropServices;
using Reloaded.Hooks.Definitions;
using static DualSkillBar.GameMemory;

namespace DualSkillBar;

public sealed partial class Mod
{
    private KeysDown priorButtons;
    private IHook<MapActions>? mapActions;
    private readonly ActionFilter filter = new();
    [Reloaded.Hooks.Definitions.X64.Function(Reloaded.Hooks.Definitions.X64.CallingConventions.Microsoft)]
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void MapActions(nint packet);

    // The game first resolves both input devices into action IDs. Filter only
    // the manual player's current sample, before the native press buffer runs.
    private unsafe void FilterActions(nint packet)
    {
        mapActions!.OriginalFunction(packet);
        long now = Environment.TickCount64;
        if (failed || Volatile.Read(ref activeUntil) < now ||
            !IsManualInput(image, packet)) return;
        try
        {
            lock (gate)
            {
                if (now > activeUntil || !Manual(packet - 0x1330) || binding.Actor != packet - 0x1330 || gate.Owner != NativeActor.Owner(packet - 0x1330))
                {
                    ResetInput();
                    return;
                }
                ref var sample = ref *(ActionSample*)packet;
                var bindings = new ReadOnlySpan<uint>((void*)(image + 0x72AAD90), 64);
                var raw = filter.Process(ref sample, bindings, priorButtons, gate, now);
                Volatile.Write(ref showUntil, (raw & (KeysDown.LB | KeysDown.RB)) == KeysDown.LB ? now + 75 : 0);
                priorButtons = raw;
            }
        }
        catch (Exception) { failed = true; }
    }

    private void ResetInput(bool keepGuide = false)
    {
        if (!keepGuide) Volatile.Write(ref showUntil, 0);
        rows = default;
        gate.Reset();
#if AI_SECONDARY
        party[0].Seen = 0;
        party[0].Requested = default;
#endif
        filter.Reset();
        priorButtons = KeysDown.None;
    }
}
