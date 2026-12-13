using DualSkillBar;
using static DualSkillBar.KeysDown;
using System.Diagnostics;

internal static class Tests
{
    static int passed;
    static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception(name);
        ++passed;
    }

    [STAThread]
    static void Main(string[] args)
    {
        if (args is ["--hold", var path])
        {
            using var movie = File.OpenRead(path);
            Console.WriteLine("ready");
            if (Console.ReadLine() is string second)
            {
                using var another = File.OpenRead(second);
                Console.WriteLine("two");
                Console.ReadLine();
            }
            return;
        }
        var chords = new Chords();
        foreach (var key in Bar.Buttons)
        {
            chords.Update(null);
            Check(chords.Update(LB | key) == None, "no phantom input after reconnect");
            Check(chords.Update(LB) == None && chords.Update(LB | key) == key, "LB + face");
            Check(chords.Update(LB | key) == None, "no repeat");
            chords.Update(None);
            Check(chords.Update(key) == None && chords.Update(LB | key) == None, "no retroactive modifier");
            chords.Update(None);
            Check(chords.Update(RB | key) == None, "original bar");
            chords.Update(None);
            Check(chords.Update(RB | LB | key) == None, "RB priority");
            chords.Update(None);
            Check(chords.Update(LB | key) == key, "same frame");
        }
        chords.Update(None);
        Check(chords.Update(LB | X | Y) == None, "ambiguous chord");
        Check(chords.Update(LB | (KeysDown)0xC) == None, "left/right ignored");
        var bar = new Bar().Assign(X, 1).Assign(Y, 2).Assign(A, 3).Assign(B, 4);
        var moved = bar.Assign(B, 1);
        Check(moved[B] == 1 && moved[X] == 4 && bar[B] == 4, "immutable swap");
        Check(moved.Assign(B, 1)[B] == 0, "clear");
        Check(moved.Assign(A, 8)[A] == 8, "replace");
        try { bar.Assign(Y, 9); throw new Exception("NPC accepted"); } catch (ArgumentOutOfRangeException) { }
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            string config = Path.Combine(temp.FullName, "bar.json");
            string observed = Path.Combine(temp.FullName, "observed.json");
            File.WriteAllText(observed, """{"Pid":42,"UtcMs":2000,"Form":"base","Skills":[6,2,1,5]}""");
            var auto = MainBar.Read(observed, 42, 2110)!.Complement();
            Check(Bar.Buttons.Select(key => auto[key]).SequenceEqual([3,4,7,8]), "complement from training");
            Check(MainBar.Read(observed, 41, 2110) == null, "wrong process");
            Check(MainBar.Read(observed, 42, 3501) == null, "stale");
            Check(MainBar.Read(observed, 42, 1999) == null, "future");
            File.WriteAllText(observed, """{"Pid":42,"UtcMs":2000,"Form":"base","Skills":[6,2,1,1]}""");
            Check(MainBar.Read(observed, 42, 2110) == null, "duplicate main slot");
            File.WriteAllText(observed, """{"Pid":42,"UtcMs":2000,"Form":"wing","Skills":[6,2,1,5]}""");
            var wing = MainBar.Read(observed, 42, 2110);
            Check(wing?.Form == "wing" && wing.Skills.SequenceEqual([6,2,1,5]), "wing retains main loadout");
            File.WriteAllText(observed, """{"Pid":42,"UtcMs":2000,"Skills":[6,2,1,5]}""");
            Check(MainBar.Read(observed, 42, 2110) == null, "missing form");
            File.WriteAllText(observed, "{");
            Check(MainBar.Read(observed, 42, 2110) == null, "partial snapshot");
            bar.Save(config); moved.Save(config);
            var loaded = Bar.Load(config);
            Check(Bar.Buttons.All(key => loaded[key] == moved[key]), "settings round trip");
            File.WriteAllText(config, "[1,1,0,0]");
            try { Bar.Load(config); throw new Exception("duplicate accepted"); } catch (InvalidDataException) { }
            string root = args.Length == 1 ? Path.GetFullPath(args[0]) : temp.FullName;
            string Movie(int n) => Path.Combine(root, @"data\ui\movie", $"ab_pl2100_{n:00}{(n is 4 or 6 or 8 ? "_jp" : "")}.bk2");
            if (args.Length == 0)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Movie(1))!);
                for (int n = 1; n <= 8; ++n) File.WriteAllText(Movie(n), "fixture");
            }
            using var child = Process.Start(new ProcessStartInfo(Environment.ProcessPath!) {
                ArgumentList = { "--hold", Movie(4) }, UseShellExecute = false,
                RedirectStandardInput = true, RedirectStandardOutput = true
            })!;
            try
            {
                Check(child.StandardOutput.ReadLine() == "ready", "child ready");
                var reader = new PreviewReader(root, child.Id);
                using var otherFile = File.OpenRead(Movie(5));
                Check(reader.Read() == 4, "filter unrelated process and recognize JP suffix");
                var timer = Stopwatch.StartNew();
                Check(reader.Read() == 4, "stable read");
                Console.WriteLine($"Preview scan: {timer.Elapsed.TotalMilliseconds:F2} ms");
                child.StandardInput.WriteLine(Movie(3));
                Check(child.StandardOutput.ReadLine() == "two" && reader.Read() == 0, "ambiguous");
                child.StandardInput.Close();
                Check(child.WaitForExit(5000) && reader.Read() == 0, "preview closed");
            }
            finally { child.StandardInput.Close(); }
        }
        finally { temp.Delete(true); }
        using var demo = new Overlay(null);
        Check(demo.Controls.Count > 0, "demo initialized");
        Console.WriteLine($"OK: {passed} checks; XInput #1: {Input.Read()?.ToString() ?? "not connected"}");
    }
}
