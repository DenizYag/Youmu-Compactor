using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;

namespace YoumuCompactor;

/// Zugriff auf die Bilder des Nutzers: assets/youmu.png (bzw. %LOCALAPPDATA%\YoumuCompactor\mascot.png),
/// assets/youmu2.png (zweite Pose), assets/youmu-wow/-hehe/-yes.png (staunend, verschmitzt, fröhlich; Schrift
/// vorab entfernt) und optional eigene Figuren aus %LOCALAPPDATA%\YoumuCompactor\figuren\*.png.
/// Die Figuren werden nur skaliert, gespiegelt, beschnitten oder eingefärbt – nie nachgezeichnet.
/// Ohne Bilder liefern alle Methoden nichts bzw. zeichnen nichts, die App funktioniert weiter.
static class YoumuArt
{
    /// Eine Pose = ein Bild des Nutzers samt Ausschnitten (Körper ohne leeren Rand, Kopf, Gesicht) in Pixeln.
    public sealed class Pose { public Image Img; public Rectangle Body; public RectangleF Head, Face; public string Name; }

    public static readonly List<Pose> Poses = LoadPoses();
    public static readonly Image Img = Poses.Count > 0 ? Poses[0].Img : null;
    public static bool Has => Img != null;
    public static int Count => Poses.Count;
    /// Index der zweiten Pose (youmu2.png bzw. nächstes Bild), sonst 0.
    public static int Alt => Poses.Count > 1 ? 1 : 0;

    // Kopf-Ausschnitt (relativ zur Bildgröße) für Avatar und Programm-Icon; »Face« = nur Gesicht für kleine Größen
    // Eigenschaften statt Felder: Poses (oben) wird zuerst initialisiert, Felder darunter wären dann noch leer.
    static RectangleF HeadRel => new(0.055f, 0.065f, 0.735f, 0.61f);
    static RectangleF FaceRel => new(0.19f, 0.2f, 0.49f, 0.407f);
    // dieselben Ausschnitte für das zweite Chibi-Bild (youmu2.png, quadratisch)
    static RectangleF Head2Rel => new(0.2f, 0.0f, 0.6f, 0.6f);
    static RectangleF Face2Rel => new(0.27f, 0.17f, 0.46f, 0.46f);
    // weitere Posen (200×200, Schrift oben rechts bereits entfernt): Kopf- und Gesichts-Ausschnitt in Pixeln des Originals
    static (string Name, Rectangle Head, Rectangle Face)[] Extra => new[]
    {
        ("wow",  new Rectangle(38, 4, 120, 120), new Rectangle(67, 57, 62, 62)),
        ("hehe", new Rectangle(35, 5, 120, 120), new Rectangle(55, 52, 68, 68)),
        ("yes",  new Rectangle(35, 6, 120, 120), new Rectangle(63, 56, 64, 64)),
    };

    static List<Pose> LoadPoses()
    {
        var list = new List<Pose>();
        try
        {
            var own = Path.Combine(AppPaths.BilderDir, "mascot.png");
            var main = File.Exists(own) ? FromBytes(File.ReadAllBytes(own)) : Resource("assets\\youmu.png");
            if (main != null) list.Add(new Pose { Img = main, Name = "youmu", Body = new Rectangle(0, 0, main.Width, main.Height), Head = Rel(main, HeadRel), Face = Rel(main, FaceRel) });
        }
        catch { }
        try
        {
            var two = Resource("assets\\youmu2.png");
            if (two != null) { two = Clean(two); list.Add(new Pose { Img = two, Name = "youmu2", Body = Bounds(two), Head = Rel(two, Head2Rel), Face = Rel(two, Face2Rel) }); }
        }
        catch { }
        foreach (var (name, head, face) in Extra)
            try
            {
                var img = Resource($"assets\\youmu-{name}.png");
                if (img == null) continue;
                img = Clean(img);
                // Ausschnitte relativ zum 200-px-Original (falls das Bild anders groß ist)
                float kx = img.Width / 200f, ky = img.Height / 200f;
                RectangleF S(Rectangle r) => new(r.X * kx, r.Y * ky, r.Width * kx, r.Height * ky);
                list.Add(new Pose { Img = img, Name = name, Body = Bounds(img), Head = S(head), Face = S(face) });
            }
            catch { }
        try
        {
            var dir = Path.Combine(AppPaths.BilderDir, "figuren");
            if (Directory.Exists(dir))
                foreach (var f in Directory.GetFiles(dir, "*.png").OrderBy(f => f).Take(8))
                {
                    try
                    {
                        if (new FileInfo(f).Length > 12_000_000) continue;
                        var img = FromBytes(File.ReadAllBytes(f));
                        if (img == null || img.Width < 16 || img.Height < 16) continue;
                        img = Clean(img);
                        var b = Bounds(img);
                        // Kopf/Gesicht grob schätzen: oberer, mittiger Teil des sichtbaren Bereichs
                        float hs = b.Width * 0.62f, fs = b.Width * 0.42f;
                        list.Add(new Pose
                        {
                            Img = img, Name = Path.GetFileNameWithoutExtension(f), Body = b,
                            Head = new RectangleF(b.X + (b.Width - hs) / 2, b.Y, hs, Math.Min(hs, b.Height)),
                            Face = new RectangleF(b.X + (b.Width - fs) / 2, b.Y + b.Height * 0.12f, fs, Math.Min(fs, b.Height * 0.88f))
                        });
                    }
                    catch { }
                }
        }
        catch { }
        return list;
    }

