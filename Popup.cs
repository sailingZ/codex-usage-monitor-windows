using System.Drawing.Drawing2D;

static class Rounded
{
    public static GraphicsPath Path(RectangleF b, float radius)
    {
        var p = new GraphicsPath(); float d = Math.Min(radius * 2, Math.Min(b.Width, b.Height));
        p.AddArc(b.Left, b.Top, d, d, 180, 90); p.AddArc(b.Right - d, b.Top, d, d, 270, 90);
        p.AddArc(b.Right - d, b.Bottom - d, d, d, 0, 90); p.AddArc(b.Left, b.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p;
    }
    public static void Fill(Graphics g, Color c, RectangleF rect, float radius)
    {
        if (rect.Width <= 0) return;
        using var path = Path(rect, radius); using var brush = new SolidBrush(c);
        g.SmoothingMode = SmoothingMode.AntiAlias; g.FillPath(brush, path);
    }
}
sealed class SoftButton : Button
{
    bool over, pressed;
    public SoftButton() { DoubleBuffered = true; }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Parent.BackColor);
        var c = pressed ? ControlPaint.Dark(BackColor, .1f) : over ? ControlPaint.Light(BackColor, .10f) : BackColor;
        Rounded.Fill(g, c, new RectangleF(.5f, .5f, Width - 1, Height - 1), 8);
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
    }
}
class Popup : Form
{
    protected static readonly Color Bg = Color.FromArgb(31, 34, 39), Surface = Color.FromArgb(46, 51, 58), Line = Color.FromArgb(64, 70, 78), Muted = Color.FromArgb(175, 184, 194), Mint = Color.FromArgb(125, 226, 173), Active = Color.FromArgb(46, 73, 65);
    protected Font small = new("Microsoft YaHei UI", 13, FontStyle.Regular, GraphicsUnit.Pixel), strong = new("Microsoft YaHei UI", 15, FontStyle.Bold, GraphicsUnit.Pixel);
    readonly System.Windows.Forms.Timer outside = new() { Interval = 24 };
    bool armed; readonly EdgeLayer edge = new();
    protected Popup()
    {
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; TopMost = true; KeyPreview = true; AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true; Font = new Font("Microsoft YaHei UI", 14, FontStyle.Regular, GraphicsUnit.Pixel); BackColor = Bg; ForeColor = Color.WhiteSmoke;
        Deactivate += (_, _) => Dismiss();
        outside.Tick += (_, _) => CheckOutside(Cursor.Position, Control.MouseButtons);
    }
    internal void CheckOutside(Point at, MouseButtons buttons)
    {
        if (buttons == MouseButtons.None) { armed = true; return; }
        if (!armed) return;
        armed = false;
        if (!Region.IsVisible(PointToClient(at)) && !ContainsCapture(this)) Dismiss();
    }
    static bool ContainsCapture(Control c) => c.Capture || c.Controls.Cast<Control>().Any(ContainsCapture);
    protected void Dismiss() { if (!IsDisposed && !Disposing && Visible) { outside.Stop(); Hide(); Close(); } }
    protected override bool ProcessCmdKey(ref Message m, Keys key)
    {
        if (key == Keys.Escape) { Dismiss(); return true; }
        return base.ProcessCmdKey(ref m, key);
    }
    public virtual void OpenAt(Rectangle anchor)
    {
        var area = Screen.FromRectangle(anchor).WorkingArea;
        int x = anchor.Left - Width - 9; if (x < area.Left) x = anchor.Right + 9;
        Location = new Point(Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - Width)), Math.Clamp(anchor.Bottom - Height, area.Top, Math.Max(area.Top, area.Bottom - Height)));
        armed = Control.MouseButtons == MouseButtons.None; Show(); Activate(); if (!IsDisposed) { RefreshEdge(); if (!IsDisposed) outside.Start(); }
    }
    protected void RefreshEdge()
    {
        edge.Dispose(); try { edge.Attach(this, Bg, Line); } catch (System.ComponentModel.Win32Exception) { edge.Dispose(); using var fallback = Rounded.Path(ClientRectangle, 15); Region = new Region(fallback); }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
    }
    protected Label Caption(string text, int x, int y, int w, int h, Color color, Font font, ContentAlignment align = ContentAlignment.MiddleLeft)
    {
        var label = new Label { Text = text, Bounds = new Rectangle(x, y, w, h), TextAlign = align, AutoEllipsis = true, UseMnemonic = false, Font = font, ForeColor = color };
        Controls.Add(label); return label;
    }
    protected void Header(string title)
    {
        using var shape = Rounded.Path(Rectangle.Inflate(ClientRectangle, -2, -2), 13); Region = new Region(shape); Text = title; Caption(title, 12, 8, Width == 390 ? 161 : 110, 28, ForeColor, strong);
        var esc = Caption("Esc 关闭", Width - 100, 8, 84, 28, Muted, small, ContentAlignment.MiddleRight);
        esc.Cursor = Cursors.Hand; esc.Click += (_, _) => Dismiss();
    }
    protected override void Dispose(bool disposing) { if (disposing) { edge.Dispose(); outside.Dispose(); small.Dispose(); strong.Dispose(); } base.Dispose(disposing); }
}

