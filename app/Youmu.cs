using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;

namespace YoumuCompactor;

/// Zugriff auf das Bild des Nutzers (assets/youmu.png bzw. %LOCALAPPDATA%\YoumuCompactor\mascot.png).
/// Die Figur wird nur skaliert, gespiegelt, beschnitten oder eingefärbt – nie nachgezeichnet.
/// Ohne Bild liefern alle Methoden nichts bzw. zeichnen nichts, die App funktioniert weiter.
static class YoumuArt
{
    public static readonly Image Img = Load();
    public static bool Has => Img != null;

    // Kopf-Ausschnitt (relativ zur Bildgröße) für Avatar und Programm-Icon; »Tight« = nur Gesicht für kleine Größen
    static readonly RectangleF HeadRel = new(0.055f, 0.065f, 0.735f, 0.61f);
    static readonly RectangleF FaceRel = new(0.19f, 0.2f, 0.49f, 0.407f);

    static Image Load()
    {
        try
        {
            var own = Path.Combine(AppPaths.WorkDir, "mascot.png");
            if (File.Exists(own)) return Image.FromStream(new MemoryStream(File.ReadAllBytes(own)));
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("assets\\youmu.png");
            if (s == null) return null;
            using var m = new MemoryStream(); s.CopyTo(m);
            return Image.FromStream(new MemoryStream(m.ToArray()));
        }
        catch { return null; }
    }

    static RectangleF Px(RectangleF rel) => Img == null ? RectangleF.Empty : new(rel.X * Img.Width, rel.Y * Img.Height, rel.Width * Img.Width, rel.Height * Img.Height);
    public static RectangleF HeadSrc => Px(HeadRel);
    public static RectangleF FaceSrc => Px(FaceRel);

    /// Bildausschnitt in ein Zielrechteck zeichnen (hohe Qualität).
    public static void DrawPart(Graphics g, RectangleF dst, RectangleF src, bool flip = false)
    {
        if (Img == null) return;
        var st = g.Save();
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        if (flip) { g.TranslateTransform(dst.X * 2 + dst.Width, 0); g.ScaleTransform(-1, 1); }
        g.DrawImage(Img, dst, src, GraphicsUnit.Pixel);
        g.Restore(st);
    }

    // ---------------------------------------------------------------- vorberechnete Figuren (mit Geister-Schimmer)
    static readonly Dictionary<(int H, bool Flip, int Glow, bool Ghost), Bitmap> cache = new();
    public const int Pad = 14;

    /// Figur in Höhe h als fertiges Bitmap (inkl. Pad Rand für den Schimmer). ghost = nur eingefärbte Silhouette.
    public static Bitmap Figure(int h, bool flip, Color glow, bool ghost = false)
    {
        if (Img == null || h < 8) return null;
        var key = (h, flip, glow.ToArgb(), ghost);
        if (cache.TryGetValue(key, out var bmp)) return bmp;
        if (cache.Count > 24) { foreach (var b in cache.Values) b.Dispose(); cache.Clear(); }
        int w = Math.Max(1, h * Img.Width / Img.Height);
        bmp = new Bitmap(w + Pad * 2, h + Pad * 2, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            if (flip) { g.TranslateTransform(bmp.Width, 0); g.ScaleTransform(-1, 1); }
            var dst = new Rectangle(Pad, Pad, w, h);
            // Schimmer: eingefärbte Silhouette, mehrfach leicht vergrößert und sehr transparent
            if (glow.A > 0)
                for (int i = 4; i >= 1; i--)
                {
                    using var ia = Tint(glow, glow.A / 255f * 0.16f);
                    var r = Rectangle.Inflate(dst, i * 3, i * 3);
                    g.DrawImage(Img, r, 0, 0, Img.Width, Img.Height, GraphicsUnit.Pixel, ia);
                }
            if (ghost) { using var ia = Tint(glow, glow.A / 255f); g.DrawImage(Img, dst, 0, 0, Img.Width, Img.Height, GraphicsUnit.Pixel, ia); }
            else g.DrawImage(Img, dst);
        }
        cache[key] = bmp;
        return bmp;
    }

