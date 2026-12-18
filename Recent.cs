using System.Runtime.InteropServices;
record ChatRow(string Id, string Title, string Time);
static class History
{
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string file, out IntPtr db, int flags, IntPtr vfs);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_prepare_v2(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int len, out IntPtr st, IntPtr tail);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr st);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text(IntPtr st, int col);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr st);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_close(IntPtr db);
    public static string Link(string id) => "codex://threads/" + Guid.ParseExact(id, "D").ToString("D");
    public static List<ChatRow> Load(string path)
    {
        var rows = new List<ChatRow>(); IntPtr db = 0, st = 0;
        try
        {
            if (sqlite3_open_v2(Path.GetFullPath(path), out db, 1, 0) != 0) return rows;
            const string sql = "SELECT id,substr(coalesce(nullif(trim(name),''),title,''),1,160),updated_at FROM threads WHERE archived=0 AND source IN ('vscode','cli','appServer') AND agent_role IS NULL AND attached_thread_parent_id IS NULL ORDER BY updated_at DESC LIMIT 200";
            if (sqlite3_prepare_v2(db, sql, -1, out st, 0) != 0) return rows;
            string Field(int n) => Marshal.PtrToStringUTF8(sqlite3_column_text(st, n)) ?? "";
            while (sqlite3_step(st) == 100)
            {
                if (!Guid.TryParseExact(Field(0), "D", out var id)) continue;
                var title = Field(1).ReplaceLineEndings(" ").Trim();
                var date = long.TryParse(Field(2), out var t) ? DateTimeOffset.FromUnixTimeSeconds(t).LocalDateTime : DateTime.MinValue;
                rows.Add(new(id.ToString(), title.Length > 0 ? title : "未命名对话", date.ToString(date.Date == DateTime.Today ? "HH:mm" : "MM/dd")));
            }
        }
        catch { }
        finally { if (st != 0) sqlite3_finalize(st); if (db != 0) sqlite3_close(db); }
        return rows;
    }
}
sealed class RecentBox : Popup
{
    readonly TextBox search = new() { BorderStyle = BorderStyle.None, PlaceholderText = "搜索聊天标题" };
    readonly List<ChatRow> rows; readonly Action<string> open; readonly string shown;
    readonly List<ChatRow> matches = new();
    const int Y0 = 85, H = 36;
    readonly int count;
    int top, selected = -1, drag = -1, pressed = -1;
    bool hover;
    int MaxTop => Math.Max(0, matches.Count - count);
    Rectangle Bar => new(370, Y0, 16, count * H);
    Rectangle Thumb
    {
        get
        {
            int h = Math.Max(24, Bar.Height * count / Math.Max(matches.Count, count));
            int w = hover || drag >= 0 ? 7 : 5;
            return new Rectangle(378 - w / 2, Y0 + (int)Math.Round((Bar.Height - h) * top / (double)Math.Max(1, MaxTop)), w, h);
        }
    }
    public RecentBox(List<ChatRow> all, string current, Action<string> onOpen, bool locking = false)
    {
        rows = all; shown = current; open = onOpen;
        count = Math.Clamp(rows.Count, 2, 5); ClientSize = new Size(390, 98 + H * count);
        Header(locking ? "选择并锁定监控会话" : "最近聊天");
        var field = new Panel { BackColor = Surface, Bounds = new Rectangle(12, 42, 366, 34) };
        field.BackColor = Bg; field.Paint += (_, e) => Rounded.Fill(e.Graphics, Surface, new RectangleF(0, 0, field.Width, field.Height), 9); search.Bounds = new Rectangle(10, 6, 346, 24); search.BackColor = Surface; search.ForeColor = ForeColor; field.Controls.Add(search); Controls.Add(field);
        search.TextChanged += (_, _) => Filter(); Filter();
        search.MouseWheel += (_, e) => ScrollRows(-Math.Sign(e.Delta) * 2);
    }
    void Filter()
    {
        selected = -1; top = 0; matches.Clear(); var q = search.Text.Trim();
        matches.AddRange(rows.Where(row => row.Title.Contains(q, StringComparison.OrdinalIgnoreCase))); Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e); var g = e.Graphics;
        var fmt = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        if (matches.Count == 0) TextRenderer.DrawText(g, "没有匹配的聊天", Font, new Rectangle(10, Y0, 370, count * H), Muted, fmt | TextFormatFlags.HorizontalCenter);
        for (int i = 0; i < count && i + top < matches.Count; i++)
        {
            int y = Y0 + i * H; var row = matches[i + top];
            if (top + i == selected) { Rounded.Fill(g, Active, new RectangleF(9, y + 1, 359, H - 2), 8); }
            if (row.Id == shown) { using var dot = new SolidBrush(Mint); g.FillEllipse(dot, 15, y + 15, 6, 6); }
            TextRenderer.DrawText(g, row.Title, Font, new Rectangle(26, y, 281, H), ForeColor, fmt);
            TextRenderer.DrawText(g, row.Time, small, new Rectangle(308, y, 56, H), Muted, fmt | TextFormatFlags.Right);
        }
        if (MaxTop == 0) return;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var t = Thumb;
        using var p = new Pen(drag >= 0 ? Mint : hover ? Muted : Color.FromArgb(100, 110, 120), t.Width) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
        g.DrawLine(p, 378, t.Top + t.Width / 2f, 378, t.Bottom - t.Width / 2f);
    }
    int Hit(Point p) => p.X >= 9 && p.X < 370 && p.Y >= Y0 && p.Y < Bar.Bottom && top + (p.Y - Y0) / H < matches.Count ? top + (p.Y - Y0) / H : -1;
    void ScrollRows(int delta) { selected = -1; pressed = -1; top = Math.Clamp(top + delta, 0, MaxTop); Invalidate(); }
    protected override void OnMouseWheel(MouseEventArgs e) => ScrollRows(-Math.Sign(e.Delta) * 2);
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e); if (e.Button != MouseButtons.Left) return;
        pressed = Hit(e.Location);
        if (MaxTop > 0 && Bar.Contains(e.Location))
        {
            var t = Thumb;
            if (e.Y >= t.Top && e.Y < t.Bottom) { drag = e.Y - t.Top; Capture = true; Invalidate(); }
            else ScrollRows(e.Y < t.Top ? -count : count);
        }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (drag >= 0) { int travel = Bar.Height - Thumb.Height; int target = (int)Math.Round((e.Y - Y0 - drag) * MaxTop / (double)travel); ScrollRows(target - top); return; }
        bool across = Bar.Contains(e.Location) && MaxTop > 0;
        if (hover != across) { hover = across; Invalidate(Bar); }
        Cursor = across || Hit(e.Location) >= 0 ? Cursors.Hand : Cursors.Default;
    }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(Bar); }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) { drag = -1; Invalidate(Bar); } }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e); if (e.Button != MouseButtons.Left) return; int i = pressed; pressed = -1; drag = -1; Capture = false;
        if (i >= 0 && i == Hit(e.Location)) Pick(i);
    }
    protected override bool ProcessCmdKey(ref Message m, Keys key)
    {
        if (key == Keys.Enter) { Pick(selected < 0 ? top : selected); return true; }
        if (key == Keys.Up || key == Keys.Down)
        {
            if (matches.Count > 0)
            {
                selected = selected < 0 ? top : Math.Clamp(selected + (key == Keys.Up ? -1 : 1), 0, matches.Count - 1);
                top = Math.Clamp(top, selected - count + 1, selected); Invalidate();
            }
            return true;
        }
        return base.ProcessCmdKey(ref m, key);
    }
    void Pick(int i) { if (i < 0 || i >= matches.Count) return; var row = matches[i]; Dismiss(); open(row.Id); }
    public override void OpenAt(Rectangle anchor) { base.OpenAt(anchor); if (!IsDisposed) search.Focus(); }
}


