using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;

namespace DualSkillBar;

// The preview movies are loose files, unlike most assets in data.i. Query only
// these files, never the game's memory. This is a hint, NOT a menu-state API.
internal sealed class PreviewReader
{
    private readonly List<(string Path, int Skill)> movies = [];
    private readonly int pid;

    public PreviewReader(string root, int pid)
    {
        this.pid = pid;
        foreach (var folder in new[] { @"data\ui\movie", @"data\ui\fhd\movie" })
        {
            var dir = Path.Combine(root, folder);
            if (!Directory.Exists(dir)) continue;
            for (int skill = 1; skill <= 8; ++skill)
                foreach (var suffix in new[] { "", "_en", "_jp" })
                {
                    string file = Path.Combine(dir, $"ab_pl2100_{skill:00}{suffix}.bk2");
                    if (File.Exists(file)) movies.Add((file, skill));
                }
        }
        if (movies.Select(m => m.Skill).Distinct().Count() != 8)
            throw new FileNotFoundException("没有找到圣德芬的八种能力预览文件。请检查游戏版本和目录。");
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationFile(SafeFileHandle file, out IoStatus status,
        [Out] nuint[] buffer, uint size, int infoClass);
    [StructLayout(LayoutKind.Sequential)]
    private struct IoStatus { public nint Status; public nuint Bytes; }
    private const int FileProcessIdsUsingFileInformation = 47;
    private readonly nuint[] ids = new nuint[128];

    public int Read()
    {
        int result = 0;
        foreach (var (path, skill) in movies)
        {
            using var file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            int status = NtQueryInformationFile(file, out var io, ids, (uint)(ids.Length * IntPtr.Size),
                                                FileProcessIdsUsingFileInformation);
            // A ULONG count followed by a pointer-aligned array of process IDs.
            uint count = (uint)ids[0];
            if (status != 0 || count >= ids.Length || io.Bytes < (nuint)(count + 1) * (nuint)IntPtr.Size)
                throw new IOException($"无法查询预览文件占用情况 (0x{status:X8})");
            if (!ids.AsSpan(1, (int)count).Contains((nuint)pid)) continue;
            if (result != 0 && result != skill) return 0; // Preload / transition: ambiguous.
            result = skill;
        }
        return result;
    }
}
