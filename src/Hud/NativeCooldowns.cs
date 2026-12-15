using System.Runtime.InteropServices;
using Reloaded.Hooks.Definitions;
using SharedHooks = Reloaded.Hooks.ReloadedII.Interfaces.IReloadedHooks;
using X64 = Reloaded.Hooks.Definitions.X64;

namespace DualSkillBar;

public sealed partial class Mod
{
    // The game updates the meter independently of the command-guide label pass.
    // Keep all seven native arguments (including the three stack flags).
    [X64.Function(X64.CallingConventions.Microsoft), UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void DrawMeter(nint row, byte full, float progress, byte usable,
                                    byte special, byte skipFill, byte suppressReset);
    [X64.Function(X64.CallingConventions.Microsoft), UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void AnimateReady(nint row, float time, byte usable);
    private IHook<DrawMeter>? drawMeter;
    private IHook<AnimateReady>? animateReady;
    private volatile bool cooldownsEnabled;
    private nint rowsEntity;
    private GuideRows rows;
    private long rowsUntil;

    private void EnableCooldowns(SharedHooks hooks)
    {
        drawMeter = hooks.CreateHook<DrawMeter>(Draw, image + 0x3AB19B0);
        animateReady = hooks.CreateHook<AnimateReady>(Animate, image + 0x3AB2080);
        drawMeter.Activate();
        animateReady.Activate();
        cooldownsEnabled = true;
        Log("Native secondary cooldowns enabled");
    }

    // The actor draws meters separately from the label pass. Bind the four
    // expanded rows on every manual guide update even when labels are cached.
    // All row state is protected by gate. Stored pointers are identity tokens.
    private void CaptureRows(nint view, long now)
    {
        nint group = GameMemory.Ref(view + 0x1b8);
        nint bytes = GameMemory.Ref(view + 0x1c0) - group;
        rowsEntity = GameMemory.Ref(view + 0x418);
        rows = group == 0 || bytes < 4 * 0x20 || bytes % 0x20 != 0 ? default : new GuideRows(
            GameMemory.Ref(group + 0x10), GameMemory.Ref(group + 0x30),
            GameMemory.Ref(group + 0x50), GameMemory.Ref(group + 0x70));
        rowsUntil = now + 100;
    }

    private bool SecondaryMeter(nint row, long now, out float fill)
    {
        fill = 0;
        if (failed || now > Volatile.Read(ref showUntil) || now > Volatile.Read(ref activeUntil)) return false;
        lock (gate)
        {
            int slot = rows.Index(row);
            if (slot < 0 || now > rowsUntil || now > showUntil || now > activeUntil) return false;
            nint entity = GameMemory.Ref(image + 0x712F908);
            if (entity == 0 || entity != rowsEntity || GameMemory.Ref(entity + 0x70) != binding.Actor ||
                !Offline() || insideEditor || pickerVisible) return false;
            fill = gate.Progress(gate.Slots[slot], now);
            return true;
        }
    }

    private void Draw(nint row, byte full, float progress, byte usable,
                      byte special, byte skipFill, byte suppressReset)
    {
        long now = Environment.TickCount64;
        if (cooldownsEnabled && SecondaryMeter(row, now, out float fill))
        {
            progress = fill;
            full = usable = fill >= 1f ? (byte)1 : (byte)0;
            special = skipFill = suppressReset = 0;
        }
        drawMeter!.OriginalFunction(row, full, progress, usable, special, skipFill, suppressReset);
    }

    // The separate ready pulse is scheduled from primary progress, so don't
    // let a ready primary light up a secondary skill still on cooldown.
    private void Animate(nint row, float time, byte usable)
    {
        long now = Environment.TickCount64;
        if (cooldownsEnabled && SecondaryMeter(row, now, out float fill))
        {
            if (fill < 1f) return;
            usable = 1;
        }
        animateReady!.OriginalFunction(row, time, usable);
    }
}
