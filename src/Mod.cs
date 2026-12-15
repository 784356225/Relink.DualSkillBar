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
    private readonly Combat gate = new();
    private nint image;
    private volatile bool failed;
    private long activeUntil;
    private readonly Profiles profiles = new(DataDir, Log);

    [X64.Function(X64.CallingConventions.Microsoft), UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void NativeEvent(nint self);
    private IHook<NativeEvent>? playerTick;

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out int pid);
    private static bool Focused() => GetWindowThreadProcessId(GetForegroundWindow(), out int pid) != 0 && pid == Environment.ProcessId;

    private static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            File.AppendAllText(Path.Combine(DataDir, "universal.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {Environment.ProcessId} {message}\n");
        }
        catch (Exception) { /* Diagnostics are optional. */ }
    }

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
            if (Convert.ToHexString(SHA256.HashData(file)) != Build) { Log("Unsupported build"); return; }
            if (Conflicts(loader.GetAppConfig().EnabledMods) || AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "DualSkillBar.Training"))
            {
                Log("Disable the old training plugin before using this mod"); return;
            }
            if (loader.GetController<SharedHooks>()?.TryGetTarget(out var hooks) != true) { Log("Hooks unavailable"); return; }
            image = exe.BaseAddress;
            playerTick = hooks!.CreateHook<NativeEvent>(UpdatePlayer, image + 0x9F1E20);
            mapActions = hooks.CreateHook<MapActions>(FilterActions, image + 0x950700);
            mapActions.Activate();
            playerTick.Activate();
            Log("0.7.1 loaded; offline actor update enabled");
            try { EnableMenu(hooks); }
            catch (Exception e) { Log("Ability menu off: " + e.Message); }
            try { EnableGuide(hooks); }
            catch (Exception e) { Log("Native guide off: " + e.GetType().Name); }
        }
        catch (Exception e) { Log("Disabled: " + e.GetType().Name + " " + e.Message); }
    }

    public Action Disposing => Unload;
    public bool CanSuspend() => false;
    public void Suspend() { }
    public void Resume() { }
    public bool CanUnload() => false;
    public void Unload() { failed = true; }
}
