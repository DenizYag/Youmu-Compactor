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

/// Logo: facettierter Kristall in Jade/Silber mit einer Kirschblüte davor.
static class IconArt
{
    public static void Draw(Graphics g, RectangleF r, bool background)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        float s = Math.Min(r.Width, r.Height), x0 = r.X, y0 = r.Y;
        PointF P(float fx, float fy) => new(x0 + fx * s, y0 + fy * s);
        if (background)
        {
            using var bg = Theme.Round(new RectangleF(x0, y0, s, s), s * 0.24f);
            using (var b = new LinearGradientBrush(new RectangleF(x0, y0, s, s), Color.FromArgb(30, 38, 76), Color.FromArgb(9, 11, 24), 90f)) g.FillPath(b, bg);
            if (s >= 32) { using var lg = new LinearGradientBrush(new RectangleF(x0, y0, s, s), Theme.A(Theme.Cyan, 170), Theme.A(Theme.Magenta, 170), 45f); using var bp = new Pen(lg, Math.Max(1f, s * 0.02f)); g.DrawPath(bp, bg); }
        }
        float k = background ? 0.8f : 1f, o = (1 - k) / 2;
        PointF Q(float fx, float fy) => P(o + fx * k, o + fy * k);
        // Kristall: Raute mit Facetten
        var top = Q(0.5f, 0.06f); var left = Q(0.2f, 0.42f); var right = Q(0.8f, 0.42f); var bot = Q(0.5f, 0.95f); var mid = Q(0.5f, 0.42f);
        var facets = new (PointF[] pts, int a)[]
        {
            (new[] { top, left, mid }, 255), (new[] { top, mid, right }, 200),
            (new[] { left, bot, mid }, 170), (new[] { mid, bot, right }, 130),
        };
        foreach (var (pts, a) in facets)
        {
            using var fb = new LinearGradientBrush(Q(0, 0), Q(1, 1), Color.FromArgb(a, 220, 250, 240), Color.FromArgb(a, 90, 210, 175));
            g.FillPolygon(fb, pts);
        }
        if (s >= 24) using (var ep = new Pen(Color.FromArgb(200, 255, 255, 255), Math.Max(1f, s * 0.015f)) { LineJoin = LineJoin.Round }) { g.DrawPolygon(ep, new[] { top, right, bot, left }); g.DrawLine(ep, left, right); g.DrawLine(ep, top, mid); }
        // Kirschblüte unten rechts
        if (s >= 24)
        {
            var fc = Q(0.72f, 0.74f); float pr = s * 0.11f * k;
            using var pb = new SolidBrush(Theme.Magenta); using var pl = new SolidBrush(Color.FromArgb(255, 220, 234));
            for (int i = 0; i < 5; i++)
            {
                double a = Math.PI * 2 * i / 5 - Math.PI / 2;
                float px = fc.X + (float)Math.Cos(a) * pr * 0.85f, py = fc.Y + (float)Math.Sin(a) * pr * 0.85f;
                g.FillEllipse(pb, px - pr * 0.6f, py - pr * 0.6f, pr * 1.2f, pr * 1.2f);
                g.FillEllipse(pl, px - pr * 0.28f, py - pr * 0.28f, pr * 0.56f, pr * 0.56f);
            }
            using var cb = new SolidBrush(Theme.Amber); g.FillEllipse(cb, fc.X - pr * 0.3f, fc.Y - pr * 0.3f, pr * 0.6f, pr * 0.6f);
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