    /// Farbmatrix: alle Pixel in Farbe c, Deckkraft = Bild-Alpha · alpha.
    static ImageAttributes Tint(Color c, float alpha)
    {
        var m = new ColorMatrix(new[]
        {
            new float[] { 0, 0, 0, 0, 0 }, new float[] { 0, 0, 0, 0, 0 }, new float[] { 0, 0, 0, 0, 0 },
            new float[] { 0, 0, 0, alpha, 0 }, new float[] { c.R / 255f, c.G / 255f, c.B / 255f, 0, 1 }
        });
        var ia = new ImageAttributes(); ia.SetColorMatrix(m); return ia;
    }

    /// Runder Avatar (Kopf-Ausschnitt) in einem Kristallring. Ohne Bild: Kristall-Emblem.
    public static void Avatar(Graphics g, RectangleF r, Color ring)
    {
        using (var gp = new GraphicsPath())
        {
            var halo = RectangleF.Inflate(r, r.Width * 0.18f, r.Height * 0.18f);
            gp.AddEllipse(halo);
            using var pb = new PathGradientBrush(gp) { CenterColor = Theme.A(ring, 60), SurroundColors = new[] { Color.Transparent } };
            g.FillPath(pb, gp);
        }
        using (var bg = new LinearGradientBrush(r, Theme.Surface2, Theme.Bg, 90f)) g.FillEllipse(bg, r);
        if (Img != null)
        {
            var st = g.Save();
            using var clip = new GraphicsPath(); clip.AddEllipse(RectangleF.Inflate(r, -1.5f, -1.5f));
            g.SetClip(clip, CombineMode.Intersect);
            var src = HeadSrc;
            DrawPart(g, new RectangleF(r.X - r.Width * 0.04f, r.Y + r.Height * 0.02f, r.Width * 1.08f, r.Height * 1.08f), src);
            g.Restore(st);
        }
        else Deco.Crystal(g, new PointF(r.X + r.Width / 2, r.Y + r.Height * 0.82f), r.Height * 0.62f, r.Width * 0.3f, 0, ring, 200);
        using var rp = new LinearGradientBrush(r, ring, Theme.Magenta, 45f);
        using var pen = new Pen(rp, 2f); g.DrawEllipse(pen, r);
    }

    /// Programm-Icon: Gesicht auf einer nachtblauen Kristallscheibe (nur mit Bild).
    public static Bitmap RenderIcon(int size)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent); Theme.Hq(g);
        bool small = size <= 24;
        float inset = size * 0.04f;
        var disc = new RectangleF(inset, inset + size * (small ? 0 : 0.08f), size - inset * 2, size - inset * 2 - size * (small ? 0 : 0.08f));
        using (var bg = new LinearGradientBrush(disc, Color.FromArgb(34, 44, 84), Theme.Bg, 90f)) g.FillEllipse(bg, disc);
        using (var pen = new Pen(Theme.Cyan, Math.Max(1f, size / 28f))) g.DrawEllipse(pen, RectangleF.Inflate(disc, -size / 56f, -size / 56f));
        // klein: nur Gesicht (lesbar bei 16 px), groß: ganzer Kopf mit Ohren über den Rand hinaus
        DrawPart(g, small ? new RectangleF(0, 0, size, size) : new RectangleF(size * 0.07f, size * 0.02f, size * 0.86f, size * 0.86f), small ? FaceSrc : HeadSrc);
        return bmp;
    }
}

/// Originale Deko-Formen im Kristall-/Geister-Stil (keine Figuren): Kristalle, Geister-Wisps, Funkeln, Trenner,
/// plus vorberechneter Seitenhintergrund (Nachtblau, Jade- und Kirschblüten-Schimmer).
static class Deco
{
    /// Markiert Steuerelemente, die den Kristall-Hintergrund zeichnen (Kinder malen ihn dann passend dahinter).
    public interface IBackdrop { }

    static readonly Dictionary<(int, int), Bitmap> bgCache = new();

    /// Äußerstes Hintergrund-Element (Seite) über c finden, samt Versatz von c darin.
    static Control Root(Control c, out Point off)
    {
        Control root = null; off = Point.Empty; var o = Point.Empty;
        for (var x = c; x != null; x = x.Parent)
        {
            if (x is IBackdrop) { root = x; off = o; }
            if (x is Form) break;
            o.Offset(x.Left, x.Top);
        }
        return root;
    }

