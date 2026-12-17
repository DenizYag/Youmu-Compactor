using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace YoumuCompactor;

/// Fliegende Herbstblätter über dem Fenster – aber nur in den freien Flächen, nie über Text oder Karten.
/// Eigenes, durchklickbares Layered-Fenster über dem Hauptfenster: Pro Bild werden nur die Blätter in einen festen
/// DIB-Puffer gemalt und per UpdateLayeredWindow übergeben – die Seiten darunter zeichnen nicht neu.
/// Freie Flächen: Alle ~0,5–2,5 s wird das Hauptfenster per PrintWindow abgebildet und mit dem reinen Seiten-
/// hintergrund (Deco) verglichen. Wo beides gleich ist, ist nur Hintergrund – nur dort dürfen Blätter sichtbar sein
/// (Clip-Region mit etwas Abstand). Blätter, die eine Karte kreuzen, verschwinden so »hinter« ihr.
/// Läuft nur, solange das Hauptfenster sichtbar und nicht minimiert ist. Abschaltbar über die Titelleiste.
sealed class LeafStorm : Form
{
    static string Flag => AppPaths.In("leaves.off");
    public static bool On
    {
        get => !File.Exists(Flag);
        set { try { if (value) File.Delete(Flag); else { Directory.CreateDirectory(AppPaths.WorkDir); File.WriteAllText(Flag, ""); } } catch { } }
    }

    /// Ein Blatt: Tiefe 0 = fern (klein, blass, langsam) … 2 = nah.
    struct P { public float X, Y, Vx, Vy, Rot, Vr, Swing, SwingW, SwingA, Flip, Vf, Scale, Drag; public int Depth, Sprite; }

    const int TopBar = 48;          // Titelleiste frei lassen
    const int Cell = 8;             // Raster der Frei-Maske
    const int SpriteSize = 72; const float LeafS = 27f;

