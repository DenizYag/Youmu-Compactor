using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace YoumuCompactor;

/// Logo: Kiri (Gartengeist) auf einer nächtlichen Kachel mit Kirschblüten-Rand.
static class IconArt
{
    public static void Draw(Graphics g, RectangleF r, bool background)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        float s = Math.Min(r.Width, r.Height), x0 = r.X, y0 = r.Y;
        if (background)
        {
            using var bg = Theme.Round(new RectangleF(x0, y0, s, s), s * 0.24f);
            using (var b = new LinearGradientBrush(new RectangleF(x0, y0, s, s), Color.FromArgb(28, 34, 72), Color.FromArgb(9, 11, 24), 90f)) g.FillPath(b, bg);
            if (s >= 32)
            {
                using var lg = new LinearGradientBrush(new RectangleF(x0, y0, s, s), Theme.A(Theme.Cyan, 170), Theme.A(Theme.Magenta, 170), 45f);
                using var bp = new Pen(lg, Math.Max(1f, s * 0.02f)); g.DrawPath(bp, bg);
            }
        }
        if (s < 24)
        {
            // Mini: nur Tropfen mit Augen
            float m = s * 0.16f;
            using var body = new SolidBrush(Color.FromArgb(226, 248, 240));
            g.FillEllipse(body, x0 + m, y0 + m * 0.8f, s - 2 * m, s - 1.8f * m);
            using var eye = new SolidBrush(Color.FromArgb(28, 34, 66));
            float ew = Math.Max(1.5f, s * 0.12f);
            g.FillEllipse(eye, x0 + s * 0.33f, y0 + s * 0.42f, ew, ew * 1.3f);
            g.FillEllipse(eye, x0 + s * 0.56f, y0 + s * 0.42f, ew, ew * 1.3f);
            return;
        }
        float pad = background ? s * 0.14f : 0;
        Mascot.DrawGhost(g, new RectangleF(x0 + pad, y0 + pad * 0.9f, s - 2 * pad, (s - 2 * pad) * 1.05f), Mascot.Mood.Normal, false);
    }
    public static Bitmap Render(int size, bool background = true)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        Draw(g, new RectangleF(0, 0, size, size), background);
        return bmp;
    }

    /// Schreibt eine .ico-Datei mit PNG-Bildern in allen üblichen Größen.
    public static void WriteIco(string path)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
        var pngs = sizes.Select(sz => { using var b = Render(sz); using var ms = new MemoryStream(); b.Save(ms, ImageFormat.Png); return ms.ToArray(); }).ToList();
        using var fs = File.Create(path);
        using var w = new BinaryWriter(fs);
        w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
        int offset = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
            w.Write(pngs[i].Length); w.Write(offset); offset += pngs[i].Length;
        }
        foreach (var p in pngs) w.Write(p);
    }
}
