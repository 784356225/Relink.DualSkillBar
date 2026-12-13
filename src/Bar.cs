namespace DualSkillBar;

// Values are XINPUT_GAMEPAD.wButtons bits, not the order of native slots.
[Flags]
internal enum KeysDown : ushort
{
    None = 0, LB = 0x100, RB = 0x200,
    X = 0x4000, Y = 0x8000, A = 0x1000, B = 0x2000,
    Faces = X | Y | A | B
}

internal sealed class Chords
{
    private KeysDown? previous;

    // Start neutral after disconnect, focus changes or a menu transition. A held
    // attack must not become a new press when the player adds LB afterwards.
    public KeysDown Update(KeysDown? sample)
    {
        var last = previous;
        previous = sample;
        if (last is null || sample is not { } now || (now & (KeysDown.LB | KeysDown.RB)) != KeysDown.LB)
            return KeysDown.None;
        var face = now & KeysDown.Faces;
        return face is KeysDown.X or KeysDown.Y or KeysDown.A or KeysDown.B && (last.Value & face) == 0
            ? face : KeysDown.None;
    }
}

internal sealed class Bar
{
    public static readonly KeysDown[] Buttons = [KeysDown.X, KeysDown.Y, KeysDown.A, KeysDown.B];
    private static readonly string[] Names = ["空", "天司之息", "无路可逃", "天光轨迹", "一人之力",
                                             "极火虹光", "独守天穹", "凛冬暗夜", "定法囚牢"];
    private readonly int[] slots = new int[4];
    public static string Label(int skill) => Names[skill];
    public int this[KeysDown button] => slots[Array.IndexOf(Buttons, button)];

    // Re-assigning the same skill clears it. Moving an existing assignment swaps slots.
    public Bar Assign(KeysDown button, int skill)
    {
        if (skill is < 1 or > 8) throw new ArgumentOutOfRangeException(nameof(skill));
        int target = Array.IndexOf(Buttons, button);
        if (target < 0) throw new ArgumentOutOfRangeException(nameof(button));
        int source = Array.IndexOf(slots, skill);
        var next = new Bar();
        slots.CopyTo(next.slots, 0);
        if (source >= 0) next.slots[source] = slots[target];
        next.slots[target] = target == source ? 0 : skill;
        return next;
    }

    public static Bar Load(string path)
    {
        if (!File.Exists(path)) return new Bar();
        var data = System.Text.Json.JsonSerializer.Deserialize<int[]>(File.ReadAllText(path));
        if (data is not { Length: 4 } || data.Any(s => s is < 0 or > 8) ||
            data.Where(s => s != 0).GroupBy(s => s).Any(g => g.Count() > 1))
            throw new InvalidDataException("无效的圣德芬副栏配置：" + path);
        var bar = new Bar();
        data.CopyTo(bar.slots, 0);
        return bar;
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, System.Text.Json.JsonSerializer.Serialize(slots));
        File.Move(temp, path, true);
    }
}
