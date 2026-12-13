using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DualSkillBar;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        using var instance = new Mutex(true, @"Local\Relink.DualSkillBar.Preview", out var first);
        if (!first) { MessageBox.Show("副栏预览已经运行。请查看任务栏通知区域。"); return; }
        try
        {
            bool demo = args is ["--demo"];
            using var game = demo ? null : Process.GetProcessesByName("granblue_fantasy_relink").SingleOrDefault();
            if (!demo && game == null) { MessageBox.Show("请先启动游戏，再打开副栏预览。可用 --demo 单独测试。"); return; }
            using var window = new Overlay(game);
            Application.Run(window);
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "副栏预览无法启动"); }
    }
}

internal static class Input
{
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    public static bool PreviewRequested => GetAsyncKeyState((int)Keys.F8) < 0;
    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(nint hwnd, out int pid);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(nint hwnd, out RectangleEdges rect);
    [StructLayout(LayoutKind.Sequential)]
    internal struct RectangleEdges { public int Left, Top, Right, Bottom; }
    [DllImport("xinput1_4.dll")] private static extern uint XInputGetState(uint index, out State state);
    [StructLayout(LayoutKind.Sequential, Size = 16)]
    private struct State { public uint Packet; public KeysDown Buttons; }

    public static KeysDown? Read() => XInputGetState(0, out State state) == 0 ? state.Buttons : null;
}
