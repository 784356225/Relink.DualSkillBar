using System.Text.Json;

namespace DualSkillBar;

// Ephemeral input from the optional observer, not a persisted equipment preset.
internal sealed record MainBar(int Pid, long UtcMs, int[] Skills, string Form)
{
    public static MainBar? Read(string path, int pid, long now)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (file.Length > 512) return null;
            var bar = JsonSerializer.Deserialize<MainBar>(file);
            if (bar?.Pid != pid || bar.Form is not ("base" or "wing") ||
                bar.UtcMs < now - 1500 || bar.UtcMs > now ||
                bar.Skills is not { Length: 4 } || bar.Skills.Any(n => n is < 1 or > 8) ||
                bar.Skills.Distinct().Count() != 4) return null;
            return bar;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    public Bar Complement()
    {
        var result = new Bar();
        var choices = Enumerable.Range(1, 8).Except(Skills);
        foreach (var (key, skill) in Bar.Buttons.Zip(choices)) result = result.Assign(key, skill);
        return result;
    }
}
