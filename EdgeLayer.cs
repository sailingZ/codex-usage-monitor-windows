using System.Runtime.InteropServices;
using System.Drawing.Imaging;
// A click-through rim covers the hard Win32 clipping region without covering the controls.
sealed class EdgeLayer : NativeWindow, IDisposable
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Blend { public byte Op, Flags, Alpha, Format; }
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dc, ref Point pos, ref Size size, IntPtr source, ref Point origin, uint key, ref Blend blend, uint flags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    public void Dispose() { if (Handle != 0) DestroyHandle(); }
    public static Bitmap Render(Size size, Color bg, Color stroke)
    {
        int w = size.Width, h = size.Height;
        var image = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        // Sample just the outer four pixels. Coverage along each arc is symmetric.
        for (int y = 0; y < (h + 1) / 2; y++) for (int x = 0; x < (w + 1) / 2; x++)
            {
                if (x >= 4 && y >= 4 && (x >= 15 || y >= 15)) continue;
                int border = 0, fill = 0;
                if (x >= 15 || y >= 15) { if (Math.Min(x, y) == 0) border = 256; else fill = 256; }
                else for (int j = 0; j < 16; j++) for (int i = 0; i < 16; i++)
                        {
                            double dx = 15 - x - (i + .5) / 16, dy = 15 - y - (j + .5) / 16;
                            double r = dx * dx + dy * dy;
                            if (r > 225 || r < 121) continue;
                            if (r > 196) border++; else fill++;
                        }
                int sum = border + fill; if (sum == 0) continue;
                int Mix(int a, int b) => (border * a + fill * b + sum / 2) / sum;
                var c = Color.FromArgb((sum * 255 + 128) / 256, Mix(stroke.R, bg.R), Mix(stroke.G, bg.G), Mix(stroke.B, bg.B));
                image.SetPixel(x, y, c); image.SetPixel(w - 1 - x, y, c); image.SetPixel(x, h - 1 - y, c); image.SetPixel(w - 1 - x, h - 1 - y, c);
            }
        return image;
    }
    public void Attach(Form owner, Color bg, Color stroke)
    {
        CreateHandle(new CreateParams { Parent = owner.Handle, Style = unchecked((int)0x80000000), ExStyle = 0x80000 | 0x80 | 0x20 | 0x08000000 | 8, X = owner.Left, Y = owner.Top, Width = owner.Width, Height = owner.Height });
        using var img = Render(owner.Size, bg, stroke);
        var dc = CreateCompatibleDC(0); var bitmap = img.GetHbitmap(Color.FromArgb(0)); var previous = SelectObject(dc, bitmap);
        try
        {
            var pos = owner.Location; var size = owner.Size; var origin = Point.Empty;
            var blend = new Blend { Alpha = 255, Format = 1 };
            if (!UpdateLayeredWindow(Handle, 0, ref pos, ref size, dc, ref origin, 0, ref blend, 2)) throw new System.ComponentModel.Win32Exception();
        }
        finally { SelectObject(dc, previous); DeleteObject(bitmap); DeleteDC(dc); }
        ShowWindow(Handle, 4);

    }
}