    readonly Form owner;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 40 }; // 25 Bilder/s
    readonly List<P> ps = new();
    readonly Random rnd = new();
    readonly Bitmap[][] sprites; // [Tiefe][Variante]
    DateTime last = DateTime.Now;
    float clock, wind = -14, gust, gustT = -1, nextGust = 6;

    // Frei-Maske
    Region free; Bitmap cap, refBmp; DateTime maskAt = DateTime.MinValue; double maskEvery = 600; bool maskDirty = true;

    // Nur für Screenshots: --leafdump <datei> speichert nach 6 s ein Bild der Blätter-Ebene (+ <datei>.mask.png)
    static readonly string dump = Array.IndexOf(Environment.GetCommandLineArgs(), "--leafdump") is var i and > 0 && i + 1 < Environment.GetCommandLineArgs().Length ? Environment.GetCommandLineArgs()[i + 1] : null;
    bool dumped;

    // DIB-Puffer
    IntPtr memDc, dib, oldObj; Bitmap surf; Size surfSize;

    public LeafStorm(Form owner)
    {
        this.owner = owner;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        sprites = new[] { Sprites(0), Sprites(1), Sprites(2) };
        timer.Tick += (_, _) => Frame();
        owner.Move += (_, _) => Sync(); owner.Resize += (_, _) => { maskDirty = true; Sync(); };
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
        r.Y += TopBar; r.Height -= TopBar;
        if (r.Width < 50 || r.Height < 50) return;
        Bounds = r;
        if (!Visible) Show(owner);
        timer.Start();
    }

    // ---------------------------------------------------------------- Blatt-Bilder (eigene Formen)
    static readonly (Color Base, Color Tip)[] Palette =
    {
        (Theme.LeafRed, Theme.LeafGold), (Theme.LeafOrange, Theme.LeafRed), (Theme.LeafGold, Theme.LeafOrange),
        (Theme.LeafWine, Theme.LeafRed), (Color.FromArgb(168, 150, 58), Theme.LeafGold),
    };
    const int Shapes = 3; // Ahorn, Buche, Eiche (+ Kirschblütenblatt als letzte Variante)

    static Bitmap[] Sprites(int depth)
    {
        var list = new List<Bitmap>();
        float alpha = depth switch { 0 => 0.42f, 1 => 0.68f, _ => 0.9f };
        for (int s = 0; s < Shapes; s++)
            foreach (var (b, t) in Palette)
            {
                // ferne Blätter: blasser, Richtung Nachtblau entsättigt
                var cb = depth == 0 ? Theme.Mix(b, Theme.Bg, 0.35) : b; var ct = depth == 0 ? Theme.Mix(t, Theme.Bg, 0.35) : t;
                list.Add(Render(depth, g => DrawLeaf(g, s, cb, ct, (int)(255 * alpha), list.Count)));
            }
        list.Add(Render(depth, g => Deco.Petal(g, new PointF(0, 0), LeafS * 0.42f, 0, (int)(200 * alpha))));
        return list.ToArray();
    }

    /// Rendert ein Blatt mittig in ein Sprite; ferne Blätter halb so groß gerendert und hochskaliert (leicht unscharf).
    static Bitmap Render(int depth, Action<Graphics> draw)
    {
        var b = new Bitmap(SpriteSize, SpriteSize, PixelFormat.Format32bppPArgb);
        if (depth == 0)
        {
            using var small = new Bitmap(SpriteSize / 2, SpriteSize / 2, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(small)) { Theme.Hq(g); g.TranslateTransform(SpriteSize / 4f, SpriteSize / 4f); g.ScaleTransform(0.5f, 0.5f); draw(g); }
            using var g2 = Graphics.FromImage(b); g2.InterpolationMode = InterpolationMode.HighQualityBilinear; g2.PixelOffsetMode = PixelOffsetMode.Half;
            g2.DrawImage(small, new Rectangle(0, 0, SpriteSize, SpriteSize));
        }
        else
        {
            using var g = Graphics.FromImage(b); Theme.Hq(g); g.TranslateTransform(SpriteSize / 2f, SpriteSize / 2f); draw(g);
        }
        return b;
    }

    /// Natürliche Blattform mit Stiel und Adern, Farbverlauf vom Stiel zur Spitze, feine Kante, ein paar Flecken.
    static void DrawLeaf(Graphics g, int shape, Color baseC, Color tipC, int a, int seed)
    {
        var r = new Random(seed * 31 + 7);
        float s = LeafS;
        using var path = new GraphicsPath();
        var veins = new List<(PointF A, PointF B)>();
        float baseY = s * 0.62f; // Blattgrund (Stielansatz), Spitze bei -s
        if (shape == 0)
        {
            // Ahorn: 5 Lappen mit gezacktem Rand
            float[] la = { -112, -58, 0, 58, 112 }, ll = { 0.58f, 0.86f, 1f, 0.86f, 0.58f };
            var pts = new List<PointF>();
            for (int k = 0; k <= 160; k++)
            {
                float th = -150 + 300f * k / 160, rad = 0.3f;
                for (int j = 0; j < 5; j++) { float d = Math.Abs(th - la[j]); rad = Math.Max(rad, ll[j] * (float)Math.Pow(Math.Max(0, Math.Cos(d * Math.PI / 180 * 2.6)), 1.6)); }
                rad += 0.035f * (float)Math.Abs(Math.Sin(th * Math.PI / 180 * 22));
                double tr = th * Math.PI / 180;
                pts.Add(new PointF((float)Math.Sin(tr) * s * rad, -(float)Math.Cos(tr) * s * rad + s * 0.12f));
            }
            path.AddPolygon(pts.ToArray());
            baseY = s * 0.3f;
            foreach (var (an, len) in la.Zip(ll)) { double tr = an * Math.PI / 180; veins.Add((new PointF(0, baseY), new PointF((float)Math.Sin(tr) * s * len * 0.85f, -(float)Math.Cos(tr) * s * len * 0.85f + s * 0.12f))); }
        }
        else
        {
            // Buche (glatt, spitz) bzw. Eiche (gewellte Lappen): Halbbreite entlang der Mittelrippe
            var left = new List<PointF>(); var right = new List<PointF>();
            for (int k = 0; k <= 60; k++)
            {
                float u = k / 60f; // 0 = Grund, 1 = Spitze
                float y = baseY - u * (baseY + s);
                float w = shape == 1
                    ? s * 0.4f * (float)Math.Pow(Math.Sin(Math.PI * Math.Pow(u, 0.85)), 0.9) * (1 + 0.04f * (float)Math.Sin(u * 60))
                    : s * 0.34f * (float)Math.Pow(Math.Sin(Math.PI * u), 0.7) * (0.7f + 0.3f * (float)Math.Abs(Math.Sin(u * Math.PI * 4.5)));
                left.Add(new PointF(-w, y)); right.Add(new PointF(w, y));
            }
            right.Reverse();
            path.AddPolygon(left.Concat(right).ToArray());
            veins.Add((new PointF(0, baseY), new PointF(0, -s * 0.92f)));
            int n = shape == 1 ? 6 : 4;
            for (int k = 1; k <= n; k++)
            {
                float u = k / (n + 1f), y = baseY - u * (baseY + s), w = s * (shape == 1 ? 0.33f : 0.3f) * (float)Math.Sin(Math.PI * u);
                veins.Add((new PointF(0, y), new PointF(-w, y - s * 0.16f))); veins.Add((new PointF(0, y), new PointF(w, y - s * 0.16f)));
            }
        }
        // Stiel (leicht gebogen)
        using (var sp = new Pen(Theme.A(Theme.Mix(baseC, Color.FromArgb(70, 40, 20), 0.55), a), Math.Max(1.2f, s / 16)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawBezier(sp, 0, baseY - 2, 0.5f, baseY + s * 0.15f, -1.5f, baseY + s * 0.3f, -3.5f, baseY + s * 0.42f);
        // Fläche: Verlauf Grund → Spitze, dazu ein leichter Lichtschimmer
        using (var fb = new LinearGradientBrush(new RectangleF(-s, -s, s * 2, s * 1.7f), Theme.A(tipC, a), Theme.A(baseC, a), 90f)) g.FillPath(fb, path);
        using (var hb = new LinearGradientBrush(new RectangleF(-s, -s, s * 2, s * 2), Color.FromArgb(a * 40 / 255, 255, 240, 200), Color.FromArgb(0, 255, 240, 200), 35f)) g.FillPath(hb, path);
        // ein paar Altersflecken
        var st = g.Save(); g.SetClip(path, CombineMode.Intersect);
        using (var spot = new SolidBrush(Theme.A(Theme.Mix(baseC, Color.FromArgb(60, 30, 20), 0.5), a * 45 / 255)))
            for (int k = 0; k < 3; k++) { float x = (float)(r.NextDouble() - 0.5) * s * 0.8f, y = (float)(r.NextDouble() - 0.6) * s, d = s * (0.07f + (float)r.NextDouble() * 0.1f); g.FillEllipse(spot, x, y, d, d * 0.8f); }
        g.Restore(st);
        // Adern und Kante
        using (var vp = new Pen(Theme.A(Theme.Mix(baseC, Color.FromArgb(255, 236, 190), 0.45), a * 150 / 255), Math.Max(0.7f, s / 26)))
            foreach (var (p0, p1) in veins) g.DrawLine(vp, p0, p1);
        using (var ep = new Pen(Theme.A(Theme.Mix(baseC, Color.Black, 0.35), a * 140 / 255), 0.8f)) g.DrawPath(ep, path);
    }

    // ---------------------------------------------------------------- Bewegung
    P Spawn(bool anywhere, bool fromSide)
    {
        int w = Width, h = Height;
        double rd = rnd.NextDouble();
        int depth = rd < 0.4 ? 0 : rd < 0.75 ? 1 : 2;
        var p = new P { Depth = depth };
        float df = depth switch { 0 => 0.55f, 1 => 0.78f, _ => 1f };
        p.Scale = depth switch { 0 => 0.34f, 1 => 0.46f, _ => 0.6f } * (0.85f + (float)rnd.NextDouble() * 0.3f);
        p.Sprite = rnd.NextDouble() < 0.1 ? sprites[depth].Length - 1 : rnd.Next(sprites[depth].Length - 1);
        if (anywhere) { p.X = (float)rnd.NextDouble() * w; p.Y = (float)rnd.NextDouble() * h; }
        else if (fromSide) { p.X = w + 20 + (float)rnd.NextDouble() * 80; p.Y = (float)rnd.NextDouble() * h * 0.7f; }
        else { p.X = (float)rnd.NextDouble() * (w + 200); p.Y = -30; }
        p.Vy = (36 + (float)rnd.NextDouble() * 22) * df;
        p.Vx = wind * df;
        p.Swing = (float)rnd.NextDouble() * 6.28f; p.SwingW = 1.3f + (float)rnd.NextDouble() * 1.2f;
        p.SwingA = (16 + (float)rnd.NextDouble() * 26) * df;
        p.Rot = (float)rnd.NextDouble() * 360; p.Vr = rnd.NextDouble() < 0.3 ? ((float)rnd.NextDouble() - 0.5f) * 220 : 0;
        p.Flip = (float)rnd.NextDouble() * 6.28f; p.Vf = 1f + (float)rnd.NextDouble() * 2.5f;
        p.Drag = (0.6f + (float)rnd.NextDouble() * 0.8f) * df;
        return p;
    }

    void Frame()
    {
        if (!Visible || Width < 50) return;
        var now = DateTime.Now; float dt = (float)Math.Min(0.1, (now - last).TotalSeconds); last = now; clock += dt;
        if (maskDirty || (now - maskAt).TotalMilliseconds > maskEvery) UpdateMask();

        // Wind: leichte Grundbrise, ab und zu eine Böe (schwillt an, ebbt ab)
        nextGust -= dt;
        if (nextGust <= 0 && gustT < 0) { gustT = 0; nextGust = 10 + (float)rnd.NextDouble() * 10; int n = 2 + rnd.Next(3); for (int k = 0; k < n; k++) ps.Add(Spawn(false, true)); }
        if (gustT >= 0) { gustT += dt; gust = gustT < 1.2f ? -150 * gustT / 1.2f : -150 * (float)Math.Exp(-(gustT - 1.2f) * 0.8f); if (gustT > 6) { gustT = -1; gust = 0; } }
        float w = wind + gust + (float)Math.Sin(clock * 0.37) * 8;

        int target = (int)Math.Clamp(Width * Height / 120000.0, 4, 12);
        if (ps.Count == 0) for (int k = 0; k < target; k++) ps.Add(Spawn(true, false));
        if (ps.Count < target && rnd.NextDouble() < 0.04) ps.Add(Spawn(false, false));

        for (int k = ps.Count - 1; k >= 0; k--)
        {
            var p = ps[k];
            float df = p.Depth switch { 0 => 0.55f, 1 => 0.78f, _ => 1f };
            p.Vx += (w * df - p.Vx) * Math.Min(1, p.Drag * dt * 1.5f);    // vom Wind mitgenommen (träge)
            p.Swing += p.SwingW * dt;
            float sw = (float)Math.Sin(p.Swing);
            // Pendeln wie ein fallendes Blatt: seitlich hin und her, beim Umkehren langsamer fallen
            p.X += (p.Vx + (float)Math.Cos(p.Swing) * p.SwingA * p.SwingW) * dt;
            p.Y += p.Vy * (0.65f + 0.35f * Math.Abs(sw)) * dt;
            p.Rot += (p.Vr + gust * -0.6f * df) * dt;
            p.Flip += (p.Vf + Math.Abs(gust) / 60f) * dt;
            if (p.Y > Height + 40 || p.X < -60 || p.X > Width + 320) { ps.RemoveAt(k); continue; }
            ps[k] = p;
        }
        Render();
        if (dump != null && !dumped && clock > 6) { dumped = true; Dump(); }
    }

    void Render()
    {
        Ensure(Size);
        using (var g = Graphics.FromImage(surf))
        {
            g.CompositingMode = CompositingMode.SourceCopy; g.Clear(Color.Transparent); g.CompositingMode = CompositingMode.SourceOver;
            if (free != null)
            {
                g.SetClip(free, CombineMode.Replace);
                g.InterpolationMode = InterpolationMode.Bilinear; g.PixelOffsetMode = PixelOffsetMode.Half;
                foreach (var p in ps.OrderBy(p => p.Depth))
                {
                    var spr = sprites[p.Depth][p.Sprite];
                    float fx = (float)Math.Cos(p.Flip);
                    if (Math.Abs(fx) < 0.1f) fx = fx < 0 ? -0.1f : 0.1f; // Blatt dreht sich um die eigene Achse
                    float tilt = (float)Math.Sin(p.Swing) * 32;           // kippt beim Pendeln mit
                    g.ResetTransform(); g.TranslateTransform(p.X, p.Y); g.RotateTransform(p.Rot + tilt);
                    g.ScaleTransform(p.Scale * fx, p.Scale * (0.82f + 0.18f * Math.Abs((float)Math.Cos(p.Swing))));
                    g.DrawImage(spr, -SpriteSize / 2, -SpriteSize / 2, SpriteSize, SpriteSize);
                }
            }
        }
        var screen = GetDC(IntPtr.Zero);
        var pt = new POINT { X = Left, Y = Top }; var sz = new SIZE { cx = surfSize.Width, cy = surfSize.Height }; var src = new POINT();
        var bf = new BLENDFUNCTION { BlendOp = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
        UpdateLayeredWindow(Handle, screen, ref pt, ref sz, memDc, ref src, 0, ref bf, 2);
        ReleaseDC(IntPtr.Zero, screen);
    }

    // ---------------------------------------------------------------- Frei-Maske (wo ist nur Hintergrund?)
    void UpdateMask()
    {
        maskAt = DateTime.Now; maskDirty = false;
        var sw = Stopwatch.StartNew();
        try
        {
            var ws = owner.Size; var cs = owner.ClientSize;
            if (cs.Width < 50 || cs.Height < TopBar + 50) return;
            var off = owner.PointToScreen(Point.Empty); off.Offset(-owner.Left, -owner.Top); // Client im Fenster
            if (cap == null || cap.Size != ws) { cap?.Dispose(); cap = new Bitmap(ws.Width, ws.Height, PixelFormat.Format32bppArgb); }
            if (refBmp == null || refBmp.Size != cs) { refBmp?.Dispose(); refBmp = new Bitmap(cs.Width, cs.Height, PixelFormat.Format32bppArgb); }
            bool ok;
            using (var g = Graphics.FromImage(cap))
            {
                var hdc = g.GetHdc();
                try { ok = PrintWindow(owner.Handle, hdc, 2); } finally { g.ReleaseHdc(hdc); } // PW_RENDERFULLCONTENT
            }
            if (!ok) owner.DrawToBitmap(cap, new Rectangle(0, 0, ws.Width, ws.Height));
            using (var g = Graphics.FromImage(refBmp)) { g.Clear(Color.FromArgb(255, 255, 0, 255)); PaintRef(g, owner, Point.Empty); }

            int gw = (cs.Width + Cell - 1) / Cell, gh = (cs.Height + Cell - 1) / Cell;
            var busy = new bool[gw, gh];
            var dc = cap.LockBits(new Rectangle(0, 0, ws.Width, ws.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var dr = refBmp.LockBits(new Rectangle(0, 0, cs.Width, cs.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var a = new byte[dc.Stride * ws.Height]; Marshal.Copy(dc.Scan0, a, 0, a.Length);
                var b = new byte[dr.Stride * cs.Height]; Marshal.Copy(dr.Scan0, b, 0, b.Length);
                for (int y = TopBar; y < cs.Height; y += 2)
                {
                    int cy = y + off.Y; if (cy < 0 || cy >= ws.Height) continue;
                    for (int x = 0; x < cs.Width; x += 2)
                    {
                        int cx = x + off.X; if (cx < 0 || cx >= ws.Width) continue;
                        if (busy[x / Cell, y / Cell]) continue;
                        int oa = cy * dc.Stride + cx * 4, ob = y * dr.Stride + x * 4;
                        int d = Math.Abs(a[oa] - b[ob]) + Math.Abs(a[oa + 1] - b[ob + 1]) + Math.Abs(a[oa + 2] - b[ob + 2]);
                        if (d > 14) busy[x / Cell, y / Cell] = true;
                    }
                }
            }
            finally { cap.UnlockBits(dc); refBmp.UnlockBits(dr); }

            // Abstand zu Inhalten: belegte Zellen um 1 Zelle ausdehnen
            var grown = new bool[gw, gh];
            for (int x = 0; x < gw; x++)
                for (int y = 0; y < gh; y++)
                    if (busy[x, y])
                        for (int dx = -1; dx <= 1; dx++)
                            for (int dy = -1; dy <= 1; dy++)
                            { int nx = x + dx, ny = y + dy; if (nx >= 0 && ny >= 0 && nx < gw && ny < gh) grown[nx, ny] = true; }

            var reg = new Region(Rectangle.Empty);
            for (int y = TopBar / Cell; y < gh; y++)
                for (int x = 0; x < gw;)
                {
                    if (grown[x, y]) { x++; continue; }
                    int x0 = x; while (x < gw && !grown[x, y]) x++;
                    reg.Union(new Rectangle(x0 * Cell, y * Cell - TopBar, (x - x0) * Cell, Cell));
                }
            free?.Dispose(); free = reg;
        }
        catch { free?.Dispose(); free = null; } // im Zweifel keine Blätter statt Blätter über Text
        finally
        {
            // teure Abbildung seltener wiederholen (max. ~3 % der Zeit)
            maskEvery = Math.Clamp(sw.Elapsed.TotalMilliseconds * 30, 500, 2500);
        }
    }

    /// Reiner Seitenhintergrund an der Stelle jedes sichtbaren Hintergrund-Elements (wie Deco.Backdrop ihn zeichnet).
    static void PaintRef(Graphics g, Control parent, Point off)
    {
        for (int k = parent.Controls.Count - 1; k >= 0; k--) // unten zuerst
        {
            var c = parent.Controls[k];
            if (!c.Visible) continue;
            var o = new Point(off.X + c.Left, off.Y + c.Top);
            if (c is Deco.IBackdrop)
            {
                var b = Deco.BackdropImage(c);
                if (b != null) { var cm = g.CompositingMode; g.CompositingMode = CompositingMode.SourceCopy; g.DrawImageUnscaled(b, o); g.CompositingMode = cm; }
            }
            else PaintRef(g, c, o);
        }
    }

    void Dump()
    {
        try
        {
            using (var c = new Bitmap(surf)) c.Save(dump, ImageFormat.Png);
            using var m = new Bitmap(Width, Height);
            using (var g = Graphics.FromImage(m)) { g.Clear(Color.FromArgb(120, 0, 0, 0)); if (free != null) using (var fb = new SolidBrush(Color.FromArgb(160, 80, 200, 120))) g.FillRegion(fb, free); }
            m.Save(Path.ChangeExtension(dump, ".mask.png"), ImageFormat.Png);
        }
        catch { }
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
        if (disposing)
        {
            timer.Dispose(); free?.Dispose(); cap?.Dispose(); refBmp?.Dispose();
            foreach (var b in sprites.SelectMany(x => x)) b.Dispose();
        }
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
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
}