    static Image Resource(string name)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (s == null) return null;
        using var m = new MemoryStream(); s.CopyTo(m);
        return FromBytes(m.ToArray());
    }

    static Image FromBytes(byte[] b)
    {
        using var src = Image.FromStream(new MemoryStream(b));
        // sehr große Bilder verkleinern (Speicher/Tempo), immer als 32-bit-Bitmap mit Alpha
        float k = Math.Min(1f, 700f / Math.Max(src.Width, src.Height));
        int w = Math.Max(1, (int)(src.Width * k)), h = Math.Max(1, (int)(src.Height * k));
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(src, new Rectangle(0, 0, w, h));
        return bmp;
    }

    static RectangleF Rel(Image i, RectangleF r) => new(r.X * i.Width, r.Y * i.Height, r.Width * i.Width, r.Height * i.Height);

    /// Weißen (nicht transparenten) Hintergrund von den Ecken aus per Flood-Fill durchsichtig machen –
    /// nur wenn die Ecken deckend und fast weiß sind. Kanten werden weich ausgeblendet.
    static Image Clean(Image img)
    {
        if (img is not Bitmap b) return img;
        var r = new Rectangle(0, 0, b.Width, b.Height);
        var d = b.LockBits(r, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            int w = b.Width, h = b.Height, stride = d.Stride;
            var px = new byte[stride * h];
            System.Runtime.InteropServices.Marshal.Copy(d.Scan0, px, 0, px.Length);
            bool White(int x, int y, int lim) { int o = y * stride + x * 4; return px[o + 3] > 200 && px[o] >= lim && px[o + 1] >= lim && px[o + 2] >= lim; }
            var corners = new[] { (0, 0), (w - 1, 0), (0, h - 1), (w - 1, h - 1) };
            if (corners.Count(c => White(c.Item1, c.Item2, 236)) < 2) return img;
            var seen = new bool[w * h];
            var q = new Queue<(int, int)>();
            foreach (var (cx, cy) in corners) if (White(cx, cy, 236)) { q.Enqueue((cx, cy)); seen[cy * w + cx] = true; }
            while (q.Count > 0)
            {
                var (x, y) = q.Dequeue();
                int o = y * stride + x * 4;
                // fast weiß: ganz weg, hellgrau am Rand: teilweise (weiche Kante)
                int min = Math.Min(px[o], Math.Min(px[o + 1], px[o + 2]));
                px[o + 3] = (byte)(min >= 246 ? 0 : px[o + 3] * Math.Clamp(246 - min, 0, 20) / 20);
                foreach (var (nx, ny) in new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) })
                {
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h || seen[ny * w + nx]) continue;
                    seen[ny * w + nx] = true;
                    if (White(nx, ny, 226)) q.Enqueue((nx, ny));
                }
            }
            System.Runtime.InteropServices.Marshal.Copy(px, 0, d.Scan0, px.Length);
        }
        finally { b.UnlockBits(d); }
        return b;
    }

    /// Sichtbarer Bereich (Alpha > 16) – leere Ränder werden weggeschnitten.
    static Rectangle Bounds(Image img)
    {
        if (img is not Bitmap b) return new Rectangle(0, 0, img.Width, img.Height);
        var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var px = new byte[d.Stride * b.Height];
            System.Runtime.InteropServices.Marshal.Copy(d.Scan0, px, 0, px.Length);
            int x0 = b.Width, y0 = b.Height, x1 = -1, y1 = -1;
            for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                    if (px[y * d.Stride + x * 4 + 3] > 16) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
            return x1 < 0 ? new Rectangle(0, 0, b.Width, b.Height) : Rectangle.FromLTRB(x0, y0, x1 + 1, y1 + 1);
        }
        finally { b.UnlockBits(d); }
    }

    static Pose P(int i) => Poses.Count == 0 ? null : Poses[Math.Clamp(i, 0, Poses.Count - 1)];
    public static RectangleF HeadSrc => P(0)?.Head ?? RectangleF.Empty;
    public static RectangleF FaceSrc => P(0)?.Face ?? RectangleF.Empty;

    /// Index der Pose mit diesem Namen (youmu, youmu2, wow, hehe, yes, eigene Figuren), sonst -1.
    public static int Find(string name) => Poses.FindIndex(p => p.Name == name);

    /// Pose passend zu Stimmung und Text: staunen (wow) bei großen Funden und Warnungen, verschmitzt (hehe) bei
    /// Tipps, fröhlich (yes) bei Erfolg. Fehlt ein Bild: fröhlich/verschmitzt = zweites Bild, sonst das erste.
    public static int PoseFor(Mascot.Mood m, string text = null)
    {
        if (Poses.Count == 0) return 0;
        int Or(string name, int fallback) { int i = Find(name); return i >= 0 ? i : fallback; }
        return Mascot.Infer(text, m) switch
        {
            Mascot.Mood.Happy => Or("yes", Alt),
            Mascot.Mood.Sly => Or("hehe", Alt),
            Mascot.Mood.Surprised or Mascot.Mood.Worried => Or("wow", 0),
            _ => 0,
        };
    }

    /// Runder Avatar passend zu Stimmung/Text (Chibi-Posen mit engem Gesichts-Ausschnitt).
    public static void AvatarFor(Graphics g, RectangleF r, Color ring, Mascot.Mood m, string text = null, Color tint = default)
    {
        int p = PoseFor(m, text);
        Avatar(g, r, ring, p, p > 0, tint);
    }

    /// Bildausschnitt in ein Zielrechteck zeichnen (hohe Qualität).
    public static void DrawPart(Graphics g, RectangleF dst, RectangleF src, bool flip = false, int pose = 0, Color tint = default)
    {
        var p = P(pose); if (p == null) return;
        var st = g.Save();
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        if (flip) { g.TranslateTransform(dst.X * 2 + dst.Width, 0); g.ScaleTransform(-1, 1); }
        if (tint.A > 0) { using var ia = Blend(tint, tint.A / 255f, 1f); g.DrawImage(p.Img, Rectangle.Round(dst), src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, ia); }
        else g.DrawImage(p.Img, dst, src, GraphicsUnit.Pixel);
        g.Restore(st);
    }

    // ---------------------------------------------------------------- vorberechnete Figuren (mit Geister-Schimmer)
    static readonly Dictionary<(int H, bool Flip, int Glow, bool Ghost, int Pose, int Tint), Bitmap> cache = new();
    static List<Bitmap> retiredFig = new();
    public const int Pad = 14;

    /// Figur in Höhe h als fertiges Bitmap (inkl. Pad Rand für den Schimmer). ghost = nur eingefärbte Silhouette,
    /// pose = welches Bild, tint = leichte Tönung (Alpha = Stärke).
    public static Bitmap Figure(int h, bool flip, Color glow, bool ghost = false, int pose = 0, Color tint = default)
    {
        var p = P(pose);
        if (p == null || h < 8) return null;
        var key = (h, flip, glow.ToArgb(), ghost, Poses.IndexOf(p), tint.ToArgb());
        if (cache.TryGetValue(key, out var bmp)) return bmp;
        if (cache.Count > 80) Deco.Retire(cache.Values, ref retiredFig, cache.Clear);
        var src = p.Body;
        int w = Math.Max(1, h * src.Width / src.Height);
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
                    g.DrawImage(p.Img, r, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, ia);
                }
            if (ghost) { using var ia = Tint(glow, glow.A / 255f); g.DrawImage(p.Img, dst, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, ia); }
            else if (tint.A > 0) { using var ia = Blend(tint, tint.A / 255f, 1f); g.DrawImage(p.Img, dst, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, ia); }
            else g.DrawImage(p.Img, dst, src, GraphicsUnit.Pixel);
        }
        cache[key] = bmp;
        return bmp;
    }

    /// Schatten im Hintergrund: eingefärbte Silhouette aus dem Bild (mit weichem Schimmer und leichtem
    /// Kirschblüten-Versatz wie Lichtbrechung). cx = Mitte, bottom = Unterkante; darf über den Rand ragen.
    public static void Shadow(Graphics g, float cx, float bottom, float h, bool flip, Color c, int alpha, int pose = 0)
    {
        var p = P(pose);
        if (p == null || h < 8 || alpha <= 0) return;
        var src = p.Body; var img = p.Img;
        float w = h * src.Width / src.Height;
        var dst = new RectangleF(cx - w / 2, bottom - h, w, h);
        var st = g.Save();
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        if (flip) { g.TranslateTransform(dst.X * 2 + dst.Width, 0); g.ScaleTransform(-1, 1); }
        void Draw(RectangleF r, Color col, float a) { using var ia = Tint(col, a); g.DrawImage(img, Rectangle.Round(r), src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, ia); }
        float k = alpha / 255f, grow = h / 110f;
        for (int i = 3; i >= 1; i--) Draw(RectangleF.Inflate(dst, i * grow, i * grow), c, k * 0.22f);
        Draw(new RectangleF(dst.X + h / 160f + 1, dst.Y, dst.Width, dst.Height), Theme.Magenta, k * 0.35f);
        Draw(dst, c, k);
        g.Restore(st);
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

    /// Farbmatrix: Bild bleibt erkennbar, wird um k in Richtung c getönt; Deckkraft · alpha.
    static ImageAttributes Blend(Color c, float k, float alpha)
    {
        k = Math.Clamp(k, 0, 1) * 0.6f; // nie ganz einfärben
        var m = new ColorMatrix(new[]
        {
            new float[] { 1 - k, 0, 0, 0, 0 }, new float[] { 0, 1 - k, 0, 0, 0 }, new float[] { 0, 0, 1 - k, 0, 0 },
            new float[] { 0, 0, 0, alpha, 0 }, new float[] { c.R / 255f * k, c.G / 255f * k, c.B / 255f * k, 0, 1 }
        });
        var ia = new ImageAttributes(); ia.SetColorMatrix(m); return ia;
    }

    /// Runder Avatar (Kopf-Ausschnitt) in einem Kristallring. Ohne Bild: Kristall-Emblem.
    /// pose = welches Bild, face = enger Gesichts-Ausschnitt statt ganzem Kopf, tint = leichte Tönung.
    public static void Avatar(Graphics g, RectangleF r, Color ring, int pose = 0, bool face = false, Color tint = default)
    {
        using (var gp = new GraphicsPath())
        {
            var halo = RectangleF.Inflate(r, r.Width * 0.18f, r.Height * 0.18f);
            gp.AddEllipse(halo);
            using var pb = new PathGradientBrush(gp) { CenterColor = Theme.A(ring, 60), SurroundColors = new[] { Color.Transparent } };
            g.FillPath(pb, gp);
        }
        using (var bg = new LinearGradientBrush(r, Theme.Surface2, Theme.Bg, 90f)) g.FillEllipse(bg, r);
        var p = P(pose);
        if (p != null)
        {
            var st = g.Save();
            using var clip = new GraphicsPath(); clip.AddEllipse(RectangleF.Inflate(r, -1.5f, -1.5f));
            g.SetClip(clip, CombineMode.Intersect);
            var src = face ? p.Face : p.Head;
            var dst = face ? RectangleF.Inflate(r, r.Width * 0.04f, r.Height * 0.04f)
                           : new RectangleF(r.X - r.Width * 0.04f, r.Y + r.Height * 0.02f, r.Width * 1.08f, r.Height * 1.08f);
            DrawPart(g, dst, src, false, Poses.IndexOf(p), tint);
            g.Restore(st);
        }
        else Deco.Crystal(g, new PointF(r.X + r.Width / 2, r.Y + r.Height * 0.82f), r.Height * 0.62f, r.Width * 0.3f, 0, ring, 200);
        using var rp = new LinearGradientBrush(r, ring, Theme.Magenta, 45f);
        using var pen = new Pen(rp, 2f); g.DrawEllipse(pen, r);
    }

    /// Programm-Icon (nur mit Bild): Youmus Gesicht groß und kontrastreich in einer runden Scheibe mit klarem
    /// Neon-Rahmen (Jade → Kirschblüte). Nur Ausschnitt + Tönung des Nutzerbilds, nichts nachgezeichnet.
    public static Bitmap RenderIcon(int size)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent); Theme.Hq(g);
        bool small = size <= 24;
        float ring = small ? Math.Max(1.5f, size / 10f) : Math.Max(2f, size / 14f);
        var disc = new RectangleF(ring / 2 + 0.5f, ring / 2 + 0.5f, size - ring - 1, size - ring - 1);
        using (var bg = new LinearGradientBrush(disc, Color.FromArgb(40, 52, 96), Color.FromArgb(8, 10, 24), 90f)) g.FillEllipse(bg, disc);
        var p = P(0);
        if (p != null)
        {
            var st = g.Save();
            using var clip = new GraphicsPath(); clip.AddEllipse(disc);
            g.SetClip(clip, CombineMode.Intersect);
            // klein: enger Gesichts-Ausschnitt (Augen füllen das Icon), groß: Gesicht mit etwas Haar
            var src = p.Face;
            float z = small ? 0.78f : size <= 48 ? 1.0f : 1.3f; // < 1 = näher heran, groß mit Haar
            var c = new PointF(src.X + src.Width / 2, src.Y + src.Height * (small ? 0.56f : 0.52f));
            float side = Math.Max(src.Width, src.Height) * z;
            src = new RectangleF(c.X - side / 2, c.Y - side / 2, side, side);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            // mehr Kontrast und Sättigung (Tönung), damit es in der Taskleiste nicht verwäscht
            float k = small ? 1.25f : 1.15f, o = -(k - 1) * 0.55f;
            using var ia = new ImageAttributes();
            ia.SetColorMatrix(new ColorMatrix(new[]
            {
                new float[] { k, 0, 0, 0, 0 }, new float[] { 0, k, 0, 0, 0 }, new float[] { 0, 0, k, 0, 0 },
                new float[] { 0, 0, 0, 1, 0 }, new float[] { o, o, o, 0, 1 }
            }));
            g.DrawImage(p.Img, Rectangle.Round(disc), src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            g.Restore(st);
        }
        // Neon-Rahmen, groß mit weichem Schein
        if (!small)
            using (var gl = new Pen(Theme.A(Theme.Cyan, 60), ring * 2.2f)) g.DrawEllipse(gl, disc);
        using var rb = new LinearGradientBrush(new RectangleF(0, 0, size, size), Color.FromArgb(70, 245, 205), Color.FromArgb(255, 95, 175), 45f);
        using var pen = new Pen(rb, ring);
        g.DrawEllipse(pen, disc);
        return bmp;
    }
}

