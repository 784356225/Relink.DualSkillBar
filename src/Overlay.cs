using System.Diagnostics;

namespace DualSkillBar;

internal sealed class Overlay : Form
{
    private readonly Process? game;
    private readonly PreviewReader? previews;
    private int skill;
    private bool scanning, f8Held, lostFocus, picking;
    private long expireAt;
    private readonly Chords chords = new();
    private readonly string path;
    private Bar bar;
    private readonly string observationPath;
    private MainBar? main;
    private bool custom;
    private long nextRefresh;

    private bool Occupied(int id) => main?.Skills.Contains(id) == true;
    private void RefreshMain()
    {
        if (game == null) return;
        main = MainBar.Read(observationPath, game.Id, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        if (!custom) bar = main?.Complement() ?? new Bar();
    }
    private readonly Label title = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter };
    private readonly Label note = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter };
    private readonly Dictionary<KeysDown, Label> slots = [];
    private readonly TableLayoutPanel picker = new() { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 2 };
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };
    private readonly NotifyIcon tray = new() { Icon = SystemIcons.Application, Text = "圣德芬 · LB 副栏预览（不施放）" };
    private long feedbackUntil;
    private string feedback = "";

    public Overlay(Process? game)
    {
        this.game = game;
        if (game != null)
            previews = new PreviewReader(Path.GetDirectoryName(game.MainModule!.FileName)!, game.Id);
        path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                            "Relink.DualSkillBar", game == null ? "demo.json" : "PL2100.json");
        observationPath = Path.Combine(Path.GetDirectoryName(path)!, "observed.json");
        custom = File.Exists(path);
        bar = Bar.Load(path);
        Text = "圣德芬 · LB 副栏输入测试（不施放）";
        BackColor = Color.FromArgb(18, 32, 53);
        ForeColor = Color.White;
        Font = new Font("Microsoft YaHei UI", 10);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        ClientSize = new Size(520, game == null ? 174 : 132);
        FormBorderStyle = game == null ? FormBorderStyle.FixedSingle : FormBorderStyle.None;
        MaximizeBox = false;
        ShowInTaskbar = game == null;
        TopMost = game != null;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, Padding = new Padding(5) };
        Controls.Add(layout);
        for (int i = 0; i < 4; ++i) layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        foreach (int height in new[] { 30, 58, 32, 40 }) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        layout.Controls.Add(title, 0, 0);
        layout.SetColumnSpan(title, 4);
        var slotHost = new Panel { Dock = DockStyle.Fill };
        var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4 };
        for (int i = 0; i < 4; ++i) row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        slotHost.Controls.Add(row);
        layout.Controls.Add(slotHost, 0, 1);
        layout.SetColumnSpan(slotHost, 4);
        foreach (var key in Bar.Buttons)
        {
            var button = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter };
            button.Click += (_, _) => Assign(key);
            row.Controls.Add(button, slots.Count, 0);
            slots.Add(key, button);
        }
        layout.Controls.Add(note, 0, 2);
        layout.SetColumnSpan(note, 4);
        if (game == null)
        {
            var list = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
            list.Items.Add("模拟战斗输入（不施放）");
            for (int i = 1; i <= 8; ++i) list.Items.Add($"模拟能力预览 · {Bar.Label(i)}");
            list.SelectedIndexChanged += (_, _) => { skill = list.SelectedIndex; feedbackUntil = 0; };
            list.SelectedIndex = 1;
            layout.Controls.Add(list, 0, 3);
            layout.SetColumnSpan(list, 4);
        }
        else
        {
            // If playback is cached, let the user pick a name rather than guess from stale files.
            slotHost.Controls.Add(picker);
            picker.BringToFront();
            picker.Visible = false;
            for (int i = 0; i < 4; ++i) picker.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            for (int i = 0; i < 2; ++i) picker.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            for (int i = 1; i <= 8; ++i)
            {
                int id = i;
                var choice = new Label { Text = Bar.Label(id), TextAlign = ContentAlignment.MiddleCenter,
                    BackColor = Color.FromArgb(39, 64, 92), Cursor = Cursors.Hand, Dock = DockStyle.Fill, Margin = new Padding(1) };
                choice.Click += (_, _) => { skill = id; picking = false; expireAt = Environment.TickCount64 + 12000; };
                picker.Controls.Add(choice);
            }
            Opacity = 0;
            tray.ContextMenuStrip = new ContextMenuStrip();
            tray.ContextMenuStrip.Items.Add("退出副栏预览", null, (_, _) => Close());
            tray.Visible = true;
            tray.ShowBalloonTip(4000, "圣德芬 · 副栏预览（不施放）", "能力菜单中按 F8 读取预览，按住 LB 测试输入。", ToolTipIcon.Info);
        }
        timer.Tick += (_, _) => TickBar();
        timer.Start();
    }

    protected override bool ShowWithoutActivation => game != null;
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; if (game != null) p.ExStyle |= 0x08000000; /* WS_EX_NOACTIVATE */ return p; }
    }

    private bool GameInFront(out nint hwnd)
    {
        hwnd = Input.GetForegroundWindow();
        Input.GetWindowThreadProcessId(hwnd, out int pid);
        return game != null && game.Id == pid;
    }

    // NtQueryInformationFile can take tens of ms per file. Never poll it per frame.
    private async Task ReadSelectionAsync()
    {
        skill = 0;
        picking = false;
        lostFocus = false;
        scanning = true;
        feedbackUntil = 0;
        try
        {
            int id = await Task.Run(previews!.Read);
            if (IsDisposed || lostFocus || !GameInFront(out _)) return;
            skill = id;
            picking = id == 0;
            expireAt = Environment.TickCount64 + 12000;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (lostFocus || IsDisposed) return;
            picking = true;
            expireAt = Environment.TickCount64 + 12000;
            Feedback("无法读取预览 · 请手动选择");
        }
        finally { scanning = false; }
    }

    private void Assign(KeysDown key)
    {
        int id = skill;
        if (id == 0) return;
        try
        {
            if (game != null && (!GameInFront(out _) || Environment.TickCount64 >= expireAt)) return;
            RefreshMain();
            if (main?.Form == "wing") return;
            if (Occupied(id) && bar[key] != id)
            {
                Feedback("主栏已装备该能力，请选择其他能力");
                return;
            }
            var next = bar.Assign(key, id);
            next.Save(path);
            bar = next;
            custom = true;
            if (game != null) skill = 0;
            Feedback($"已保存 · LB + {key} → {Bar.Label(bar[key])}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Feedback("未保存：" + ex.Message); }
    }

    private void Feedback(string message)
    {
        feedback = message;
        feedbackUntil = Environment.TickCount64 + 2300;
    }

    private void TickBar()
    {
        long now = Environment.TickCount64;
        if (game != null)
        {
            if (game.HasExited) { Close(); return; }
            if (!GameInFront(out var hwnd) || !Input.GetWindowRect(hwnd, out var rect))
            {
                skill = 0;
                lostFocus = true;
                picking = false;
                feedbackUntil = 0;
                f8Held = true;
                chords.Update(null);
                Opacity = 0;
                return;
            }
            if (now >= nextRefresh) { RefreshMain(); nextRefresh = now + 250; }
            bool f8 = Input.PreviewRequested;
            if (main?.Form == "wing")
            {
                // Wing actions are not the player's normal loadout. Pause the preview only.
                skill = 0;
                picking = picker.Visible = false;
                lostFocus = true;
                feedbackUntil = 0;
                f8Held = f8;
                chords.Update(null);
                Opacity = 0;
                return;
            }
            if (f8 && !f8Held && !scanning) _ = ReadSelectionAsync();
            f8Held = f8;
            if (now >= expireAt) { skill = 0; picking = false; }
            picker.Visible = picking;
            Location = new Point(rect.Left + (rect.Right - rect.Left - Width) / 2, rect.Bottom - Height - 72);
        }
        else if (!ContainsFocus) { chords.Update(null); return; }

        var pad = Input.Read();
        var pressed = chords.Update(skill == 0 && !scanning && !picking ? pad : null);
        if (pressed != KeysDown.None)
            Feedback(Occupied(bar[pressed]) ? "与主栏重复 · 请重新分配" : $"输入测试 · LB + {pressed} → {Bar.Label(bar[pressed])}（不施放）");
        bool lb = (pad & (KeysDown.LB | KeysDown.RB)) == KeysDown.LB;
        if (game != null)
        {
            bool show = scanning || picking || skill != 0 || lb || now < feedbackUntil;
            Opacity = show ? 0.97 : 0;
            if (!show) return;
        }
        title.Text = picking ? "未识别到唯一预览 · 请手动选择能力" : scanning ? "正在读取能力预览，请勿移动菜单光标…" : skill == 0 ? "圣德芬   /   LB 副栏 · 仅测试输入" : $"已选择：{Bar.Label(skill)}    /    点击下方槽位分配";
        if (skill == 0 && !picking && !scanning && main != null)
            title.Text = custom ? "主栏已同步 · 自定义 LB 副栏（不施放）" : "主栏已同步 · 自动补齐 LB 副栏（不施放）";
        foreach (var (key, slot) in slots)
        {
            slot.Cursor = skill == 0 ? Cursors.Default : Cursors.Hand;
            slot.Text = $"LB + {key}\n{Bar.Label(bar[key])}";
            slot.BackColor = Occupied(bar[key]) ? Color.Maroon : lb && (pad & key) == key ? Color.Teal : Color.FromArgb(39, 64, 92);
        }
        note.Text = picking ? "副栏配置 · 未核实解锁状态" : scanning ? "识别结果仅供确认，不会自动保存" : now < feedbackUntil ? feedback : skill != 0 ? "同槽再点清空 · 已有能力互换位置 · 不改游戏存档"
            : pad == null ? "未检测到 XInput 1 号手柄" : "仅测试输入 · 能力菜单按 F8 读取 · 原按键仍生效";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { timer.Dispose(); picker.Dispose(); tray.ContextMenuStrip?.Dispose(); tray.Dispose(); }
        base.Dispose(disposing);
    }
}