    /// Kristall-Hintergrund zeichnen – durchgehend über die ganze Seite (Ausschnitt passend zur Position von c).
    public static void Backdrop(Graphics g, Control c)
    {
        var root = Root(c, out var off) ?? c;
        var b = Get(root.ClientSize);
        if (b == null) { g.Clear(Theme.Bg); return; }
        var cm = g.CompositingMode; g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawImage(b, new Rectangle(0, 0, c.Width, c.Height), new Rectangle(off.X, off.Y, c.Width, c.Height), GraphicsUnit.Pixel);
        g.CompositingMode = cm;
    }

    /// Für Kind-Steuerelemente (Buttons): Seitenhintergrund dahinter, sonst Farbe des Elternelements.
    public static void PaintBehind(Control c, Graphics g)
    {
        if (Root(c, out _) != null) Backdrop(g, c);
        else g.Clear(c.Parent?.BackColor ?? Theme.Bg);
    }

    static Bitmap Get(Size s)
    {
        if (s.Width < 2 || s.Height < 2) return null;
        var key = (s.Width, s.Height);
        if (bgCache.TryGetValue(key, out var b)) return b;
        if (bgCache.Count >= 8) { foreach (var x in bgCache.Values) x.Dispose(); bgCache.Clear(); }
        b = new Bitmap(s.Width, s.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(b)) Paint(g, s.Width, s.Height);
        bgCache[key] = b;
        return b;
    }

    static void Paint(Graphics g, int w, int h)
    {
        Theme.Hq(g);
        var full = new Rectangle(0, 0, w, h);
        using (var lg = new LinearGradientBrush(full, Theme.Bg, Theme.Mix(Theme.Bg, Theme.Surface, 0.55), 90f)) g.FillRectangle(lg, full);
        // weicher Schimmer: Jade oben rechts, Kirschblüte unten rechts, Silber links unten
        Glow(g, new PointF(w * 0.9f, -h * 0.08f), Math.Max(w, h) * 0.42f, Theme.Cyan, 22);
        Glow(g, new PointF(w * 1.02f, h * 1.05f), Math.Max(w, h) * 0.34f, Theme.Magenta, 20);
        Glow(g, new PointF(-w * 0.05f, h * 1.02f), Math.Max(w, h) * 0.25f, Theme.Silver, 10);
        // feine Lichtstrahlen
        using (var rp = new Pen(Theme.A(Theme.Silver, 7), 1f))
            for (int i = 0; i < 5; i++) g.DrawLine(rp, w * (0.62f + i * 0.08f), 0, w * (0.42f + i * 0.08f), h);
        // Kristallgruppe unten rechts
        if (w > 360 && h > 240)
        {
            float bx = w - 64, by = h + 6;
            Crystal(g, new PointF(bx, by), Math.Min(170, h * 0.3f), 34, -10, Theme.Cyan, 52);
            Crystal(g, new PointF(bx + 34, by + 4), Math.Min(118, h * 0.22f), 26, 14, Theme.Silver, 44);
            Crystal(g, new PointF(bx - 38, by + 8), Math.Min(96, h * 0.17f), 22, -32, Theme.Magenta, 40);
            Crystal(g, new PointF(bx - 6, by + 10), Math.Min(64, h * 0.12f), 18, 30, Theme.Cyan, 36);
        }
        // Geister-Wisps und Funkeln (feste Positionen, damit nichts springt)
        var rnd = new Random(7);
        for (int i = 0; i < 18; i++)
        {
            var p = new PointF((float)(0.35 + rnd.NextDouble() * 0.65) * w, (float)rnd.NextDouble() * h);
            Sparkle(g, p, 2.5f + (float)rnd.NextDouble() * 3.5f, i % 3 == 0 ? Theme.Magenta : i % 3 == 1 ? Theme.Cyan : Theme.Silver, 40 + rnd.Next(60));
        }
        if (w > 500) { Wisp(g, new PointF(w * 0.82f, h * 0.58f), 6, Theme.Cyan, 70, 0.4f); Wisp(g, new PointF(w * 0.6f, h * 0.9f), 4.5f, Theme.Silver, 55, 2.2f); }
        // ein paar ruhende Blütenblätter
        for (int i = 0; i < 6; i++) Petal(g, new PointF((float)(0.4 + rnd.NextDouble() * 0.6) * w, (float)(0.2 + rnd.NextDouble() * 0.8) * h), 5 + i % 3 * 2, rnd.Next(360), 22 + i % 3 * 8);
    }

