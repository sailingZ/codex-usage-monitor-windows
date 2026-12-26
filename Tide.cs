using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
static class Tide
{
    internal static string Time(int minutes) => minutes < 0 ? "–:––" : $"{minutes / 60}:{minutes % 60:00}";
    public static void Paint(Bitmap target, int minutes, bool hover, string style)
    {
        int d = target.Width, k = d <= 96 ? 4 : 2;
        float mid = style == "classic" ? (d - 1) / 2f : d / 2f;
        float r = d * .298f;
        using var layer = new Bitmap(d * k, d * k, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(layer))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.ScaleTransform(k, k); g.TranslateTransform(mid, mid);
            var bounds = new RectangleF(-r, -r, 2 * r, 2 * r);
            bool quiet = style == "quiet";
            using var well = new SolidBrush(style == "classic" ? Color.FromArgb(75, 82, 91) : Color.FromArgb(quiet ? 85 : 135, 91, 101, 107));
            g.FillEllipse(well, bounds);
            if (minutes > 0)
            {
                float fraction = Math.Clamp(minutes / (Plan.Pro ? 10080f : 300f), 0, 1), y = r * (1 - 2 * fraction);
                float amp = r * .046f * Math.Min(1, Math.Min(fraction, 1 - fraction) * 10);
                using var mask = new GraphicsPath(); mask.AddEllipse(bounds); g.SetClip(mask);
                using var wave = new GraphicsPath();
                wave.AddBezier(-r, y, -r * .34f, y - amp * 2.3f, r * .34f, y + amp * 2.3f, r, y);
                using var water = (GraphicsPath)wave.Clone(); water.AddLine(r, y, r, r + 1); water.AddLine(r, r + 1, -r, r + 1); water.CloseFigure();
                var top = Color.FromArgb(31, 255, 255, 255);
                var bottom = Color.FromArgb(0, 255, 255, 255);
                using var fill = new LinearGradientBrush(new RectangleF(-r, y - amp - 1, 2 * r, Math.Max(2, r - y + amp + 2)), top, bottom, 90f);
                g.FillPath(fill, water);
                using var lip = new Pen(Color.FromArgb(156, 255, 255, 255), Math.Max(.65f, d * .010f)); if (fraction < 1) g.DrawPath(lip, wave);

                g.ResetClip();
            }
            if (hover)
            {
                using var shade = new SolidBrush(Color.FromArgb(59, 6, 17, 29)); g.FillEllipse(shade, bounds);
                using var family = new FontFamily("Segoe UI"); using var path = new GraphicsPath();
                path.AddString(Time(minutes), family, (int)FontStyle.Bold, 100, PointF.Empty, StringFormat.GenericTypographic);
                var rect = path.GetBounds(); float s = Math.Min(r * 1.64f / rect.Width, r * .76f / rect.Height);
                using var mat = new Matrix(s, 0, 0, s, -(rect.X + rect.Width / 2) * s, -(rect.Y + rect.Height / 2) * s);
                path.Transform(mat);
                using var shadow = new Pen(Color.FromArgb(78, 9, 21, 33), d * .022f) { LineJoin = LineJoin.Round };
                g.DrawPath(shadow, path); g.FillPath(Brushes.White, path);
            }
        }
        using var dest = Graphics.FromImage(target);
        dest.InterpolationMode = InterpolationMode.HighQualityBicubic; dest.PixelOffsetMode = PixelOffsetMode.HighQuality;
        dest.DrawImage(layer, new Rectangle(0, 0, d, d), 0, 0, d * k, d * k, GraphicsUnit.Pixel);
    }
}







