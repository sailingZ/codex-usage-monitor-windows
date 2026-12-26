using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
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
    Dictionary<string, string> names = new();
    Dictionary<string, string> Titles()
    {
        var result = new Dictionary<string, string>();
        try
        {
            using var file = File.Open(Path.Combine(root, "..", "session_index.jsonl"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(file);
            while (sr.ReadLine() is string line)
            {
                try
                {
                    using var doc = JsonDocument.Parse(line); var row = doc.RootElement;
                    if (row.TryGetProperty("id", out var id) && row.TryGetProperty("thread_name", out var name) && !string.IsNullOrWhiteSpace(name.GetString())) result[id.GetString()] = name.GetString().ReplaceLineEndings(" ");
                }
                catch (JsonException) { }
            }
        }
        catch (IOException) { }
        return result;
    }
    void SelectThread(string id) { pin = id; RefreshData(); }
    void ShowSettings(Rectangle anchor)
    {
        if (settings != null && !settings.IsDisposed) settings.Close();
        if (recent != null && !recent.IsDisposed) recent.Close();
        settings = new SettingsBox(orb, values, title, pin != "", () => SelectThread(""), () =>
        {
            recent = new RecentBox(names.Select(k => new ChatRow(k.Key, k.Value, "")).ToList(), shown, SelectThread, true);
            recent.OpenAt(anchor);
        }, () => RefreshData(true), ExitThread); settings.RefreshStatus(syncStatus, fetching);
        settings.OpenAt(anchor);
    }
    RecentBox recent;
    void OpenRecent()
    {
        if (recent != null && !recent.IsDisposed) { recent.Close(); return; }
        var rows = History.Load(Path.Combine(root, "..", "state_5.sqlite"));
        if (rows.Count == 0) rows = names.Select(k => new ChatRow(k.Key, k.Value, "")).ToList();
        recent = new RecentBox(rows, shown, id =>
        {
            try
            {
                using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(History.Link(id)) { UseShellExecute = true });
                if (pin != "") SelectThread(id);
            }
            catch { tray.ShowBalloonTip(3500, "Codex", "未能打开对话，请检查 Windows 的 codex 链接关联。", ToolTipIcon.Warning); }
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
    static long ResetTime(JsonElement q, string key, int duration)
    {
        if (!q.TryGetProperty(key, out var w) || w.ValueKind != JsonValueKind.Object) return 0;
        if (w.TryGetProperty("window_minutes", out var length) && length.ValueKind == JsonValueKind.Number && length.GetInt32() != duration) return 0;
        return w.TryGetProperty("resets_at", out var r) && r.ValueKind == JsonValueKind.Number && r.TryGetInt64(out long t) ? t : 0;
    }
    static string Quota(JsonElement q, string k)
    {
        if (!q.TryGetProperty(k, out var x) || x.ValueKind != JsonValueKind.Object || !x.TryGetProperty("used_percent", out var u) || u.ValueKind != JsonValueKind.Number) return "--";
        if (x.TryGetProperty("resets_at", out var e) && e.ValueKind == JsonValueKind.Number && e.GetInt64() <= DateTimeOffset.UtcNow.ToUnixTimeSeconds()) return "--";
        return $"{Math.Clamp(100 - u.GetDouble(), 0, 100):0}%";
    }
    (string[], string, string, Dictionary<string, string>, long, long, DateTimeOffset) Read(string selected)
    {
        var titles = Titles(); var choices = new Dictionary<string, string>();
        var v = new[] { "--", "--", "--" }; string info = "等待该对话的用量记录", quotaInfo = "", id = selected;
        long reset = 0, weekReset = 0; DateTimeOffset latest = DateTimeOffset.MinValue;
        var logs = new DirectoryInfo(root).EnumerateFiles("rollout-*.jsonl", SearchOption.AllDirectories).OrderByDescending(f => f.LastWriteTimeUtc);
        foreach (var f in logs)
        {
            var stem = Path.GetFileNameWithoutExtension(f.Name); if (stem.Length < 36) continue;
            var key = stem[^36..]; if (!Guid.TryParse(key, out _)) continue;
            var name = titles.GetValueOrDefault(key, "对话 " + key[^6..]);
            if (!titles.ContainsKey(key) && key != selected)
            {
                try
                {
                    using var head = new StreamReader(File.Open(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                    using var meta = JsonDocument.Parse(head.ReadLine() ?? "{}");
                    if (meta.RootElement.GetProperty("payload").TryGetProperty("source", out var src) && src.ValueKind == JsonValueKind.Object && src.TryGetProperty("subagent", out _)) continue;
                }
                catch { continue; }
            }
            choices[key] = name;
            if (id == "") id = key;
            if (key != id && new DateTimeOffset(f.LastWriteTimeUtc) < latest) continue;
            try
            {
                using var fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                fs.Position = Math.Max(0, fs.Length - 1024 * 1024);
                using var reader = new StreamReader(fs, Encoding.UTF8);
                foreach (var line in reader.ReadToEnd().Split('\n').Reverse())
                {
                    if (!line.Contains("\"token_count\"")) continue;
                    try
                    {
                        using var doc = JsonDocument.Parse(line); var item = doc.RootElement; var p = item.GetProperty("payload"); if (p.GetProperty("type").GetString() != "token_count") continue;
                        var date = item.GetProperty("timestamp").GetDateTimeOffset();
                        if (key == id && v[0] == "--" && p.TryGetProperty("info", out var i) && i.ValueKind == JsonValueKind.Object)
                        {
                            var used = i.GetProperty("last_token_usage").GetProperty("input_tokens").GetDouble(); var total = i.GetProperty("model_context_window").GetDouble();
                            if (total > 0) { v[0] = $"{used / total:0%}"; info = $"上下文估算 {used:N0} / {total:N0} · {date.LocalDateTime:MM-dd HH:mm}"; }
                        }
                        if (date > latest && p.TryGetProperty("rate_limits", out var q) && q.ValueKind == JsonValueKind.Object && (!q.TryGetProperty("limit_id", out var lid) || lid.GetString() == "codex"))
                        {
                            bool weekly = q.TryGetProperty("primary", out var main) && main.ValueKind == JsonValueKind.Object &&
                                main.TryGetProperty("window_minutes", out var minutes) && minutes.ValueKind == JsonValueKind.Number && minutes.GetInt32() == 10080;
                            var weekKey = weekly ? "primary" : "secondary";
                            reset = ResetTime(q, "primary", 300);
                            weekReset = ResetTime(q, weekKey, 10080);
                            v[1] = weekly ? "--" : Quota(q, "primary");
                            v[2] = Quota(q, weekKey); latest = date; quotaInfo = $"\n5 小时剩余 {v[1]}   每周剩余 {v[2]}\n额度快照 {date.LocalDateTime:MM-dd HH:mm}";
                        }
                        if ((key != id || v[0] != "--") && date <= latest) break;
                    }
                    catch (Exception) { }
                }
            }
            catch (IOException) { }
        }
        return (v, info + quotaInfo, id, choices, reset, weekReset, latest);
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
            var (v, s, id, choices, reset, weekReset, latest) = await Task.Run(() => Read(selected));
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
            names = choices; shown = id; title = names.GetValueOrDefault(id, "暂无对话"); values = v;
            if (settings is { IsDisposed: false, Visible: true }) settings.UpdateMonitor(v, title, pin != "");
            var mode = selected == "" ? "自动识别" : "已锁定";
            string top = Plan.Pro ? v[2] : v[1];
            string label = Plan.Pro ? "Pro · 本周" : "Plus · 5 小时";
            string other = Plan.Pro ? $"5 小时剩余 {v[1]}" : $"本周剩余 {v[2]}";
            SetIcon(top, v[0]);
            string shortTitle = title.Length > 40 ? title[..40] + "…" : title;
            var hint = $"Codex  {label}剩余 {top}\n下半圈 · 上下文 {v[0]}    {other}\n{mode} · {shortTitle}\n{syncStatus}";
            orb.UpdateValues(top, v[0], hint, Plan.Pro ? weekReset : reset); if (hint != tray.Text) tray.Text = hint;
        }
        catch (Exception) { if (!closed) Status("读取失败，请重试", false); }
        finally { busy = false; if (!closed && (pending || selected != pin)) { bool next = pending; pending = false; RefreshData(next); } }
    }
}