abstract class ZoomPopup : Popup, IMessageFilter
{
    Size design;
    string zoomFile;
    protected virtual void ZoomChanged() {}
    protected virtual bool ScrollList(Point local, int steps, bool ctrl) => false;
    protected void SetupZoom(string filename)
    {
        design = ClientSize;
        zoomFile = Path.Combine(AppContext.BaseDirectory, filename);
        layout = Controls.Cast<Control>().Select(c => (c, c.Bounds, c.Font.Bold)).ToArray();
    }
    (Control control, Rectangle bounds, bool bold)[] layout;
    protected int ZoomPercent => zoom;
    int zoom = 100, wheel;
    protected float ScaleFactor => zoom / 100f;
    protected int Px(float n) => (int)Math.Round(n * ScaleFactor);
    protected Rectangle Box(float x, float y, float w, float h) => Rectangle.FromLTRB(Px(x), Px(y), Px(x+w), Px(y+h));
    public override void OpenAt(Rectangle anchor)
    {
        int initial = 120;
        var source = File.Exists(zoomFile) ? zoomFile : Path.Combine(AppContext.BaseDirectory, "panel-zoom.txt");
        try { if (int.TryParse(File.ReadAllText(source), out int saved)) initial = saved; }
        catch (IOException) {} catch (UnauthorizedAccessException) {}
        ResizePanel(initial, Screen.FromRectangle(anchor).WorkingArea, Point.Empty);
        base.OpenAt(anchor);
        if (!IsDisposed) Application.AddMessageFilter(this);
    }
    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg != 0x20A || !Visible) return false;
        var pt = new Point(unchecked((int)m.LParam.ToInt64()));
        if (!Bounds.Contains(pt)) return false;
        wheel += unchecked((short)(m.WParam.ToInt64() >> 16));
        int steps = wheel / 120;
        wheel %= 120;
        if (steps == 0 || ScrollList(PointToClient(pt), steps, (m.WParam.ToInt64() & 8) != 0)) return true;
        ResizePanel(zoom + steps * 10, Screen.FromPoint(pt).WorkingArea, pt);
        return true;
    }
    void ResizePanel(int requested, Rectangle area, Point pt)
    {
        int max = Math.Min(200, Math.Min(area.Width * 100 / design.Width, area.Height * 100 / design.Height));
        int next = Math.Clamp(requested, Math.Min(80, max), max);
        if (zoom == next) return;
        float ratio = (float)next / zoom;
        zoom = next;
        int w = Px(design.Width), h = Px(design.Height);
        int x = Math.Clamp(pt.X - (int)Math.Round((pt.X - Left)*ratio), area.Left, area.Right-w);
        int y = Math.Clamp(pt.Y - (int)Math.Round((pt.Y - Top)*ratio), area.Top, area.Bottom-h);
        SuspendLayout();
        var old = new[] {small, strong, Font};
        Font Scaled(Font f, int size) => new Font(f.FontFamily, size * ScaleFactor, f.Style, GraphicsUnit.Pixel);
        small = Scaled(small,13); strong = Scaled(strong,15);
        Font = Scaled(Font,14);
        Bounds = new Rectangle(x,y,w,h);
        foreach (var (c,b,bold) in layout)
        {
            if (c is not Panel) c.Font = bold ? strong : small;
            c.Bounds = Box(b.X,b.Y,b.Width,b.Height);
        }
        ZoomChanged();
        using var shape = Rounded.Path(Rectangle.Inflate(ClientRectangle,-2,-2),13);
        Region = new Region(shape);
        ResumeLayout(false);
        foreach (var font in old) font.Dispose();
        Invalidate(true);
        if (!Visible) return;
        RefreshEdge();
        try { File.WriteAllText(zoomFile, zoom.ToString()); }
        catch (IOException) {} catch (UnauthorizedAccessException) {}
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { Application.RemoveMessageFilter(this); Font.Dispose(); }
        base.Dispose(disposing);
    }
}

