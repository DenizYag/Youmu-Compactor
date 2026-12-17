using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace YoumuCompactor;

/// Echte Symbole von Programmen/Spielen/Ordnern (Finding.Icon): im Hintergrund laden, nach Pfad zwischenspeichern.
/// Nur lokale Pfade – Netzlaufwerke und UNC-Pfade werden nie angefasst. Fehlschlag → null (Aufrufer zeichnet sein Ersatzsymbol).
static class FileIcons
{
    static readonly ConcurrentDictionary<string, Bitmap> cache = new(StringComparer.OrdinalIgnoreCase);
    static readonly BlockingCollection<string> queue = new();
    static readonly HashSet<string> queued = new(StringComparer.OrdinalIgnoreCase);
    static Thread worker;
    /// Wird im Hintergrund-Thread ausgelöst, sobald ein Symbol fertig ist.
    public static event Action Loaded;

    /// Liefert das Symbol, falls schon geladen; sonst null und Laden wird angestoßen.
    public static Bitmap Get(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (cache.TryGetValue(path, out var b)) return b;
        lock (queued)
        {
            if (!queued.Add(path)) return null;
            if (worker == null)
            {
                worker = new Thread(Work) { IsBackground = true, Name = "FileIcons" };
                worker.SetApartmentState(ApartmentState.STA);   // Shell-Aufrufe wollen STA
                worker.Start();
            }
        }
        queue.Add(path);
        return null;
    }

    static void Work()
    {
        foreach (var p in queue.GetConsumingEnumerable())
        {
            Bitmap b;
            try { b = Load(p); } catch { b = null; }
            cache[p] = b;
            try { Loaded?.Invoke(); } catch { }
        }
    }

    static Bitmap Load(string raw)
    {
        var s = Environment.ExpandEnvironmentVariables(raw.Trim().Trim('"'));
        int idx = 0;
        var m = Regex.Match(s, @"^(.*?\.(exe|dll|ico|ocx|cpl))""?\s*,\s*(-?\d+)$", RegexOptions.IgnoreCase);
        if (m.Success) { s = m.Groups[1].Value.Trim('"'); idx = int.Parse(m.Groups[3].Value); }
        if (s.StartsWith(@"\\") || !Path.IsPathFullyQualified(s)) return null;
        try { if (new DriveInfo(Path.GetPathRoot(s)).DriveType is DriveType.Network or DriveType.NoRootDirectory or DriveType.Unknown) return null; }
        catch { return null; }
        if (Directory.Exists(s)) return Shell(s);
        if (!File.Exists(s)) return null;
        var ext = Path.GetExtension(s).ToLowerInvariant();
        if (ext == ".ico") { try { using var ic = new Icon(s, 48, 48); return ic.ToBitmap(); } catch { } }
        if (ext is ".exe" or ".dll" or ".ico" or ".ocx" or ".cpl") { var b = Extract(s, idx, 48); if (b != null) return b; }
        try { using var ic = Icon.ExtractAssociatedIcon(s); if (ic != null) return ic.ToBitmap(); } catch { }
        return Shell(s);
    }

    static Bitmap Extract(string file, int index, int size)
    {
        var h = new IntPtr[1]; var ids = new uint[1];
        uint n = PrivateExtractIcons(file, index, size, size, h, ids, 1, 0);
        if (n == 0 || n == 0xFFFFFFFF || h[0] == IntPtr.Zero) return null;
        try { using var ic = Icon.FromHandle(h[0]); return ic.ToBitmap(); }
        finally { DestroyIcon(h[0]); }
    }

