using System.Runtime.InteropServices;
static class Plan
{
    static readonly string path = Path.Combine(AppContext.BaseDirectory, "plan.txt");
    public static bool Pro { get; private set; } = Load();
    static bool Load() { try { return File.ReadAllText(path).Trim() != "Plus"; } catch (IOException) { return true; } catch (UnauthorizedAccessException) { return true; } }
    public static void Select(bool pro)
    {
        try { File.WriteAllText(path, pro ? "Pro" : "Plus"); Pro = pro; }
        catch (Exception ex) { MessageBox.Show(ex.Message, "无法保存模式"); }
    }
}
class Strip : ApplicationContext
{
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);
    readonly System.Windows.Forms.Timer timer = new() { Interval = 3000 };
    readonly NotifyIcon tray = new();
    SettingsBox settings;
    readonly Orb orb = new(); bool busy, closed;
    string last = "";
    string[] values = { "--", "--", "--" };
    readonly string root = Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex"), "sessions");
    [STAThread] static void Main() { using var m = new Mutex(true, "Local\\CodexStrip.Windows.Singleton", out var ok); if (!ok) return; ApplicationConfiguration.Initialize(); Application.Run(new Strip()); }
    string title = "读取中", pin = "", shown = "";
    List<ChatRow> chats = new();
    void SelectThread(string id) { pin = id; RefreshData(); }
    void ShowSettings(Rectangle anchor)
    {
        if (settings != null && !settings.IsDisposed) settings.Close();
        if (recent != null && !recent.IsDisposed) recent.Close();
        settings = new SettingsBox(orb, values, title, pin != "", () => SelectThread(""), () =>
        {
            recent = new RecentBox(chats, shown, SelectThread, true);
            recent.OpenAt(anchor);
        }, () => RefreshData(true), ExitThread); settings.RefreshStatus(syncStatus, fetching);
        settings.OpenAt(anchor);
    }
    RecentBox recent;
    bool opening;
    async void OpenRecent()
    {
        if (recent != null && !recent.IsDisposed) { recent.Close(); return; }
        if (opening) return;
        opening = true;
        var snapshot = chats;
        List<ChatRow> ordered;
        try { ordered = await Task.Run(() => History.Prioritize(root, snapshot)); }
        catch { ordered = snapshot; }
        finally { opening = false; }
        if (closed || settings is {Visible:true} || recent is {IsDisposed:false}) return;
        recent = new RecentBox(ordered, History.ActiveThread(root, ordered), id =>
        {
            try
            {
                using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(History.Link(id)) { UseShellExecute = true });
            }
            catch { tray.ShowBalloonTip(3500, "Codex", "未能打开对话，请检查 Windows 的 codex 链接关联。", ToolTipIcon.Warning); }
        }, start: uri => {
            try { using var launch = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri) { UseShellExecute = true }); }
            catch { tray.ShowBalloonTip(3500, "Codex", "无法打开新聊天，请检查桌面端的 codex 链接关联。", ToolTipIcon.Warning); }
        });
        recent.OpenAt(orb.Bounds);
    }
    public Strip()
    {
        orb.RecentRequested += OpenRecent;
        tray.MouseUp += (_, e) => { if (e.Button == MouseButtons.Right) ShowSettings(new Rectangle(Cursor.Position, Size.Empty)); };
        orb.MouseUp += (_, e) => { if (e.Button == MouseButtons.Right) orb.BeginInvoke(new Action(() => ShowSettings(orb.Bounds))); };
        orb.StartOrb(); tray.DoubleClick += (_, _) => orb.Toggle(); tray.Text = "Codex · 正在读取"; SetIcon("--", "--"); tray.Visible = true;
        timer.Tick += (_, _) => RefreshData(); timer.Start(); RefreshData();
    }
    protected override void ExitThreadCore()
    {
        closed = true; recent?.Dispose(); orb.Dispose(); timer.Dispose(); tray.Visible = false; var old = tray.Icon; tray.Dispose(); old?.Dispose(); settings?.Dispose(); base.ExitThreadCore();
    }
    static Bitmap SplitRing(string five, string ctx)
    {
        var bmp = new Bitmap(16, 16);
        for (int row = 0; row < 2; row++)
        {
            bool ok = int.TryParse((row == 0 ? five : ctx).TrimEnd('%'), out int pct);
            var active = row == 1 ? Color.White : pct < 10 ? Color.FromArgb(255, 59, 55) : pct < 30 ? Color.FromArgb(255, 155, 16) : Color.FromArgb(65, 255, 59);
            var track = row == 0 && ok && pct < 10 ? Color.FromArgb(142, 43, 44) : Color.FromArgb(65, 70, 76);
            for (int y = 0; y < 8; y++) for (int x = 0; x < 16; x++)
                {
                    int a = 0, b = 0;
                    for (int j = 0; j < 12; j++) for (int i = 0; i < 12; i++)
                        {
                            double dx = x + (i + .5) / 12 - 8, dy = y + 8 * row + (j + .5) / 12 - 8, r = dx * dx + dy * dy;
                            if (r > 62.41 || r < (row == 0 ? 11.56 : 24.01)) continue;
                            const double gap = 0.137; double angle = Math.Atan2(Math.Abs(dy), -dx); if (angle < gap || angle > Math.PI - gap) continue; double part = (angle - gap) / (Math.PI - 2 * gap);
                            if (ok && part < pct / 100.0) a++; else b++;
                        }
                    int n = a + b; if (n == 0) continue;
                    bmp.SetPixel(x, y + 8 * row, Color.FromArgb(255 * n / 144, (active.R * a + track.R * b) / n, (active.G * a + track.G * b) / n, (active.B * a + track.B * b) / n));
                }
        }
        return bmp;
    }
    void SetIcon(string five, string ctx)
    {
        var key = five + "/" + ctx; if (key == last) return;
        using var bmp = SplitRing(five, ctx); var h = bmp.GetHicon();
        try { using var icon = Icon.FromHandle(h); var prev = tray.Icon; tray.Icon = (Icon)icon.Clone(); prev?.Dispose(); last = key; }
        finally { DestroyIcon(h); }
    }
    QuotaSnapshot online;
    DateTimeOffset retryAfter = DateTimeOffset.MinValue;
    bool pending, fetching, offline;
    string syncStatus = "正在读取";
    long checkedReset;
    void Status(string text, bool running)
    {
        syncStatus = text; fetching = running;
        if (settings is { IsDisposed: false, Visible: true }) settings.RefreshStatus(text, running);
    }
    async void RefreshData(bool force = false)
    {
        if (closed) return;
        if (busy) { pending |= force && !fetching; return; }
        busy = true; var selected = pin;
        try
        {
            if (force) Status("查询额度中", true);
            var (v, id, choices, reset, weekReset, latest) = await Task.Run(() => SessionData.Read(root, selected));
            if (closed) return;
            var now = DateTimeOffset.UtcNow;
            var newest = online != null && online.At >= latest ? online.At : latest;
            long boundary = online != null && online.At >= latest ? (Plan.Pro ? online.WeekReset : online.Reset) : (Plan.Pro ? weekReset : reset);
            bool expired = boundary > 0 && boundary <= now.ToUnixTimeSeconds();
            if (force || (expired && checkedReset != boundary) || (now >= retryAfter && (expired || now - newest >= TimeSpan.FromMinutes(5) || newest == latest && v[1] == "--" && v[2] == "--")))
            {
                if (expired) checkedReset = boundary;
                Status("查询额度中", true);
                try { online = await Task.Run(QuotaSnapshot.Fetch); offline = false; }
                catch { offline = true; }
                retryAfter = DateTimeOffset.UtcNow.AddSeconds(offline ? 60 : 5);
            }
            if (closed) return;
            bool live = online != null && online.At >= latest;
            if (live)
            {
                var t = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                reset = online.Reset; weekReset = online.WeekReset;
                v[1] = reset > 0 && reset <= t ? "--" : online.Five;
                v[2] = online.WeekReset > 0 && online.WeekReset <= t ? "--" : online.Week;
            }
            var at = live ? online.At : latest;
            string stamp = at == DateTimeOffset.MinValue ? "暂无记录" : at.LocalDateTime.ToString(at.LocalDateTime.Date == DateTime.Today ? "HH:mm:ss" : "MM-dd HH:mm");
            Status((offline ? "查询失败 · " : live ? "账户 · " : "日志 · ") + stamp, false);
            if (selected != pin) return;
            chats = choices; shown = id;
            title = chats.FirstOrDefault(c => c.Id == id)?.Title ?? (selected == "" ? "暂无对话" : "锁定的会话不可用");
            values = v;
            if (settings is { IsDisposed: false, Visible: true }) settings.UpdateMonitor(v, title, pin != "");
            var mode = selected == "" ? "自动识别" : "已锁定";
            string top = Plan.Pro ? v[2] : v[1];
            string label = Plan.Pro ? "Pro · 本周" : "Plus · 5 小时";
            string other = Plan.Pro ? $"5 小时剩余 {v[1]}" : $"本周剩余 {v[2]}";
            SetIcon(top, v[0]);
            string shortTitle = title.Length > 40 ? title[..40] + "…" : title;
            var hint = $"Codex  {label}剩余 {top}\n下半圈 · 上下文 {v[0]}    {other}\n{mode} · {shortTitle}\n{syncStatus}";
            var daily = DailyUsage.Read(v[2], weekReset, at);
            orb.UpdateValues(top, v[0], hint + (Plan.Pro ? "\n" + daily.Hint : ""), Plan.Pro ? weekReset : reset, daily.Percent); if (hint != tray.Text) tray.Text = hint;
        }
        catch (Exception) { if (!closed) Status("读取失败，请重试", false); }
        finally { busy = false; if (!closed && (pending || selected != pin)) { bool next = pending; pending = false; RefreshData(next); } }
    }
}