    public static void Glow(Graphics g, PointF c, float r, Color col, int alpha)
    {
        using var gp = new GraphicsPath(); gp.AddEllipse(c.X - r, c.Y - r, r * 2, r * 2);
        using var pb = new PathGradientBrush(gp) { CenterPoint = c, CenterColor = Theme.A(col, alpha), SurroundColors = new[] { Theme.A(col, 0) } };
        g.FillPath(pb, gp);
    }

    /// Kristall-Splitter: sechseckiges Prisma mit Spitze, Facetten-Kanten und Lichtkante.
    public static void Crystal(Graphics g, PointF basePt, float h, float w, float angle, Color c, int alpha)
    {
        var st = g.Save();
        g.TranslateTransform(basePt.X, basePt.Y); g.RotateTransform(angle);
        var pts = new[] { new PointF(0, -h), new PointF(w / 2, -h * 0.74f), new PointF(w / 2, -h * 0.06f), new PointF(0, 0), new PointF(-w / 2, -h * 0.06f), new PointF(-w / 2, -h * 0.74f) };
        using (var lg = new LinearGradientBrush(new RectangleF(-w / 2, -h, w, h), Theme.A(c, alpha), Theme.A(c, alpha / 5), 90f)) g.FillPolygon(lg, pts);
        using (var hl = new SolidBrush(Theme.A(Color.White, alpha / 3))) g.FillPolygon(hl, new[] { pts[0], pts[1], new PointF(w * 0.08f, -h * 0.5f), new PointF(0, -h * 0.72f) });
        using (var pen = new Pen(Theme.A(Theme.Mix(c, Color.White, 0.4), Math.Min(255, alpha * 2)), 1f)) g.DrawPolygon(pen, pts);
        using (var fp = new Pen(Theme.A(Color.White, Math.Min(255, alpha + 10)), 0.8f)) { g.DrawLine(fp, 0, -h, 0, 0); g.DrawLine(fp, w / 2, -h * 0.74f, 0, -h * 0.6f); g.DrawLine(fp, -w / 2, -h * 0.74f, 0, -h * 0.6f); }
        g.Restore(st);
    }

    /// Geister-Wisp: leuchtende Kugel mit nach oben auslaufendem, geschwungenem Schweif (wie eine kleine Flamme).
    public static void Wisp(Graphics g, PointF c, float r, Color col, int alpha, float phase)
    {
        Glow(g, c, r * 3.2f, col, alpha / 3);
        using (var tail = new GraphicsPath())
        {
            float s = (float)Math.Sin(phase) * r;
            tail.AddBezier(c.X - r, c.Y, c.X - r * 1.5f, c.Y - r * 2.4f, c.X + s + r * 1.4f, c.Y - r * 3.0f, c.X + s + r * 0.4f, c.Y - r * 5.6f);
            tail.AddBezier(c.X + s + r * 0.4f, c.Y - r * 5.6f, c.X + s + r * 2.6f, c.Y - r * 3.2f, c.X + r * 1.4f, c.Y - r * 1.8f, c.X + r, c.Y);
            tail.CloseFigure();
            using var tb = new LinearGradientBrush(new RectangleF(c.X - r * 2, c.Y - r * 5.8f, r * 5, r * 5.8f), Theme.A(col, 0), Theme.A(col, alpha), 90f);
            g.FillPath(tb, tail);
        }
        using (var core = new SolidBrush(Theme.A(Theme.Mix(col, Color.White, 0.6), Math.Min(255, alpha + 60)))) g.FillEllipse(core, c.X - r, c.Y - r, r * 2, r * 2);
    }

