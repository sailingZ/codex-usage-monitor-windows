using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

sealed class Orb : Form
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Blend { public byte Op, Flags, Alpha, Format; }
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dc, ref Point pos, ref Size size, IntPtr source, ref Point origin, uint key, ref Blend blend, uint flags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x80; return cp; } }
    protected override bool ShowWithoutActivation => true;
    readonly ToolTip tip = new() { ShowAlways = true, InitialDelay = 1250, AutoPopDelay = 14000 };
    readonly string path = Path.Combine(AppContext.BaseDirectory, "orb.json");
    record Pref(int X, int Y, int Diameter, bool Enabled, string Style = null, int ClassicSize = 72, int QuietSize = 44, int BalancedSize = 0);
    public string Style { get; private set; } = "balanced";
    int classicSize = 72, quietSize = 44, balancedSize = 48;
    int SelectedSize => Style switch { "quiet" => quietSize, "classic" => classicSize, _ => balancedSize };
    void RememberSize()
    {
        if (Style == "quiet") quietSize = Width;
        else if (Style == "classic") classicSize = Width;
        else balancedSize = Width;
    }
    public void ChooseStyle(string style)
    {
        RememberSize();
        Style = style;
        ScaleTo(SelectedSize);
    }
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point pt);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint mode);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int max);
    readonly System.Windows.Forms.Timer watch = new() { Interval = 300 };
    void RaiseOrb()
    {
        if (Visible && IsHandleCreated) SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0053);
    }
    internal bool HitOrb() => WindowFromPoint(new Point(Left + Width / 2, Top + Height / 2)) == Handle;
    void CheckLevel()
    {
        if (!Visible || !IsHandleCreated) return;
        var point = new Point(Left + Width / 2, Top + Height / 2);
        var hit = WindowFromPoint(point);
        if (hit == Handle || hit == 0) return;
        GetWindowThreadProcessId(hit, out var pid);
        if (pid == Environment.ProcessId) return;
        var top = GetAncestor(hit, 2);
        RaiseOrb();
        if (HitOrb()) return;
        var c = new System.Text.StringBuilder(128); GetClassName(top, c, 128);
        if (c.ToString() is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
        {
            RaiseOrb();
            if (!HitOrb() && drag == null && WindowFromPoint(point) == hit)
            {
                var area = Screen.FromPoint(point).WorkingArea;
                Location = new Point(Math.Clamp(Left, area.Left, area.Right - Width), Math.Clamp(Top, area.Top, area.Bottom - Height));
                RaiseOrb(); Save();
            }
        }
    }
    public event Action RecentRequested; bool moved; Point press; Point? drag; bool enabledOnStart = true; string five = "--", ctx = "--"; public Orb()
    {
        AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; TopMost = true; Text = "Codex 悬浮球"; Cursor = Cursors.Hand;
        MouseEnter += (_, _) => SetHover(true);
        MouseLeave += (_, _) => SetHover(false);
        VisibleChanged += (_, _) => { if (!Visible) hover = false; };
        watch.Tick += (_, _) => CheckLevel(); VisibleChanged += (_, _) => { if (!IsDisposed && !Disposing) { watch.Enabled = Visible; if (Visible) RaiseOrb(); } };
        SetDefault();
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<Pref>(File.ReadAllText(path)) is Pref p)
            {
                enabledOnStart = p.Enabled;
                Style = p.BalancedSize > 0 && p.Style is "quiet" or "classic" ? p.Style : "balanced"; balancedSize = p.BalancedSize > 0 ? Math.Clamp(p.BalancedSize, 40, 240) : 48;
                classicSize = Math.Clamp(p.Style == null ? p.Diameter : p.ClassicSize, 40, 240);
                quietSize = Math.Clamp(p.QuietSize, 40, 240);
                int d = SelectedSize, delta = (p.Diameter - d) / 2;
                Place(new Point(p.X + delta, p.Y + delta), d);
            }
        }
        catch (Exception) { }
        MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) { drag = e.Location; press = Cursor.Position; moved = false; Capture = true; tip.Hide(this); } };
        MouseMove += (_, e) => { if (drag is Point p && Capture) { var c = Cursor.Position; if (!moved && Math.Abs(c.X - press.X) < 5 && Math.Abs(c.Y - press.Y) < 5) return; moved = true; Location = new Point(c.X - p.X, c.Y - p.Y); } };
        MouseUp += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || drag == null) return; drag = null; Capture = false;
            if (moved) { Place(Location, Width); RaiseOrb(); Save(); } else if (ClientRectangle.Contains(e.Location)) BeginInvoke(new Action(() => RecentRequested?.Invoke()));
        };
        MouseCaptureChanged += (_, _) => { if (!Capture && drag != null) { drag = null; Place(Location, Width); RaiseOrb(); Save(); } };
        MouseWheel += (_, e) => { if (drag == null) ScaleTo(Width + Math.Sign(e.Delta) * 4); };
        FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); Save(); } };
    }
    void Place(Point p, int d)
    {
        var r = Screen.FromPoint(new Point(p.X + d / 2, p.Y + d / 2)).Bounds;
        Bounds = new Rectangle(Math.Clamp(p.X, r.Left, r.Right - d), Math.Clamp(p.Y, r.Top, r.Bottom - d), d, d);
    }
    void SetDefault() { var r = Screen.PrimaryScreen.WorkingArea; Place(new Point(r.Right - 100, r.Bottom - 164), Style == "quiet" ? 44 : Style == "classic" ? 72 : 48); }
    public void StartOrb() { if (enabledOnStart) { Show(); DrawOrb(); RaiseOrb(); } Save(); }
    public void Toggle() { if (Visible) Hide(); else { Place(Location, Width); Show(); DrawOrb(); RaiseOrb(); } Save(); }
    public void ResetOrb() { SetDefault(); Show(); DrawOrb(); RaiseOrb(); Save(); }
    public void ScaleTo(int d)
    {
        d = Math.Clamp(d, 40, 240); int delta = (Width - d) / 2; Place(new Point(Left + delta, Top + delta), d);
        if (!Visible) Show(); DrawOrb(); RaiseOrb(); Save();
    }
    void Save() { RememberSize(); try { File.WriteAllText(path, JsonSerializer.Serialize(new Pref(Left, Top, Width, Visible, Style, classicSize, quietSize, balancedSize))); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    bool hover;
    long resetAt;
    int lastMinute = -2;
    void SetHover(bool on)
    {
        if (hover == on) return;
        hover = on; if (Visible) DrawOrb();
    }
    internal static int Minutes(long reset, long now)
    {
        if (reset <= 0 || reset > now + (Plan.Pro ? 604800 : 18000)) return -1;
        return (int)((Math.Max(0, reset - now) + 59) / 60);
    }
    int Remaining() => Minutes(resetAt, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    bool lastPro;
    int dailyPercent = -1;
    public void UpdateValues(string a, string b, string hint, long reset = 0, int daily = -1)
    {
        resetAt = reset;
        var s = hint + "\n单击切换聊天 · 拖动移动 · 滚轮缩放 · 右键设置";
        if (tip.GetToolTip(this) != s) tip.SetToolTip(this, s);
        bool changed = dailyPercent != daily; dailyPercent = daily;
        if (!changed && lastPro == Plan.Pro && five == a && ctx == b && lastMinute == Remaining()) return; five = a; ctx = b; if (Visible) DrawOrb();
    }
    public static Bitmap RenderOrb(int d, string upper, string lower)
    {
        var img = new Bitmap(d, d, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(img);
        g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using var bg = new LinearGradientBrush(new Rectangle(0, 0, d, d), Color.FromArgb(252, 37, 43, 50), Color.FromArgb(252, 16, 19, 23), 90f);
        g.FillEllipse(bg, 0, 0, d - 1, d - 1);
        float mid = (d - 1) / 2f;
        for (int i = 0; i < 2; i++)
        {
            bool ok = int.TryParse((i == 0 ? upper : lower).TrimEnd('%'), out int pct);
            var color = i == 1 ? Color.White : pct < 10 ? Color.FromArgb(255, 59, 55) : pct < 30 ? Color.FromArgb(255, 155, 16) : Color.FromArgb(65, 255, 59);
            float w = d * (i == 0 ? .094f : .062f), r = mid - d * .043f - w / 2;
            var rect = new RectangleF(mid - r, mid - r, 2 * r, 2 * r);
            using var pen = new Pen(i == 0 && ok && pct < 10 ? Color.FromArgb(142, 43, 44) : Color.FromArgb(75, 82, 91), w) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            int dir = i == 0 ? 1 : -1; float start = 180 + dir * 11;
            g.DrawArc(pen, rect, start, dir * 158);
            if (ok && pct > 0) { pen.Color = color; g.DrawArc(pen, rect, start, dir * 158 * pct / 100f); }
        }
        return img;
    }
    public static Bitmap RenderMinimal(int d, string upper, string lower, bool balanced)
    {
        var img = new Bitmap(d, d, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(img);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var shade = new SolidBrush(Color.FromArgb(balanced ? 150 : 92, 29, 35, 40));
        g.FillEllipse(shade, .5f, .5f, d - 1f, d - 1f);
        for (int i = 0; i < 2; i++)
        {
            bool ok = int.TryParse((i == 0 ? upper : lower).TrimEnd('%'), out int pct);
            float w = balanced ? d * (i == 0 ? 3.5f : 2.5f) / 48f : i == 0 ? Math.Max(2.4f, d * .056f) : Math.Max(1.7f, d * .039f);
            float inset = d * (balanced ? .063f : .085f) + w / 2;
            var rect = new RectangleF(inset, inset, d - 2 * inset, d - 2 * inset);
            int dir = i == 0 ? 1 : -1; float start = 180 + dir * 9;
            using var pen = new Pen(Color.FromArgb(balanced ? 135 : 85, 91, 101, 107), w) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(pen,rect,start,dir*162);
            if (!ok || pct == 0) continue;
            pen.Color = balanced ? (i == 1 ? Color.FromArgb(215, 230, 234, 236) : pct < 10 ? Color.FromArgb(245, 250, 114, 103) : pct < 30 ? Color.FromArgb(242, 251, 181, 89) : Color.FromArgb(243, 115, 228, 155)) : i == 1 ? Color.FromArgb(160, 221, 226, 228) : pct < 10 ? Color.FromArgb(218, 219, 134, 122) : pct < 30 ? Color.FromArgb(210, 216, 177, 116) : Color.FromArgb(210, 141, 202, 174);
            g.DrawArc(pen, rect, start, dir * 162 * pct / 100f);
        }
        return img;
    }
    void DrawOrb()
    {
        using var img = Style == "classic" ? RenderOrb(Width, five, ctx) : RenderMinimal(Width, five, ctx, Style == "balanced");
        lastPro = Plan.Pro; lastMinute = Remaining(); Tide.Paint(img, lastMinute, hover, Style, dailyPercent);
        var dc = CreateCompatibleDC(IntPtr.Zero); var bitmap = img.GetHbitmap(Color.FromArgb(0)); var previous = SelectObject(dc, bitmap);
        try
        {
            var p = Location; var sz = img.Size; var origin = Point.Empty; var blend = new Blend { Alpha = 255, Format = 1 };
            if (!UpdateLayeredWindow(Handle, 0, ref p, ref sz, dc, ref origin, 0, ref blend, 2)) throw new System.ComponentModel.Win32Exception();
        }
        finally { SelectObject(dc, previous); DeleteObject(bitmap); DeleteDC(dc); }
    }
    protected override void Dispose(bool disposing) { if (disposing) { watch.Dispose(); tip.Dispose(); } base.Dispose(disposing); }
}