/// Originale Deko-Formen im Kristall-/Geister-Stil (keine Figuren): Kristalle, Geister-Wisps, Funkeln, Trenner,
/// plus vorberechneter Seitenhintergrund (Nachtblau, Jade- und Kirschblüten-Schimmer).
static class Deco
{
    /// Markiert Steuerelemente, die den Kristall-Hintergrund zeichnen (Kinder malen ihn dann passend dahinter).
    /// Style wählt die Variante (Anordnung gespiegelt/verschoben bzw. Seitenleiste), damit nicht jede Seite gleich aussieht.
    public interface IBackdrop { int Style => 0; }
    public const int SideStyle = 10;

    static readonly Dictionary<(int, int, int), Bitmap> bgCache = new();
    static List<Bitmap> retiredBg = new();

    /// Cache leeren, ohne Bilder sofort freizugeben: Ein Aufrufer im selben Zeichenvorgang kann das Bitmap noch
    /// in der Hand haben (z. B. Maskottchen mit zwei Posen beim Überblenden). Freigegeben wird erst beim nächsten
    /// Leeren – sonst wirft DrawImage »Ungültiger Parameter« und WinForms malt rote X.
    public static void Retire(IEnumerable<Bitmap> current, ref List<Bitmap> retired, Action clear)
    {
        foreach (var b in retired) { try { b.Dispose(); } catch { } }
        retired = current.ToList();
        clear();
    }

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
        var b = Get(root.ClientSize, (root as IBackdrop)?.Style ?? 0);
        if (b == null) { g.Clear(Theme.Bg); return; }
        var cm = g.CompositingMode; g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawImage(b, new Rectangle(0, 0, c.Width, c.Height), new Rectangle(off.X, off.Y, c.Width, c.Height), GraphicsUnit.Pixel);
        g.CompositingMode = cm;
    }

    /// Fertiger Hintergrund einer Seite (für den Vergleich in LeafStorm: wo ist nur Hintergrund, wo Inhalt?).
    public static Bitmap BackdropImage(Control root) => root is IBackdrop b ? Get(root.ClientSize, b.Style) : null;

    /// Für Kind-Steuerelemente (Buttons): Seitenhintergrund dahinter, sonst Farbe des Elternelements.
    public static void PaintBehind(Control c, Graphics g)
    {
        if (Root(c, out _) != null) Backdrop(g, c);
        else g.Clear(c.Parent?.BackColor ?? Theme.Bg);
    }

    /// Hintergrund wird je Größe und Variante genau einmal gerendert und dann nur noch kopiert.
    static Bitmap Get(Size s, int style)
    {
        if (s.Width < 2 || s.Height < 2) return null;
        var key = (s.Width, s.Height, style);
        if (bgCache.TryGetValue(key, out var b)) return b;
        if (bgCache.Count >= 10) Retire(bgCache.Values, ref retiredBg, bgCache.Clear);
        b = new Bitmap(s.Width, s.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(b)) { if (style == SideStyle) PaintSide(g, s.Width, s.Height); else Paint(g, s.Width, s.Height, style); }
        bgCache[key] = b;
        return b;
    }

    static float R(Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);
    static readonly Color[] Ice = { Theme.Cyan, Theme.Silver, Theme.Magenta, Theme.Violet };

    /// Seitenhintergrund: Nachtblau mit Schimmer, Tiefen-Kristalle (unscharf), Youmu-Schatten, Kristall-Cluster
    /// an den Rändern, schwebende Splitter, Herbstblätter, Kirschblüten, Funkeln. Alles originale Formen außer den
    /// Schatten (eingefärbte Silhouette aus dem Bild des Nutzers).
    static void Paint(Graphics g, int w, int h, int style)
    {
        Theme.Hq(g);
        var rnd = new Random(7 + style * 131);
        bool mir = style % 2 == 1;
        float X(float x) => mir ? w - x : x;
        float Ang(float a) => mir ? -a : a;
        float m = Math.Max(w, h), area = w * h / 1_000_000f;
        var full = new Rectangle(0, 0, w, h);
        using (var lg = new LinearGradientBrush(full, Theme.Bg, Theme.Mix(Theme.Bg, Theme.Surface, 0.6), 90f)) g.FillRectangle(lg, full);
        // weicher Schimmer: Jade, Kirschblüte, Silber und ein warmer Herbstton
        Glow(g, new PointF(X(w * 0.9f), -h * 0.08f), m * 0.45f, Theme.Cyan, 24);
        Glow(g, new PointF(X(w * 1.02f), h * 1.05f), m * 0.36f, Theme.Magenta, 22);
        Glow(g, new PointF(X(-w * 0.05f), h * 1.02f), m * 0.28f, Theme.Silver, 12);
        Glow(g, new PointF(X(w * 0.18f), h * 0.12f), m * 0.3f, Theme.LeafOrange, 16);
        Glow(g, new PointF(X(w * 0.5f), h * 1.08f), m * 0.34f, Theme.LeafRed, 14);
        Glow(g, new PointF(X(w * 0.98f), h * 0.3f), m * 0.22f, Theme.LeafGold, 9);
        Glow(g, new PointF(X(w * 0.55f), h * 0.55f), m * 0.3f, Theme.Violet, 7);

        // 1) Tiefe: große, unscharfe Kristalle weit hinten
        for (int i = 0; i < 9; i++)
        {
            float x = R(rnd, 0.05f, 1f) * w, y = R(rnd, 0.35f, 1.15f) * h, hh = R(rnd, 0.22f, 0.5f) * h;
            SoftCrystal(g, new PointF(X(x), y), hh, hh * R(rnd, 0.2f, 0.28f), Ang(R(rnd, -35, 35)), Ice[i % Ice.Length], 12);
        }
        // feine Lichtstrahlen
        using (var rp = new Pen(Theme.A(Theme.Silver, 8), 1f))
            for (int i = 0; i < 7; i++) g.DrawLine(rp, X(w * (0.5f + i * 0.07f)), 0, X(w * (0.3f + i * 0.07f)), h);
        Prism(g, new PointF(X(w * 0.7f), 0), new PointF(X(w * 0.46f), h), m * 0.05f, 10);

        // 2) Youmu-Schatten (nur mit Bild): groß und angeschnitten, mittel in Kirschblüte, klein und silbern
        if (YoumuArt.Has && w > 300 && h > 200)
        {
            float big = Math.Min(h * 0.95f, w * 0.9f);
            YoumuArt.Shadow(g, X(w * (0.82f - (style / 2 % 2) * 0.08f)), h + big * 0.1f, big, !mir, Theme.Cyan, 17);
            YoumuArt.Shadow(g, X(w * 0.3f), h + h * 0.04f, h * 0.44f, mir, Theme.Magenta, 12);
            YoumuArt.Shadow(g, X(w * 0.58f), h * 0.4f, h * 0.24f, !mir, Theme.Silver, 10);
            if (w > 1000) YoumuArt.Shadow(g, X(w * 0.06f), h * 0.36f, h * 0.3f, !mir, Theme.Violet, 8);
        }

        // 3) Kristall-Cluster an den Rändern (unten, oben hängend, seitlich)
        if (w > 300 && h > 200)
        {
            float s = Math.Min(1.4f, h / 700f + 0.25f);
            Cluster(g, new PointF(X(w - 70), h + 8), 190 * s, Ang(-8), 9, rnd, 60);
            Cluster(g, new PointF(X(w * 0.38f), h + 10), 90 * s, Ang(6), 6, rnd, 40);
            Cluster(g, new PointF(X(30), h + 10), 120 * s, Ang(22), 7, rnd, 44);
            Cluster(g, new PointF(X(w + 6), h * 0.52f), 110 * s, Ang(-82), 7, rnd, 40);
            // oben hängend nur rechts (links stehen Überschriften)
            Cluster(g, new PointF(w * (0.86f - (style % 3) * 0.05f), -8), 85 * s, 190, 7, rnd, 42);
            Cluster(g, new PointF(w * 0.64f, -8), 60 * s, 172, 5, rnd, 32);
            Cluster(g, new PointF(X(-6), h * 0.78f), 80 * s, Ang(80), 5, rnd, 34);
        }
        // Kristall-Saum oben (kleine hängende Spitzen, links flacher wegen Überschriften) und unten
        for (float x = 8; x < w; x += R(rnd, 18, 40))
        {
            float left = mir ? w - x : x;
            float hh = left < w * 0.42f ? R(rnd, 5, 12) : R(rnd, 8, 26);
            Crystal(g, new PointF(x, -2), hh, hh * R(rnd, 0.3f, 0.42f), 180 + R(rnd, -14, 14), Ice[rnd.Next(Ice.Length)], rnd.Next(24, 46));
        }
        for (float x = 4; x < w; x += R(rnd, 14, 34))
        {
            float hh = R(rnd, 6, 30);
            Crystal(g, new PointF(x, h + 2), hh, hh * R(rnd, 0.3f, 0.42f), R(rnd, -18, 18), Ice[rnd.Next(Ice.Length)], rnd.Next(22, 44));
        }

        // 4) schwebende Splitter in mehreren Ebenen
        int shards = (int)(26 + 34 * area);
        for (int i = 0; i < shards; i++)
        {
            bool near = i % 4 == 0;
            float hh = near ? R(rnd, 14, 30) : R(rnd, 6, 16);
            var p = new PointF(R(rnd, 0, w), R(rnd, 0, h));
            Crystal(g, p, hh, hh * R(rnd, 0.36f, 0.5f), R(rnd, 0, 360), Ice[rnd.Next(Ice.Length)], near ? rnd.Next(26, 48) : rnd.Next(14, 30));
        }

        // 5) Herbst: Ahornzweige aus den oberen Ecken, Laubteppich am unteren Rand, verstreute Blätter
        if (w > 400 && h > 260)
        {
            float bs = Math.Min(1.3f, h / 800f + 0.3f);
            Branch(g, new PointF(w + 4, h * 0.06f), new PointF(w * 0.74f, h * 0.2f), 150 * bs, rnd, 1);
            if (w > 900) Branch(g, new PointF(w * 0.58f, -4), new PointF(w * 0.5f, h * 0.12f), 90 * bs, rnd, 0.7f);
            Branch(g, new PointF(-4, h * 0.62f), new PointF(w * 0.07f, h * 0.7f), 70 * bs, rnd, 0.6f);
        }
        for (int i = 0; i < (int)(w / 9f); i++)
        {
            float y = h - (float)Math.Pow(rnd.NextDouble(), 2.2) * 46;
            Leaf(g, new PointF(R(rnd, -10, w + 10), y), R(rnd, 6, 12), R(rnd, 0, 360), Theme.Autumn[rnd.Next(Theme.Autumn.Length)], rnd.Next(40, 96));
        }
        int leaves = (int)(30 + 40 * area);
        for (int i = 0; i < leaves; i++)
            Leaf(g, new PointF(R(rnd, 0, w), R(rnd, 0, h)), R(rnd, 6, 13), R(rnd, 0, 360), Theme.Autumn[rnd.Next(Theme.Autumn.Length)], rnd.Next(38, 84));
        for (int i = 0; i < 6 + (int)(8 * area); i++) Petal(g, new PointF(R(rnd, 0, w), R(rnd, 0, h)), 5 + i % 3 * 2, rnd.Next(360), 22 + i % 3 * 10);

        // 6) Funkeln und Geister-Wisps
        for (int i = 0; i < 18 + (int)(16 * area); i++)
            Sparkle(g, new PointF(R(rnd, 0, w), R(rnd, 0, h)), R(rnd, 1.8f, 5.5f), i % 3 == 0 ? Theme.Magenta : i % 3 == 1 ? Theme.Cyan : Theme.Silver, rnd.Next(40, 110));
        if (w > 500)
        {
            Wisp(g, new PointF(X(w * 0.82f), h * 0.58f), 6, Theme.Cyan, 70, 0.4f);
            Wisp(g, new PointF(X(w * 0.6f), h * 0.9f), 4.5f, Theme.Silver, 55, 2.2f);
            Wisp(g, new PointF(X(w * 0.94f), h * 0.22f), 4f, Theme.Magenta, 50, 1.3f);
        }
    }

    /// Ahornzweig (eigene Form): sich verjüngender Ast mit Seitentrieben und Blattbüscheln.
    public static void Branch(Graphics g, PointF from, PointF to, float leafSpread, Random rnd, float scale)
    {
        using var bark = new SolidBrush(Theme.A(Theme.Mix(Theme.Bg, Theme.LeafWine, 0.75), 200));
        void Twig(PointF a, PointF b, float w0, int depth)
        {
            var mid = new PointF((a.X + b.X) / 2 + (b.Y - a.Y) * 0.15f, (a.Y + b.Y) / 2 - (b.X - a.X) * 0.15f);
            const int n = 14;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n, u = 1 - t;
                var p = new PointF(u * u * a.X + 2 * u * t * mid.X + t * t * b.X, u * u * a.Y + 2 * u * t * mid.Y + t * t * b.Y);
                float wd = Math.Max(0.8f, w0 * (1 - t * 0.75f));
                g.FillEllipse(bark, p.X - wd / 2, p.Y - wd / 2, wd, wd);
                if (depth == 0 && i % 4 == 3)
                {
                    float ang = (float)Math.Atan2(b.Y - a.Y, b.X - a.X) + (i % 8 == 3 ? 1f : -1f) * 0.9f;
                    float len = leafSpread * 0.45f * (1 - t * 0.5f);
                    Twig(p, new PointF(p.X + (float)Math.Cos(ang) * len, p.Y + (float)Math.Sin(ang) * len), wd * 0.55f, 1);
                }
            }
            // Blattbüschel am Ende
            for (int k = 0; k < (depth == 0 ? 5 : 3); k++)
                Leaf(g, new PointF(b.X + R(rnd, -14, 14) * scale, b.Y + R(rnd, -10, 16) * scale), R(rnd, 9, 15) * scale, R(rnd, 0, 360), Theme.Autumn[rnd.Next(Theme.Autumn.Length)], rnd.Next(120, 190));
        }
        Twig(from, to, 9 * scale, 0);
    }

    /// Seitenleiste: hängende Kristalle oben, Kristallnaht am rechten Rand, Cluster unten, Schatten hinter dem Menü.
    static void PaintSide(Graphics g, int w, int h)
    {
        Theme.Hq(g);
        var rnd = new Random(99);
        var full = new Rectangle(0, 0, w, h);
        using (var lg = new LinearGradientBrush(full, Theme.Mix(Theme.Bg, Theme.Surface, 0.35), Theme.Bg, 90f)) g.FillRectangle(lg, full);
        Glow(g, new PointF(w, 0), 180, Theme.Cyan, 22);
        Glow(g, new PointF(0, h * 0.55f), 160, Theme.Magenta, 10);
        Glow(g, new PointF(w * 0.6f, h), 200, Theme.LeafOrange, 8);
        for (int i = 0; i < 4; i++) SoftCrystal(g, new PointF(R(rnd, 0, w), R(rnd, h * 0.2f, h)), R(rnd, 90, 200), R(rnd, 26, 46), R(rnd, -30, 30), Ice[i % 4], 10);
        if (YoumuArt.Has) YoumuArt.Shadow(g, w * 0.62f, h * 0.6f, Math.Min(h * 0.5f, 420), true, Theme.Cyan, 11);
        for (float x = 10; x < w; x += R(rnd, 14, 30))
        {
            float hh = x > w * 0.55f ? R(rnd, 10, 30) : R(rnd, 4, 10);
            Crystal(g, new PointF(x, -2), hh, hh * 0.38f, 180 + R(rnd, -12, 12), Ice[rnd.Next(Ice.Length)], rnd.Next(30, 56));
        }
        for (float y = 30; y < h; y += R(rnd, 26, 60))
        {
            float hh = R(rnd, 6, 18);
            Crystal(g, new PointF(w + 1, y), hh, hh * 0.4f, -90 + R(rnd, -20, 20), Ice[rnd.Next(Ice.Length)], rnd.Next(26, 50));
        }
        Cluster(g, new PointF(w - 14, h + 6), 110, -14, 7, rnd, 54);
        for (int i = 0; i < 26; i++) Crystal(g, new PointF(R(rnd, 0, w), R(rnd, 0, h)), R(rnd, 5, 14), R(rnd, 2.5f, 5), R(rnd, 0, 360), Ice[rnd.Next(Ice.Length)], rnd.Next(18, 40));
        Glow(g, new PointF(w * 0.3f, h), 220, Theme.LeafRed, 14);
        for (int i = 0; i < 22; i++) Leaf(g, new PointF(R(rnd, 0, w), R(rnd, 0, h)), R(rnd, 5, 10), R(rnd, 0, 360), Theme.Autumn[rnd.Next(Theme.Autumn.Length)], rnd.Next(34, 80));
        for (int i = 0; i < 26; i++) Leaf(g, new PointF(R(rnd, -6, w + 6), h - (float)Math.Pow(rnd.NextDouble(), 2) * 34), R(rnd, 6, 11), R(rnd, 0, 360), Theme.Autumn[rnd.Next(Theme.Autumn.Length)], rnd.Next(50, 110));
        for (int i = 0; i < 14; i++) Sparkle(g, new PointF(R(rnd, 0, w), R(rnd, 0, h)), R(rnd, 1.5f, 4), i % 2 == 0 ? Theme.Cyan : Theme.Magenta, rnd.Next(40, 110));
    }

    /// Kristall-Gruppe: mehrere Prismen fächern aus einem Punkt (dir = Richtung der Spitzen, 0 = oben).
    public static void Cluster(Graphics g, PointF b, float size, float dir, int n, Random rnd, int alpha)
    {
        Glow(g, b, size * 0.7f, Theme.Cyan, alpha / 4);
        var list = new List<(float H, float A, float Dx, Color C)>();
        for (int i = 0; i < n; i++)
        {
            float k = n == 1 ? 0 : i / (n - 1f) - 0.5f;
            float hh = size * (1f - Math.Abs(k) * 1.1f) * R(rnd, 0.7f, 1.05f);
            list.Add((Math.Max(size * 0.18f, hh), dir + k * 80 + R(rnd, -8, 8), k * size * 0.32f, Ice[rnd.Next(Ice.Length)]));
        }
        var rad = dir * Math.PI / 180;
        float cx = (float)Math.Cos(rad), cy = (float)Math.Sin(rad); // quer zur Richtung
        foreach (var c in list.OrderByDescending(x => x.H))
            Crystal(g, new PointF(b.X + cx * c.Dx, b.Y + cy * c.Dx), c.H, c.H * R(rnd, 0.24f, 0.32f), c.A, c.C, alpha);
    }

    /// Unscharfer Kristall (Tiefe): mehrfach leicht versetzt und sehr transparent.
    public static void SoftCrystal(Graphics g, PointF p, float h, float w, float angle, Color c, int alpha)
    {
        foreach (var (dx, dy) in new[] { (0f, 0f), (-3f, 0f), (3f, 0f), (0f, -3f), (0f, 3f) })
            Crystal(g, new PointF(p.X + dx, p.Y + dy), h, w, angle, c, Math.Max(2, alpha / 2), false);
    }

    /// Lichtbrechung: schmaler Regenbogenstreifen (Jade → Kirschblüte → Gold).
    public static void Prism(Graphics g, PointF a, PointF b, float width, int alpha)
    {
        float dx = b.X - a.X, dy = b.Y - a.Y, len = Math.Max(1, (float)Math.Sqrt(dx * dx + dy * dy));
        float nx = -dy / len * width, ny = dx / len * width; // quer zum Strahl
        using var pen = new Pen(Color.White, width * 2);
        using var br = new LinearGradientBrush(new PointF(a.X - nx, a.Y - ny), new PointF(a.X + nx, a.Y + ny), Color.White, Color.White)
        {
            InterpolationColors = new ColorBlend { Colors = new[] { Theme.A(Theme.Cyan, 0), Theme.A(Theme.Cyan, alpha), Theme.A(Theme.Magenta, alpha), Theme.A(Theme.Amber, alpha), Theme.A(Theme.Amber, 0) }, Positions = new[] { 0f, 0.3f, 0.55f, 0.8f, 1f } }
        };
        pen.Brush = br; g.DrawLine(pen, a, b);
    }

    /// Herbstblatt (eigene Form): fünf spitze Lappen mit feinen Zähnchen, Stiel und hellen Adern.
    public static void Leaf(Graphics g, PointF c, float s, float rot, Color col, int alpha)
    {
        var st = g.Save();
        g.TranslateTransform(c.X, c.Y); g.RotateTransform(rot);
        var pts = LeafShape(s);
        using (var fb = new LinearGradientBrush(new RectangleF(-s, -s, s * 2, s * 2), Theme.A(col, alpha), Theme.A(Theme.Mix(col, Theme.Amber, 0.45), alpha), 60f)) g.FillPolygon(fb, pts);
        using (var ep = new Pen(Theme.A(Theme.Mix(col, Color.Black, 0.3), Math.Min(255, alpha + 20)), 0.7f)) g.DrawPolygon(ep, pts);
        using (var vp = new Pen(Theme.A(Theme.Mix(col, Color.White, 0.5), alpha * 2 / 3), Math.Max(0.6f, s / 12)))
        {
            g.DrawLine(vp, 0, s * 0.62f, 0, -s * 0.82f);
            foreach (var a in LobeA.Where(a => a != 0)) { var r = a * Math.PI / 180; g.DrawLine(vp, 0, s * 0.12f, (float)Math.Sin(r) * s * 0.66f, -(float)Math.Cos(r) * s * 0.66f + s * 0.05f); }
        }
        g.Restore(st);
    }

    static readonly float[] LobeA = { -108, -56, 0, 56, 108 }, LobeL = { 0.6f, 0.86f, 1f, 0.86f, 0.6f };
    static readonly Dictionary<int, PointF[]> leafCache = new();
    static PointF[] LeafShape(float s)
    {
        int key = (int)Math.Round(s * 4);
        if (leafCache.TryGetValue(key, out var p)) return p;
        var pts = new List<PointF>();
        for (int i = 0; i <= 90; i++)
        {
            float a = -150 + 300f * i / 90, r = 0.36f;
            for (int k = 0; k < 5; k++) { float t = Math.Max(0, 1 - Math.Abs(a - LobeA[k]) / 26f); r = Math.Max(r, 0.36f + (LobeL[k] - 0.36f) * t); }
            if (r > 0.42f) r += 0.05f * (float)Math.Abs(Math.Sin(a * Math.PI / 180 * 11));
            var rad = a * Math.PI / 180;
            pts.Add(new PointF((float)Math.Sin(rad) * r * s, -(float)Math.Cos(rad) * r * s + s * 0.1f));
        }
        pts.Add(new PointF(s * 0.03f, s * 0.62f)); pts.Add(new PointF(-s * 0.03f, s * 0.62f)); // Stiel
        p = pts.ToArray();
        if (leafCache.Count < 400) leafCache[key] = p;
        return p;
    }

    /// Fallende Herbstblätter (animiert, für kleine Flächen wie den Maskottchen-Bereich).
    public static void FallingLeaves(Graphics g, RectangleF area, float time, int count)
    {
        for (int i = 0; i < count; i++)
        {
            float seed = i * 61.7f + 13;
            float fx = (float)(Math.Sin(seed * 1.3) * 0.5 + 0.5), speed = 5f + (i % 3) * 2.5f;
            float y = area.Y + ((seed * 17 + time * speed * 10) % (area.Height + 50)) - 25;
            float x = area.X + fx * area.Width + (float)Math.Sin(time * 0.9 + i * 1.7) * 16;
            float rot = (float)Math.Sin(time * 1.4 + i) * 50 + i * 70;
            Leaf(g, new PointF(x, y), 6 + (i % 3) * 2, rot, Theme.Autumn[i % Theme.Autumn.Length], 90 + (i % 3) * 30);
        }
    }

    public static void Glow(Graphics g, PointF c, float r, Color col, int alpha)
    {
        using var gp = new GraphicsPath(); gp.AddEllipse(c.X - r, c.Y - r, r * 2, r * 2);
        using var pb = new PathGradientBrush(gp) { CenterPoint = c, CenterColor = Theme.A(col, alpha), SurroundColors = new[] { Theme.A(col, 0) } };
        g.FillPath(pb, gp);
    }

    /// Kristall-Splitter: sechseckiges Prisma mit Spitze, Facetten-Kanten und Lichtkante.
    public static void Crystal(Graphics g, PointF basePt, float h, float w, float angle, Color c, int alpha, bool facets = true)
    {
        var st = g.Save();
        g.TranslateTransform(basePt.X, basePt.Y); g.RotateTransform(angle);
        var pts = new[] { new PointF(0, -h), new PointF(w / 2, -h * 0.74f), new PointF(w / 2, -h * 0.06f), new PointF(0, 0), new PointF(-w / 2, -h * 0.06f), new PointF(-w / 2, -h * 0.74f) };
        using (var lg = new LinearGradientBrush(new RectangleF(-w / 2, -h, w, h), Theme.A(c, alpha), Theme.A(c, alpha / 5), 90f)) g.FillPolygon(lg, pts);
        using (var hl = new SolidBrush(Theme.A(Color.White, alpha / 3))) g.FillPolygon(hl, new[] { pts[0], pts[1], new PointF(w * 0.08f, -h * 0.5f), new PointF(0, -h * 0.72f) });
        using (var pen = new Pen(Theme.A(Theme.Mix(c, Color.White, 0.4), Math.Min(255, alpha * 2)), 1f)) g.DrawPolygon(pen, pts);
        if (facets && h > 12)
        {
            // Lichtbrechung auf der rechten Facette: Jade → Kirschblüte → Gold
            var face = new[] { pts[1], pts[2], new PointF(w * 0.18f, -h * 0.08f), new PointF(w * 0.18f, -h * 0.68f) };
            using (var pb = new LinearGradientBrush(new RectangleF(-1, -h, w / 2 + 2, h), Color.White, Color.White, 90f)
            { InterpolationColors = new ColorBlend { Colors = new[] { Theme.A(Theme.Cyan, alpha / 3), Theme.A(Theme.Magenta, alpha / 3), Theme.A(Theme.Amber, alpha / 4) }, Positions = new[] { 0f, 0.55f, 1f } } })
                g.FillPolygon(pb, face);
            using var fp = new Pen(Theme.A(Color.White, Math.Min(255, alpha + 10)), 0.8f);
            g.DrawLine(fp, 0, -h, 0, 0); g.DrawLine(fp, w / 2, -h * 0.74f, 0, -h * 0.6f); g.DrawLine(fp, -w / 2, -h * 0.74f, 0, -h * 0.6f);
        }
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
        var box = new Rectangle((int)r.X + 14, (int)r.Y + 28, (int)r.Width - 26, (int)r.Height - 32);
        // überlange Wörter (Pfade) umbrechen; passt der Text nicht in die Höhe, wortweise mit »…« kürzen (nie halbe Zeilen)
        var shown = Shorten(Breakable(text, f, box.Width), f, box.Width, box.Height);
        Txt.Draw(g, shown, f, box, Theme.Text, Flow | TextFormatFlags.EndEllipsis);
        if (font == null) f.Dispose();
    }

    const TextFormatFlags Flow = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;

    public static int BubbleHeight(string text, int width, Font font = null)
    {
        var f = font ?? Theme.Ui(9.5f);
        int h = Measure(Breakable(text ?? "", f, width - 26), f, width - 26) + 42;
        if (font == null) f.Dispose();
        return h;
    }

    // Messungen zwischenspeichern: die Maskottchen-Blase wird alle 50 ms neu gezeichnet
    static readonly Dictionary<(string, string, float, int), int> measureCache = new();
    static readonly Dictionary<(string, string, float, int), string> breakCache = new();

    static int Measure(string text, Font f, int width)
    {
        var key = (text, f.Name, f.Size, width);
        if (measureCache.TryGetValue(key, out var h)) return h;
        if (measureCache.Count > 300) measureCache.Clear();
        return measureCache[key] = TextRenderer.MeasureText(text, f, new Size(Math.Max(1, width), 4000), Flow).Height;
    }

    /// Wörter, die breiter als die Zeile sind (z. B. Pfade), an \ / . - _ bzw. notfalls zeichenweise umbrechbar machen.
    static string Breakable(string text, Font f, int width)
    {
        if (string.IsNullOrEmpty(text) || width < 20) return text ?? "";
        var key = (text, f.Name, f.Size, width);
        if (breakCache.TryGetValue(key, out var done)) return done;
        if (breakCache.Count > 300) breakCache.Clear();
        int W(string s) => TextRenderer.MeasureText(s, f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width;
        var lines = text.Split('\n');
        for (int li = 0; li < lines.Length; li++)
        {
            var words = lines[li].Split(' ');
            for (int wi = 0; wi < words.Length; wi++)
            {
                var word = words[wi];
                if (word.Length < 4 || W(word) <= width) continue;
                var sb = new System.Text.StringBuilder(); var cur = "";
                for (int i = 0; i < word.Length; i++)
                {
                    var next = cur + word[i];
                    if (cur.Length > 0 && W(next) > width)
                    {
                        // bevorzugt hinter einem Trennzeichen umbrechen
                        int cut = cur.LastIndexOfAny(new[] { '\\', '/', '.', '-', '_' });
                        if (cut > 0 && cut < cur.Length - 1) { sb.Append(cur[..(cut + 1)]).Append('\n'); cur = cur[(cut + 1)..] + word[i]; }
                        else { sb.Append(cur).Append('\n'); cur = word[i].ToString(); }
                    }
                    else cur = next;
                }
                words[wi] = sb.Append(cur).ToString();
            }
            lines[li] = string.Join(" ", words);
        }
        return breakCache[key] = string.Join("\n", lines);
    }

    /// Text so kürzen (wortweise, mit »…«), dass er in maxH passt. Passt er schon, unverändert.
    static string Shorten(string text, Font f, int width, int maxH)
    {
        if (maxH <= 0 || Measure(text, f, width) <= maxH) return text;
        var words = text.Split(' ');
        int lo = 1, hi = words.Length - 1, best = 0;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            if (Measure(string.Join(" ", words.Take(mid)) + " …", f, width) <= maxH) { best = mid; lo = mid + 1; } else hi = mid - 1;
        }
        return best == 0 ? text : string.Join(" ", words.Take(best)).TrimEnd(',', ';', ':', '–', '-') + " …";
    }

    /// Schrift für eine Sprechblase wählen: von size abwärts bis minSize (in 0,5-pt-Schritten), bis der Text
    /// in maxH passt. Liefert Schrift (Aufrufer gibt sie frei) und benötigte Blasenhöhe (ggf. > maxH bei minSize).
    public static (Font Font, int Height) FitBubble(string text, int width, int maxH, float size = 9f, float minSize = 7.5f)
    {
        for (float sz = size; ; sz -= 0.5f)
        {
            var f = Theme.Ui(Math.Max(sz, minSize));
            int h = BubbleHeight(text, width, f);
            if (h <= maxH || sz <= minSize) return (f, h);
            f.Dispose();
        }
    }
}

/// Panel mit Kristall-Hintergrund (Seiten und Kopfleisten); Kinder malen den passenden Ausschnitt dahinter.
class BackdropPanel : Panel, Deco.IBackdrop
{
    public int Style { get; set; }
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
        // Kein TranslateTransform: TextRenderer (Sprechblase, Titel) ignoriert ihn und säße sonst um area.X daneben.
        int figH = Math.Min(300, (int)(Height * 0.55));
        int bubbleW = Math.Min(440, Width - 120);
        var fig = YoumuArt.Figure(figH, true, Theme.Cyan, false, YoumuArt.PoseFor(mood, body), mood == Mascot.Mood.Worried ? Theme.A(Theme.Amber, 70) : default);
        int figW = fig != null ? fig.Width : 150;
        int total = figW + 30 + bubbleW;
        float x0 = area.X + Math.Max(10, (Width - total) / 2f), cy = area.Y + Height / 2f;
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
    }
}