    /// Vierzackiges Funkeln.
    public static void Sparkle(Graphics g, PointF c, float s, Color col, int alpha)
    {
        using var b = new SolidBrush(Theme.A(col, alpha));
        g.FillPolygon(b, new[] { new PointF(c.X, c.Y - s * 2), new PointF(c.X + s * 0.35f, c.Y - s * 0.35f), new PointF(c.X + s * 2, c.Y), new PointF(c.X + s * 0.35f, c.Y + s * 0.35f),
            new PointF(c.X, c.Y + s * 2), new PointF(c.X - s * 0.35f, c.Y + s * 0.35f), new PointF(c.X - s * 2, c.Y), new PointF(c.X - s * 0.35f, c.Y - s * 0.35f) });
    }

    public static void Petal(Graphics g, PointF c, float s, float rot, int alpha)
    {
        var st = g.Save();
        g.TranslateTransform(c.X, c.Y); g.RotateTransform(rot);
        using (var pb = new SolidBrush(Theme.A(Theme.Magenta, alpha)))
        using (var pp = new GraphicsPath())
        {
            pp.AddBezier(0, -s, s * 0.9f, -s * 0.5f, s * 0.6f, s * 0.7f, 0, s);
            pp.AddBezier(0, s, -s * 0.6f, s * 0.7f, -s * 0.9f, -s * 0.5f, 0, -s);
            g.FillPath(pb, pp);
        }
        g.Restore(st);
    }

    /// Ornament-Trenner: auslaufende Linie mit Kristall-Raute in der Mitte.
    public static void Divider(Graphics g, float x1, float x2, float y, Color c)
    {
        if (x2 - x1 < 20) return;
        float mid = (x1 + x2) / 2;
        using (var lb = new LinearGradientBrush(new RectangleF(x1, y - 1, mid - x1 + 1, 2), Theme.A(c, 0), Theme.A(c, 120), 0f)) using (var p = new Pen(lb, 1f)) g.DrawLine(p, x1, y, mid - 8, y);
        using (var rb = new LinearGradientBrush(new RectangleF(mid, y - 1, x2 - mid + 1, 2), Theme.A(c, 120), Theme.A(c, 0), 0f)) using (var p = new Pen(rb, 1f)) g.DrawLine(p, mid + 8, y, x2, y);
        using var db = new SolidBrush(Theme.A(c, 200));
        g.FillPolygon(db, new[] { new PointF(mid, y - 5), new PointF(mid + 5, y), new PointF(mid, y + 5), new PointF(mid - 5, y) });
    }