sealed class SettingsBox : ZoomPopup
{
    readonly Orb orb;
    readonly Button[] styles = new Button[3];
    readonly string[] keys = { "quiet", "balanced", "classic" };
    readonly Label status, chat; readonly Button auto, locked; readonly string[] stats = new string[3]; Font number = new("Segoe UI", 23, FontStyle.Bold, GraphicsUnit.Pixel);
    readonly Button show, startup;
    readonly LoginShortcut login = new();
    void ReadStartup()
    {
        try
        {
            bool on = login.Enabled();
            bool blocked = on && login.Blocked();
            startup.Text = blocked ? "系统已禁用" : on ? "开机自启 · 开" : "开机自启 · 关";
            Mark(startup, on && !blocked);
        }
        catch { startup.Text = "自启状态未知"; Mark(startup, false); }
    }
    void ToggleStartup()
    {
        try
        {
            if (login.Enabled() && login.Blocked())
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true }); return;
            }
            login.Toggle(); ReadStartup();
        }
        catch (Exception ex) { MessageBox.Show("无法更改开机自启。" + Environment.NewLine + ex.Message, "CodexStrip"); }
    }
    Button ActionButton(string text, int x, int y, int w, int h, Action run)
    {
        var b = new SoftButton { Text = text, FlatStyle = FlatStyle.Flat, BackColor = Surface, UseVisualStyleBackColor = false, ForeColor = ForeColor, Font = small, Bounds = new Rectangle(x, y, w, h), Cursor = Cursors.Hand, TabStop = false };
        b.FlatAppearance.BorderSize = 0; b.FlatAppearance.MouseOverBackColor = Color.FromArgb(61, 74, 78); b.FlatAppearance.MouseDownBackColor = Active;
        b.Click += (_, _) => run(); Controls.Add(b); return b;
    }
    static void Mark(Button b, bool on) { b.ForeColor = on ? Mint : Color.WhiteSmoke; b.BackColor = on ? Active : Surface; }
    void SetMode(bool pinned)
    {
        status.Text = pinned ? "已锁定" : "自动";
        Mark(auto, !pinned); Mark(locked, pinned);
        auto.FlatAppearance.MouseOverBackColor = pinned ? Surface : Active;
    }
    readonly Label stamp;
    readonly Button reload;
    readonly Button update;
    bool available;
    async void CheckUpdate()
    {
        if (available)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ReleaseCheck.Latest) { UseShellExecute = true }); }
            catch { update.Text = "重试打开"; }
            return;
        }
        update.Enabled = false;
        update.Text = "检查中…";
        try
        {
            var latest = await ReleaseCheck.LatestVersion();
            if (IsDisposed || Disposing) return;
            available = latest > ReleaseCheck.Installed;
            update.Text = available ? $"新版 {latest} ↗" : "已是最新";
            Mark(update, available);
        }
        catch (Exception)
        {
            if (!IsDisposed && !Disposing) update.Text = "失败 · 重试";
        }
        finally { if (!IsDisposed && !Disposing) update.Enabled = true; }
    }
    public void RefreshStatus(string text, bool running)
    {
        stamp.Text = text; reload.Text = running ? "刷新中…" : "刷新"; reload.Enabled = !running;
    }
    public void UpdateMonitor(string[] data, string name, bool pinned)
    {
        SetMode(pinned); chat.Text = name;
        if (stats[0] != data[1] || stats[1] != data[0] || stats[2] != data[2]) { stats[0] = data[1]; stats[1] = data[0]; stats[2] = data[2]; Invalidate(Box(10, 41, 340, 94)); }
    }
    void Sync()
    {
        show.Text = orb.Visible ? "隐藏悬浮球" : "显示悬浮球";
        for (int i = 0; i < 3; i++) Mark(styles[i], orb.Style == keys[i]);
    }
    public SettingsBox(Orb ball, string[] v, string title, bool pinned, Action follow, Action choose, Action refresh, Action quit)
    {
        orb = ball; ClientSize = new Size(360, 376); Header("Codex 监控");
        stats[0] = v[1]; stats[1] = v[0]; stats[2] = v[2];
        status = Caption("", 15, 141, 60, 28, Mint, small);
        chat = Caption(title, 76, 141, 269, 28, ForeColor, small);
        auto = ActionButton("自动识别", 14, 174, 162, 33, () => { SetMode(false); follow(); });
        locked = ActionButton("选择并锁定  ›", 184, 174, 162, 33, () => { Dismiss(); choose(); });
        SetMode(pinned);
        Caption("悬浮球样式", 15, 220, 95, 28, Muted, small); startup = ActionButton("", 116, 220, 110, 28, ToggleStartup); ReadStartup();
        show = ActionButton("", 234, 220, 112, 28, () => { orb.Toggle(); Sync(); });
        string[] labels = { "低调", "均衡", "经典" };
        for (int i = 0; i < 3; i++) { int j = i; styles[i] = ActionButton(labels[i], 14 + i * 113, 254, 106, 33, () => { orb.ChooseStyle(keys[j]); Sync(); }); }
        Button pro = null, plus = null; pro = ActionButton("Pro · 周额度", 14, 292, 162, 26, () => Pick(true));
        plus = ActionButton("Plus · 5 小时", 184, 292, 162, 26, () => Pick(false));
        void Highlight() { Mark(pro, Plan.Pro); Mark(plus, !Plan.Pro); Invalidate(); }
        void Pick(bool value) { if (Plan.Pro != value) { Plan.Select(value); Highlight(); refresh(); } }
        Highlight();
        stamp = Caption("", 122, 8, 138, 28, Muted, small, ContentAlignment.MiddleCenter); reload = ActionButton("刷新", 14, 328, 106, 34, refresh);
        update = ActionButton("检查更新", 127, 328, 106, 34, CheckUpdate);
        ActionButton("退出", 240, 328, 106, 34, () => { Dismiss(); quit(); });
        Sync();
        SetupZoom("panel-zoom.txt");
    }
    protected override void ZoomChanged()
    {
        var old = number;
        number = new Font(old.FontFamily, 23 * ScaleFactor, old.Style, GraphicsUnit.Pixel);
        old.Dispose();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e); var g = e.Graphics;
        string[] labels = { "5 小时剩余", "上下文估算", "本周剩余" };
        var align = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
        for (int i = 0; i < 3; i++)
        {
            int x = 14 + 113 * (Plan.Pro ? 2 - i : i);
            bool known = int.TryParse(stats[i]?.TrimEnd('%'), out int pct);
            Color accent = i == (Plan.Pro ? 2 : 0) ? Mint : i == 1 ? Color.FromArgb(151, 201, 255) : Color.FromArgb(198, 181, 255);
            if (known && i == (Plan.Pro ? 2 : 0) && pct < 30) accent = pct < 10 ? Color.Salmon : Color.FromArgb(255, 193, 91);
            Rounded.Fill(g, i == (Plan.Pro ? 2 : 0) ? Color.FromArgb(38, 58, 53) : Color.FromArgb(43, 48, 56), Box(x, 43, 106, 90), 11 * ScaleFactor);
            TextRenderer.DrawText(g, labels[i], Font, Box(x, 49, 106, 23), Color.FromArgb(215, 221, 228), align);
            TextRenderer.DrawText(g, stats[i] ?? "--", number, Box(x, 72, 106, 35), accent, align);
            Rounded.Fill(g, Color.FromArgb(68, 76, 84), Box(x + 12, 114, 82, 5), 2.5f * ScaleFactor);
            if (known && pct > 0) Rounded.Fill(g, accent, Box(x + 12, 114, Math.Max(2, 82 * pct / 100f), 5), 2.5f * ScaleFactor);
        }
        using var line = new Pen(Line); g.DrawLine(line, Px(15), Px(320), Px(345), Px(320));
    }
    protected override void Dispose(bool disposing) { if (disposing) { number.Dispose(); } base.Dispose(disposing); }
}
