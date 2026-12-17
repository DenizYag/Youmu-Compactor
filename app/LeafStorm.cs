using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace YoumuCompactor;

/// Fliegende Herbstblätter und Blütenblätter über dem ganzen Fenster (Danmaku-Stil, eigene Formen).
/// Eigenes, durchklickbares Layered-Fenster über dem Hauptfenster: Pro Bild werden nur die Blätter in einen
/// festen DIB-Puffer gemalt und per UpdateLayeredWindow übergeben – die Seiten darunter zeichnen nicht neu.
/// Läuft nur, solange das Hauptfenster sichtbar und nicht minimiert ist. Abschaltbar über die Titelleiste.
sealed class LeafStorm : Form
{
    static string Flag => AppPaths.In("leaves.off");
    public static bool On
    {
        get => !File.Exists(Flag);
        set { try { if (value) File.Delete(Flag); else { Directory.CreateDirectory(AppPaths.WorkDir); File.WriteAllText(Flag, ""); } } catch { } }
    }

    struct P { public float X, Y, Vx, Vy, Rot, Vr, Flip, Vf, Sway, Phase, Size; public int Sprite; public bool Gust; }

    readonly Form owner;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 40 }; // 25 Bilder/s
    readonly List<P> ps = new();
    readonly Random rnd = new();
    readonly Bitmap[] near, far; // vorgerenderte Blätter (nah = kräftig, fern = blasser)
    DateTime last = DateTime.Now;
    double nextGust = 4;
    float clock;
    // Nur für Screenshots: --leafdump <datei> speichert nach 6 s ein Bild der Blätter-Ebene
    static readonly string dump = Array.IndexOf(Environment.GetCommandLineArgs(), "--leafdump") is var i and > 0 && i + 1 < Environment.GetCommandLineArgs().Length ? Environment.GetCommandLineArgs()[i + 1] : null;
    bool dumped;

    // DIB-Puffer
    IntPtr memDc, dib, oldObj; Bitmap surf; Size surfSize;

    const int SpriteSize = 64; const float SpriteS = 24f;

    public LeafStorm(Form owner)
    {
        this.owner = owner;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        near = Sprites(225); far = Sprites(130);
        timer.Tick += (_, _) => Frame();
        owner.Move += (_, _) => Sync(); owner.Resize += (_, _) => Sync();
        owner.VisibleChanged += (_, _) => Sync();
        owner.FormClosed += (_, _) => Close();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000; // LAYERED | TRANSPARENT | TOOLWINDOW | NOACTIVATE
            return cp;
        }
    }
    protected override bool ShowWithoutActivation => true;
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x84) { m.Result = (IntPtr)(-1); return; } // HTTRANSPARENT: Klicks gehen durch
        if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; }    // MA_NOACTIVATE
        base.WndProc(ref m);
    }

    /// Lage und Laufzustand an das Hauptfenster anpassen.
    public void Sync()
    {
        if (IsDisposed) return;
        bool run = On && owner.Visible && owner.WindowState != FormWindowState.Minimized;
        if (!run) { timer.Stop(); if (Visible) Hide(); return; }
        var r = owner.RectangleToScreen(owner.ClientRectangle);
        r.Y += 48; r.Height -= 48; // Titelleiste frei lassen
        if (r.Width < 50 || r.Height < 50) return;
        Bounds = r;
        if (!Visible) Show(owner);
        timer.Start();
    }

    static Bitmap[] Sprites(int alpha)
    {
        var list = new List<Bitmap>();
        foreach (var c in Theme.Autumn.Distinct())
        {
            var b = new Bitmap(SpriteSize, SpriteSize, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(b)) { Theme.Hq(g); Deco.Leaf(g, new PointF(SpriteSize / 2f, SpriteSize / 2f), SpriteS, 0, c, alpha); }
            list.Add(b);
        }
        // Kirschblütenblatt
        var p = new Bitmap(SpriteSize, SpriteSize, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(p)) { Theme.Hq(g); Deco.Petal(g, new PointF(SpriteSize / 2f, SpriteSize / 2f), SpriteS * 0.55f, 0, alpha * 3 / 4); }
        list.Add(p);
        return list.ToArray();
    }

    P Spawn(bool gust, bool anywhere)
    {
        var w = Width; var h = Height;
        var p = new P { Gust = gust, Phase = (float)rnd.NextDouble() * 6.28f };
        bool isNear = gust || rnd.NextDouble() < 0.45;
        p.Size = isNear ? 14 + (float)rnd.NextDouble() * 12 : 8 + (float)rnd.NextDouble() * 6;
        p.Sprite = (isNear ? 0 : 100) + (rnd.NextDouble() < 0.18 ? near.Length - 1 : rnd.Next(near.Length - 1));
        if (gust)
        {
            // Böe: Blätterwirbel quer durchs Fenster
            p.X = w + 30 + (float)rnd.NextDouble() * 160; p.Y = h * (0.1f + (float)rnd.NextDouble() * 0.6f);
            p.Vx = -260 - (float)rnd.NextDouble() * 220; p.Vy = 30 + (float)rnd.NextDouble() * 90;
            p.Vr = 200 + (float)rnd.NextDouble() * 300; p.Sway = 40;
        }
        else
        {
            if (anywhere) { p.X = (float)rnd.NextDouble() * w; p.Y = (float)rnd.NextDouble() * h; }
            else if (rnd.NextDouble() < 0.7) { p.X = (float)rnd.NextDouble() * (w + 300); p.Y = -30; }
            else { p.X = w + 30; p.Y = (float)rnd.NextDouble() * h * 0.6f; }
            float sp = isNear ? 1f : 0.6f;
            p.Vx = (-30 - (float)rnd.NextDouble() * 60) * sp; p.Vy = (45 + (float)rnd.NextDouble() * 55) * sp;
            p.Vr = ((float)rnd.NextDouble() - 0.5f) * 160; p.Sway = 18 + (float)rnd.NextDouble() * 26;
        }
        p.Rot = (float)rnd.NextDouble() * 360; p.Vf = 1.5f + (float)rnd.NextDouble() * 3f;
        return p;
    }

    void Frame()
    {
        if (!Visible || Width < 50) return;
        var now = DateTime.Now; float dt = (float)Math.Min(0.1, (now - last).TotalSeconds); last = now; clock += dt;
        int target = (int)Math.Clamp(Width * Height / 42000.0, 14, 46);
        if (ps.Count == 0) for (int i = 0; i < target; i++) ps.Add(Spawn(false, true));
        if (ps.Count(p => !p.Gust) < target && rnd.NextDouble() < 0.35) ps.Add(Spawn(false, false));
        nextGust -= dt;
        if (nextGust <= 0) { for (int i = 0; i < 18; i++) ps.Add(Spawn(true, false)); nextGust = 9 + rnd.NextDouble() * 8; }

        for (int i = ps.Count - 1; i >= 0; i--)
        {
            var p = ps[i];
            p.Phase += dt * 1.6f;
            p.X += (p.Vx + (float)Math.Cos(p.Phase) * p.Sway) * dt;
            p.Y += (p.Vy + (float)Math.Sin(p.Phase * 1.3f) * p.Sway * 0.4f) * dt;
            if (p.Gust) { p.Vy += (float)Math.Sin(p.Phase * 2) * 120 * dt; p.Vx *= 1 - 0.25f * dt; }
            p.Rot += p.Vr * dt; p.Flip += p.Vf * dt;
            if (p.Y > Height + 40 || p.X < -60 || (p.Gust && p.X < -40)) { ps.RemoveAt(i); continue; }
            ps[i] = p;
        }
        Render();
        if (dump != null && !dumped && clock > 6) { dumped = true; try { using var c = new Bitmap(surf); c.Save(dump, ImageFormat.Png); } catch { } }
    }

    void Render()
    {
        Ensure(Size);
        using (var g = Graphics.FromImage(surf))
        {
            g.CompositingMode = CompositingMode.SourceCopy; g.Clear(Color.Transparent); g.CompositingMode = CompositingMode.SourceOver;
            g.InterpolationMode = InterpolationMode.Bilinear; g.PixelOffsetMode = PixelOffsetMode.Half;
            foreach (var p in ps.OrderBy(p => p.Size))
            {
                var spr = p.Sprite >= 100 ? far[p.Sprite - 100] : near[p.Sprite];
                float sc = p.Size / SpriteS, fx = (float)Math.Cos(p.Flip);
                if (Math.Abs(fx) < 0.12f) fx = fx < 0 ? -0.12f : 0.12f; // Blatt dreht sich um die eigene Achse
                g.ResetTransform(); g.TranslateTransform(p.X, p.Y); g.RotateTransform(p.Rot); g.ScaleTransform(sc * fx, sc);
                g.DrawImage(spr, -SpriteSize / 2, -SpriteSize / 2, SpriteSize, SpriteSize);
            }
        }
        var screen = GetDC(IntPtr.Zero);
        var pt = new POINT { X = Left, Y = Top }; var sz = new SIZE { cx = surfSize.Width, cy = surfSize.Height }; var src = new POINT();
        var bf = new BLENDFUNCTION { BlendOp = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
        UpdateLayeredWindow(Handle, screen, ref pt, ref sz, memDc, ref src, 0, ref bf, 2);
        ReleaseDC(IntPtr.Zero, screen);
    }

    void Ensure(Size s)
    {
        if (surf != null && surfSize == s) return;
        Free();
        var bi = new BITMAPINFO { biSize = 40, biWidth = s.Width, biHeight = -s.Height, biPlanes = 1, biBitCount = 32 };
        var screen = GetDC(IntPtr.Zero);
        memDc = CreateCompatibleDC(screen);
        dib = CreateDIBSection(screen, ref bi, 0, out var bits, IntPtr.Zero, 0);
        ReleaseDC(IntPtr.Zero, screen);
        oldObj = SelectObject(memDc, dib);
        surf = new Bitmap(s.Width, s.Height, s.Width * 4, PixelFormat.Format32bppPArgb, bits);
        surfSize = s;
    }

    void Free()
    {
        surf?.Dispose(); surf = null;
        if (memDc != IntPtr.Zero) { SelectObject(memDc, oldObj); DeleteDC(memDc); memDc = IntPtr.Zero; }
        if (dib != IntPtr.Zero) { DeleteObject(dib); dib = IntPtr.Zero; }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { timer.Dispose(); foreach (var b in near.Concat(far)) b.Dispose(); }
        Free();
        base.Dispose(disposing);
    }

    // ---------------------------------------------------------------- Win32
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFO { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant, bmiColors; }
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
}
