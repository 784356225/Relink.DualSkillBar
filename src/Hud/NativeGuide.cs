using System.Runtime.InteropServices;
using Reloaded.Hooks.Definitions;
using SharedHooks = Reloaded.Hooks.ReloadedII.Interfaces.IReloadedHooks;
using X64 = Reloaded.Hooks.Definitions.X64;
using static DualSkillBar.GameMemory;

namespace DualSkillBar;

public sealed partial class Mod
{
    [X64.Function(X64.CallingConventions.Microsoft), UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void UpdateGuide(nint view);
    [X64.Function(X64.CallingConventions.Microsoft), UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void PopulateGuide(nint view, ref GuideSlots source);
    private IHook<UpdateGuide>? updateGuide;
    private IHook<PopulateGuide>? populateGuide;
    private long showUntil;
    [ThreadStatic] private static nint drawingSecondary;

    private void EnableGuide(SharedHooks hooks)
    {
        populateGuide = hooks.CreateHook<PopulateGuide>(Populate, image + 0x25FD4A0);
        updateGuide = hooks.CreateHook<UpdateGuide>(Update, image + 0x25FA650);
        populateGuide.Activate();
        updateGuide.Activate();
        Log("Native command guide enabled");
        try { EnableCooldowns(hooks); }
        catch (Exception e) { Log("Guide cooldowns off: " + e.GetType().Name); }
    }

    private void Update(nint view)
    {
        long now = Environment.TickCount64;
        // ControllerGuideCommand::Update passes the same 'this' to Populate.
        // Its skill source can be a different loadout during transformations.
        nint previous = drawingSecondary;
        drawingSecondary = 0;
        bool show = false;
        byte original = 0;
        try
        {
            nint entity = Ref(view + 0x418);
            if (!failed && now <= Volatile.Read(ref activeUntil) && IsManualPlayer(image, entity))
            {
                nint actor = Ref(entity + 0x70);
                original = Marshal.ReadByte(view + 0x428);
                lock (gate)
                {
                    show = original <= 1 && now <= showUntil && actor != 0 && actor == binding.Actor &&
                           NativeActor.Owner(actor) == gate.Owner && Manual(actor);
                    if (!show) rows = default;
                }
            }
            if (show)
            {
                drawingSecondary = view;
                Marshal.WriteByte(view + 0x428, 1);
            }
            updateGuide!.OriginalFunction(view);
            // The native update can rebuild the vectors and may not call
            // Populate at all. Capture the final rows, not last form's rows.
            if (show)
            {
                lock (gate)
                {
                    if (now <= showUntil && entity == Ref(view + 0x418) && Ref(entity + 0x70) == binding.Actor)
                        CaptureRows(view, now);
                }
            }
        }
        finally
        {
            if (show) Marshal.WriteByte(view + 0x428, original);
            drawingSecondary = previous;
        }
    }

    private void Populate(nint view, ref GuideSlots source)
    {
        if (view == 0 || drawingSecondary != view)
        {
            populateGuide!.OriginalFunction(view, ref source);
            return;
        }
        // Only this validated guide's synchronous label pass gets a temporary copy.
        var copy = source;
        lock (gate) copy.Set(gate.Slots);
        populateGuide!.OriginalFunction(view, ref copy);
    }
}