    static Bitmap Shell(string path)
    {
        var fi = new SHFILEINFO();
        var r = SHGetFileInfo(path, 0, ref fi, (uint)Marshal.SizeOf<SHFILEINFO>(), 0x100 /* SHGFI_ICON | SHGFI_LARGEICON */);
        if (r == IntPtr.Zero || fi.hIcon == IntPtr.Zero) return null;
        try { using var ic = Icon.FromHandle(fi.hIcon); return ic.ToBitmap(); }
        finally { DestroyIcon(fi.hIcon); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEINFO
    {
        public IntPtr hIcon; public int iIcon; public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO fi, uint cb, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, uint[] ids, uint n, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
}

/// Logo: leuchtender Jade-Kristall, den zwei Kirschblüten-Pfeile zusammendrücken (»Compactor«), auf nachtblauer
/// Kachel mit Neon-Rahmen. Kleine Größen (16–20 px) zeigen nur Kristall und Rahmen, damit es klar lesbar bleibt.
static class IconArt
{
    static readonly Color Jade = Color.FromArgb(70, 245, 205), JadeHi = Color.FromArgb(225, 255, 248), JadeLo = Color.FromArgb(0, 150, 140);
    static readonly Color Pink = Color.FromArgb(255, 95, 175);

    public static void Draw(Graphics g, RectangleF r, bool background)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        float s = Math.Min(r.Width, r.Height), x0 = r.X, y0 = r.Y;
        PointF P(float fx, float fy) => new(x0 + fx * s, y0 + fy * s);
        bool tiny = s < 24, arrows = s >= 24;
        if (background)
        {
            float bw = tiny ? 1f : Math.Max(1.5f, s * 0.05f);
            var tile = new RectangleF(x0 + bw / 2, y0 + bw / 2, s - bw, s - bw);
            using var bg = Theme.Round(tile, s * 0.22f);
            using (var b = new LinearGradientBrush(new RectangleF(x0, y0, s, s), Color.FromArgb(22, 26, 58), Color.FromArgb(5, 6, 16), 90f)) g.FillPath(b, bg);
            // Neon-Rahmen (groß mit weichem Schein nach innen)
            if (s >= 48)
                for (int i = 3; i >= 1; i--)
                {
                    using var gp = new Pen(Color.FromArgb(28, Jade), bw + i * s * 0.025f);
                    g.DrawPath(gp, bg);
                }
            using var lg = new LinearGradientBrush(new RectangleF(x0, y0, s, s), Jade, Pink, 45f);
            using var bp = new Pen(lg, bw);
            g.DrawPath(bp, bg);
        }
        // Kristall: langes Sechseck-Prisma mit Spitze oben und unten
        float cw = tiny ? 0.42f : arrows ? 0.34f : 0.38f, ch = tiny ? 0.72f : 0.66f;
        float cx = 0.5f, top = 0.5f - ch / 2, bot = 0.5f + ch / 2;
        var t = P(cx, top); var b2 = P(cx, bot);
        var lu = P(cx - cw / 2, top + ch * 0.3f); var ll = P(cx - cw / 2, top + ch * 0.7f);
        var ru = P(cx + cw / 2, top + ch * 0.3f); var rl = P(cx + cw / 2, top + ch * 0.7f);
        var c = P(cx, 0.5f);
        var outline = new[] { t, ru, rl, b2, ll, lu };
        if (s >= 32) // Schein hinter dem Kristall
        {
            using var gp = new GraphicsPath(); gp.AddEllipse(P(0.14f, 0.14f).X, P(0.14f, 0.14f).Y, s * 0.72f, s * 0.72f);
            using var pb = new PathGradientBrush(gp) { CenterColor = Color.FromArgb(90, Jade), SurroundColors = new[] { Color.FromArgb(0, Jade) } };
            g.FillPath(pb, gp);
        }
        using (var fb = new LinearGradientBrush(t, b2, JadeHi, JadeLo)) g.FillPolygon(fb, outline);
        // Facetten: links hell, rechts dunkler
        using (var lf = new SolidBrush(Color.FromArgb(110, 255, 255, 255))) g.FillPolygon(lf, new[] { t, lu, ll, c });
        using (var rf = new SolidBrush(Color.FromArgb(70, 0, 40, 60))) g.FillPolygon(rf, new[] { ru, rl, b2, c });
        using (var ep = new Pen(Color.FromArgb(tiny ? 200 : 235, 255, 255, 255), tiny ? 1f : Math.Max(1f, s * 0.022f)) { LineJoin = LineJoin.Round })
        {
            g.DrawPolygon(ep, outline);
            if (!tiny) { g.DrawLine(ep, t, c); g.DrawLine(ep, c, b2); g.DrawLine(ep, lu, c); g.DrawLine(ep, ru, c); }
        }
        // Kompressor-Pfeile: zwei Kirschblüten-Keile drücken von links und rechts auf den Kristall
        if (arrows)
        {
            float ay = 0.5f, ah = 0.2f, aw = 0.13f, gap = cw / 2 + 0.05f;
            using var ab = new SolidBrush(Pink);
            using var ap = new Pen(Color.FromArgb(255, 210, 230), Math.Max(1f, s * 0.012f)) { LineJoin = LineJoin.Round };
            foreach (int dir in new[] { -1, 1 })
            {
                float tip = cx + dir * gap, back = tip + dir * aw;
                var tri = new[] { P(tip, ay), P(back, ay - ah / 2), P(back, ay + ah / 2) };
                g.FillPolygon(ab, tri);
                if (s >= 48) g.DrawPolygon(ap, tri);
                // Schaft
                float sh = ah * 0.34f, end = back + dir * aw * 0.7f;
                var shaft = new RectangleF(Math.Min(back, end) * s + x0, (ay - sh / 2) * s + y0, Math.Abs(end - back) * s, sh * s);
                g.FillRectangle(ab, shaft);
            }
        }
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
    public static void WriteIco(string path, Func<int, Bitmap> render = null)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
        render ??= sz => Render(sz);
        var pngs = sizes.Select(sz => { using var b = render(sz); using var ms = new MemoryStream(); b.Save(ms, ImageFormat.Png); return ms.ToArray(); }).ToList();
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
