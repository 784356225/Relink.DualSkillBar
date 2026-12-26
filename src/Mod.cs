using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Reloaded.Hooks.Definitions;
using Reloaded.Mod.Interfaces;
using Reloaded.Mod.Interfaces.Internal;
using X64 = Reloaded.Hooks.Definitions.X64;
using SharedHooks = Reloaded.Hooks.ReloadedII.Interfaces.IReloadedHooks;

namespace DualSkillBar;

public sealed partial class Mod : IMod
{
    private const string Build = "05D5145ACE3A6F8CB42DFB2FF0FC83BA4607DD821BC5A701F4DEC124F5642F92";
    private static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Relink.DualSkillBar");
#if AI_SECONDARY
    // Manual controls, Full Assist and the HUD share one leader cooldown clock.
    private Combat gate => party[0].Timer;
#else
    private readonly Combat gate = new();
#endif
    private nint image;
    private volatile bool failed;
    private long activeUntil;
    private readonly Profiles profiles = new(DataDir);

    [X64.Function(X64.CallingConventions.Microsoft), UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void NativeEvent(nint self);
    private IHook<NativeEvent>? playerTick;

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out int pid);
    private static bool Focused() => GetWindowThreadProcessId(GetForegroundWindow(), out int pid) != 0 && pid == Environment.ProcessId;

    private static bool Conflicts(string[]? enabled) =>
        enabled?.Contains("gbfrelink.dualskillbar.freeprobe", StringComparer.OrdinalIgnoreCase) == true;

    public void StartEx(IModLoaderV1 loader, IModConfigV1 config)
    {
        if (playerTick != null) return;
        try
        {
            using var process = Process.GetCurrentProcess();
            using var exe = process.MainModule!;
            if (!Environment.Is64BitProcess || !exe.ModuleName.Equals("granblue_fantasy_relink.exe", StringComparison.OrdinalIgnoreCase)) return;
            using var file = File.OpenRead(exe.FileName);
            // if (Convert.ToHexString(SHA256.HashData(file)) != Build) return;
            if (Conflicts(loader.GetAppConfig().EnabledMods) || AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "DualSkillBar.Training")) return;
            if (loader.GetController<SharedHooks>()?.TryGetTarget(out var hooks) != true) return;
            image = exe.BaseAddress;
            playerTick = hooks!.CreateHook<NativeEvent>(UpdatePlayer, image + 0x9F1E20);
            mapActions = hooks.CreateHook<MapActions>(FilterActions, image + 0x950700);
            spendAbility = hooks.CreateHook<SpendAbility>(SpendPrimary, image + 0x22393F0);
            primaryInput = hooks.CreateHook<PrimaryInput>(TryPrimary, image + 0x1FEC390);
            spendAbility.Activate();
            primaryInput.Activate();
            mapActions.Activate();
            playerTick.Activate();
            // Optional hooks can fail independently on a modified executable.
#if AI_SECONDARY
            try { EnableAi(hooks); }
            catch (Exception) { aiEnabled = false; }
#endif
            try { EnableMenu(hooks); }
            catch (Exception) { /* Keep combat controls available. */ }
            try { EnableGuide(hooks); }
            catch (Exception) { /* Keep the native guide. */ }
        }
        catch (Exception) { failed = true; }
    }

    public Action Disposing => Unload;
    public bool CanSuspend() => false;
    public void Suspend() { }
    public void Resume() { }
    public bool CanUnload() => false;
    public void Unload() { failed = true; }
}
