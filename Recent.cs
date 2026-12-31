using System.Runtime.InteropServices;
enum ChatState { Attention, Running, Unread, Normal }
record ChatRow(string Id, string Title, string Time, ChatState State = ChatState.Normal);
static partial class History
{
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string file, out IntPtr db, int flags, IntPtr vfs);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_prepare_v2(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int len, out IntPtr st, IntPtr tail);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr st);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text(IntPtr st, int col);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr st);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_close(IntPtr db);
    public static string Link(string id) => "codex://threads/" + Guid.ParseExact(id, "D").ToString("D");
    // null means the index could not be read. An empty result is authoritative.
    public static List<ChatRow> Load(string path)
    {
        var rows = new List<ChatRow>(); IntPtr db = 0, st = 0;
        try
        {
            if (sqlite3_open_v2(Path.GetFullPath(path), out db, 1, 0) != 0) return null;
            const string sql = """
                SELECT id, substr(coalesce(nullif(trim(name),''),title,''),1,160),
                       coalesce(recency_at,updated_at)
                FROM threads
                WHERE archived=0 AND source IN ('vscode','cli','appServer')
                  AND (thread_source='user' OR thread_source IS NULL)
                  AND agent_role IS NULL AND attached_thread_parent_id IS NULL
                ORDER BY coalesce(recency_at_ms,recency_at*1000,updated_at_ms,updated_at*1000) DESC, id DESC
                """;
            if (sqlite3_prepare_v2(db, sql, -1, out st, 0) != 0) return null;
            string Field(int n) => Marshal.PtrToStringUTF8(sqlite3_column_text(st, n)) ?? "";
            int step;
            while ((step = sqlite3_step(st)) == 100)
            {
                if (!Guid.TryParseExact(Field(0), "D", out var id)) continue;
                var title = Field(1).ReplaceLineEndings(" ").Trim();
                var date = long.TryParse(Field(2), out var t) ? DateTimeOffset.FromUnixTimeSeconds(t).LocalDateTime : DateTime.MinValue;
                rows.Add(new(id.ToString(), title.Length > 0 ? title : "未命名对话", date.ToString(date.Date == DateTime.Today ? "HH:mm" : "MM/dd")));
            }
            if (step != 101) return null;
        }
        catch { return null; }
        finally { if (st != 0) sqlite3_finalize(st); if (db != 0) sqlite3_close(db); }
        return rows;
    }
}
sealed class RecentBox : ZoomPopup
{
    readonly TextBox search = new() { BorderStyle = BorderStyle.None, PlaceholderText = "搜索聊天标题" };
    readonly List<ChatRow> rows; readonly Action<string> open; readonly string shown;
    readonly List<ChatRow> matches = new();
    readonly int Y0; const int H = 36;
    readonly Label zoomHint;
    readonly Panel field = new() { BackColor = Bg, Bounds = new Rectangle(12, 42, 366, 34) };
    readonly int count;
    int top, selected = -1, drag = -1, pressed = -1;
    bool hover;
    int MaxTop => Math.Max(0, matches.Count - count);
    Rectangle Bar => Box(370, Y0, 16, count * H);
    Rectangle Thumb
    {
        get
        {
            int h = Math.Max(Px(24), Bar.Height * count / Math.Max(matches.Count, count));
            int w = Px(hover || drag >= 0 ? 7 : 5);
            return new Rectangle(Px(378) - w / 2, Bar.Top + (int)Math.Round((Bar.Height - h) * top / (double)Math.Max(1, MaxTop)), w, h);
        }
    }
    public RecentBox(List<ChatRow> all, string current, Action<string> onOpen, bool locking = false, Action<string> start = null)
    {
        rows = all; shown = current; open = onOpen;
        int extra = !locking && start != null ? 42 : 0; Y0 = 85 + extra; field.Top += extra; count = Math.Clamp(rows.Count, 2, 5); ClientSize = new Size(390, 98 + extra + H * count);
        Header(locking ? "选择并锁定监控会话" : "最近聊天");
        zoomHint = Caption("", 174, 8, 116, 28, Muted, small, ContentAlignment.MiddleCenter);
        if (extra > 0) {
            void AddNew(string label, string mode, int x) {
                var button = new SoftButton { Text = label, Bounds = new Rectangle(x,42,179,34), FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false, BackColor = Active, ForeColor = Mint, Font = small, Cursor = Cursors.Hand, TabStop = false };
                button.FlatAppearance.BorderSize = 0;
                button.Click += (_,_) => { Dismiss(); start("codex://threads/new?mode=" + mode); };
                Controls.Add(button);
            }
            AddNew("＋ 新建 GPT","chat",12);
            AddNew("＋ 新建 Codex","codex",199);
        }
        field.Paint += (_, e) => Rounded.Fill(e.Graphics, Surface, field.ClientRectangle, 9 * ScaleFactor);
        search.BackColor = Surface; search.ForeColor = ForeColor;
        field.Controls.Add(search); Controls.Add(field);
        search.TextChanged += (_, _) => Filter(); Filter();
        SetupZoom("recent-zoom.txt");
        ZoomChanged();
    }
    protected override void ZoomChanged()
    {
        zoomHint.Text = $"滚轮缩放 {ZoomPercent}%";
        search.Font = Font;
        search.Bounds = new Rectangle(Px(10), (field.Height - search.PreferredHeight) / 2, field.Width - 2 * Px(10), search.PreferredHeight);
        pressed = -1;
        hover = false;
    }
    protected override bool ScrollList(Point local, int steps, bool ctrl)
    {
        if (drag >= 0) return true;
        if (ctrl || local.Y < Bar.Top) return false;
        ScrollRows(-steps * 2);
        return true;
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
        if (matches.Count == 0) TextRenderer.DrawText(g, "没有匹配的聊天", Font, Box(10, Y0, 370, count * H), Muted, fmt | TextFormatFlags.HorizontalCenter);
        for (int i = 0; i < count && i + top < matches.Count; i++)
        {
            int y = Y0 + i * H; var row = matches[i + top];
            if (top + i == selected) { Rounded.Fill(g, Active, Box(9, y + 1, 359, H - 2), 8 * ScaleFactor); }
            if (row.Id == shown) { using var dot = new SolidBrush(Mint); g.FillEllipse(dot, Box(15, y + 15, 6, 6)); }
            TextRenderer.DrawText(g, row.Title, Font, Box(26, y, 281, H), ForeColor, fmt);
            if (row.State == ChatState.Normal)
                TextRenderer.DrawText(g, row.Time, small, Box(308, y, 56, H), Muted, fmt | TextFormatFlags.Right);
            else DrawState(g, row.State, y);
        }
        if (MaxTop == 0) return;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var t = Thumb;
        using var p = new Pen(drag >= 0 ? Mint : hover ? Muted : Color.FromArgb(100, 110, 120), t.Width) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
        g.DrawLine(p, Px(378), t.Top + t.Width / 2f, Px(378), t.Bottom - t.Width / 2f);
    }
    void DrawState(Graphics g, ChatState state, int y)
    {
        var (color, label) = state switch {
            ChatState.Attention => (Color.FromArgb(255,192,99), "待处理"),
            ChatState.Running => (Mint, "进行中"),
            _ => (Color.FromArgb(143,198,255), "已完成")
        };
        var saved = g.Save();
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TranslateTransform(Px(314), Px(y+18));
        g.ScaleTransform(ScaleFactor,ScaleFactor);
        using var pen = new Pen(color, 1.55f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
        if (state == ChatState.Running) {
            g.DrawArc(pen,-5,-5,10,10,-60,245);
            g.DrawArc(pen,-5,-5,10,10,213,22);
        } else if (state == ChatState.Attention) {
            g.DrawEllipse(pen,-5.5f,-5.5f,11,11);
            g.DrawLine(pen,0,-2.6f,0,.3f);
            g.DrawLine(pen,0,2.6f,0,2.7f);
        } else {
            g.DrawLine(pen,-5,0,-1,3.5f);
            g.DrawLine(pen,-1,3.5f,5,-3.5f);
        }
        g.Restore(saved);
        TextRenderer.DrawText(g,label,small,Box(322,y,44,H),color,TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.Right);
    }
    int Hit(Point p)
    {
        for (int i = 0; i < count && i + top < matches.Count; i++)
            if (Box(9, Y0 + i * H, 361, H).Contains(p)) return top + i;
        return -1;
    }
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
        if (drag >= 0) { int travel = Bar.Height - Thumb.Height; int target = (int)Math.Round((e.Y - Bar.Top - drag) * MaxTop / (double)travel); ScrollRows(target - top); return; }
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
