using System.Text.Json;

namespace DualSkillBar;

internal sealed class Profiles(string root, Action<string> log)
{
    private readonly Dictionary<uint, Loadout> cache = new();
    private readonly HashSet<uint> unreadable = new();
    internal bool TryGet(uint owner, out Loadout result)
    {
        lock (cache)
        {
            result = Loadout.Empty;
            if (unreadable.Contains(owner)) return false;
            try
            {
                if (!cache.TryGetValue(owner, out result))
                {
                    result = Read(owner);
                    cache[owner] = result;
                }
                return true;
            }
            catch (Exception e) when (e is JsonException or IOException or InvalidDataException or UnauthorizedAccessException)
            {
                unreadable.Add(owner);
                log($"Skipping invalid profile {owner:X8}: {e.GetType().Name}");
                return false;
            }
        }
    }

    private string FileFor(uint owner) => Path.Combine(root, "profiles", $"{owner:X8}.json");
    private sealed record Saved(uint Character, uint[] Slots);

    private Loadout Read(uint owner)
    {
        if (!Loadout.Valid(owner)) throw new InvalidDataException("Missing owner");
        string path = FileFor(owner);
        if (!File.Exists(path)) return Loadout.Empty;
        var saved = JsonSerializer.Deserialize<Saved>(File.ReadAllBytes(path));
        if (saved?.Character != owner || saved.Slots is not { Length: 4 } slots)
            throw new InvalidDataException(path);
        var result = new Loadout(slots[0], slots[1], slots[2], slots[3]);
        Check(result);
        return result;
    }

    private static void Check(Loadout slots)
    {
        for (int i = 0; i < 4; i++) if (slots[i] != Loadout.Blank && slots.Find(slots[i]) != i)
            throw new InvalidDataException("Invalid or repeated ability");
    }

    internal void Save(uint owner, Loadout slots)
    {
        if (!Loadout.Valid(owner)) throw new InvalidDataException("Missing owner");
        Check(slots);
        lock (cache)
        {
            string path = FileFor(owner), temp = path + ".tmp";
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(new Saved(owner, [slots.Left, slots.Top, slots.Right, slots.Bottom])));
            File.Move(temp, path, true);
            cache[owner] = slots;
        }
    }
}
