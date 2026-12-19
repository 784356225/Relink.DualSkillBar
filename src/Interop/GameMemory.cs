using System.Runtime.InteropServices;
namespace DualSkillBar;

internal static class GameMemory
{
    [DllImport("kernel32.dll", EntryPoint = "ReadProcessMemory")]
    private static extern bool Copy(nint self, nint source, out long value, nuint size, out nuint read);
    private static long Read(nint address, nuint bytes) =>
        Copy(-1, address, out long value, bytes, out nuint got) && got == bytes ? value : 0;
    internal static bool TryId(nint address, out uint id)
    {
        bool success = Copy(-1, address, out long value, 4, out nuint got) && got == 4;
        id = (uint)value;
        return success;
    }

    internal static nint Ref(nint address) => (nint)Read(address, 8);
    internal static uint Id(nint address) => (uint)Read(address, 4);

    internal static byte DisplayLanguage(nint image)
    {
        // Steam 2.1.1: active text language, not voice (+0x51) or pending text (+0x53).
        nint settings = Ref(image + 0x7D2AD10);
        return settings != 0 ? (byte)Read(settings + 0x50, 1) : byte.MaxValue;
    }

    internal static bool IsManualPlayer(nint image, nint entity) => entity != 0 && Ref(image + 0x712F908) == entity;

    internal static bool IsManualInput(nint image, nint packet)
    {
        nint entity = Ref(image + 0x712F908);
        if (entity == 0) return false;
        nint actor = Ref(entity + 0x70);
        // Player input component +0x1310, mapped sample +0x20.
        return actor != 0 && packet == actor + 0x1330 && Ref(actor + 0x1320) == actor;
    }
}