    /// Kristallglas-Sprechblase mit Spitze zur Figur (Seite: links/rechts/unten).
    public static void Bubble(Graphics g, RectangleF r, string text, Color accent, char tail = 'L', Font font = null, string name = "YOUMU")
    {
        Theme.Glass(g, r, 14, accent);
        PointF[] tp = tail == 'N' ? null : tail switch
        {
            'L' => new[] { new PointF(r.X + 1, r.Y + 22), new PointF(r.X + 1, r.Y + 38), new PointF(r.X - 11, r.Y + 26) },
            'R' => new[] { new PointF(r.Right - 1, r.Y + 22), new PointF(r.Right - 1, r.Y + 38), new PointF(r.Right + 11, r.Y + 26) },
            _ => new[] { new PointF(r.X + 56, r.Bottom - 1), new PointF(r.X + 76, r.Bottom - 1), new PointF(r.X + 62, r.Bottom + 12) },
        };
        if (tp != null)
        {
            using (var tb = new SolidBrush(tail == 'B' ? Theme.Surface : Theme.Mix(Theme.Surface2, Theme.Surface, 0.3))) g.FillPolygon(tb, tp);
            using var pen = new Pen(Theme.A(accent, 120), 1.2f); g.DrawLine(pen, tp[0], tp[2]); g.DrawLine(pen, tp[1], tp[2]);
        }
        using var nf = Theme.Ui(8f, FontStyle.Bold);
        Txt.Draw(g, name, nf, new Point((int)r.X + 14, (int)r.Y + 10), Theme.Magenta);
        var f = font ?? Theme.Ui(9.5f);
        Txt.Draw(g, text, f, new Rectangle((int)r.X + 14, (int)r.Y + 28, (int)r.Width - 26, (int)r.Height - 32), Theme.Text, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        if (font == null) f.Dispose();
    }

    public static int BubbleHeight(string text, int width, Font font = null)
    {
        var f = font ?? Theme.Ui(9.5f);
        int h = TextRenderer.MeasureText(text, f, new Size(width - 26, 2000), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 42;
        if (font == null) f.Dispose();
        return h;
    }
}

/// Panel mit Kristall-Hintergrund (Seiten und Kopfleisten); Kinder malen den passenden Ausschnitt dahinter.
class BackdropPanel : Panel, Deco.IBackdrop
{
    public BackdropPanel() { DoubleBuffered = true; BackColor = Theme.Bg; SetStyle(ControlStyles.ResizeRedraw, true); }
    protected override void OnPaintBackground(PaintEventArgs e) => Deco.Backdrop(e.Graphics, this);
}

/// Wie BackdropPanel, aber als FlowLayoutPanel (Button-Leisten).
class BackdropFlow : FlowLayoutPanel
{
    public BackdropFlow() { DoubleBuffered = true; BackColor = Theme.Bg; }
    protected override void OnPaintBackground(PaintEventArgs e) => Deco.Backdrop(e.Graphics, this);
}

/// Leerer Zustand einer Seite: Youmu groß mit Sprechblase (ohne Bild: Kristallgruppe).
class EmptyState : PaintedControl, Deco.IBackdrop
{
    public string Title = "", Body = "";
    public Mascot.Mood Mood = Mascot.Mood.Normal;
    public EmptyState() { Dock = DockStyle.Fill; }

    protected override void OnPaint(PaintEventArgs e) { Theme.Hq(e.Graphics); Deco.Backdrop(e.Graphics, this); Scene(e.Graphics, ClientRectangle, Title, Body, Mood); }

    /// Große Youmu-Szene mit Titel und Sprechblase, mittig in area.
    public static void Scene(Graphics g, Rectangle area, string title, string body, Mascot.Mood mood)
    {
        int Width = area.Width, Height = area.Height;
        var st = g.Save(); g.TranslateTransform(area.X, area.Y);
        int figH = Math.Min(300, (int)(Height * 0.55));
        int bubbleW = Math.Min(440, Width - 120);
        var fig = YoumuArt.Figure(figH, true, Theme.Cyan);
        int figW = fig != null ? fig.Width : 150;
        int total = figW + 30 + bubbleW;
        float x0 = Math.Max(10, (Width - total) / 2f), cy = Height / 2f;
        using var tf = Theme.Display(16f);
        using var bf = Theme.Ui(10f);
        int bh = Deco.BubbleHeight(body, bubbleW, bf) + 30;
        var br = new RectangleF(x0 + figW + 30, cy - bh / 2f - 30, bubbleW, bh);
        if (fig != null)
        {
            var fy = cy - fig.Height / 2f;
            using (var sb = new SolidBrush(Theme.A(Theme.Cyan, 22))) g.FillEllipse(sb, x0 + fig.Width * 0.2f, fy + fig.Height - YoumuArt.Pad - 4, fig.Width * 0.6f, 10);
            g.DrawImageUnscaled(fig, (int)x0, (int)fy);
        }
        else
        {
            Deco.Crystal(g, new PointF(x0 + 75, cy + 70), 150, 40, -8, Theme.Cyan, 90);
            Deco.Crystal(g, new PointF(x0 + 110, cy + 74), 100, 30, 16, Theme.Magenta, 70);
            Deco.Wisp(g, new PointF(x0 + 40, cy - 60), 7, Theme.Silver, 120, 1f);
        }
        Theme.GlowText(g, title, tf, mood == Mascot.Mood.Worried ? Theme.Amber : Theme.Cyan, new PointF(br.X + 2, br.Y - 40), 5);
        Deco.Bubble(g, new RectangleF(br.X, br.Y, br.Width, bh - 30), body, mood == Mascot.Mood.Worried ? Theme.Amber : Theme.Cyan, 'L', bf);
        if (mood == Mascot.Mood.Happy) { Deco.Sparkle(g, new PointF(x0 + figW - 10, cy - 110), 4.5f, Theme.Cyan, 230); Deco.Sparkle(g, new PointF(x0 + figW + 8, cy - 86), 3f, Theme.Magenta, 210); }
        g.Restore(st);
    }
}
