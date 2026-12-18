using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace YoumuCompactor;

/// Designsystem im Youmu-Stil: Nachtblau, Silber, Geister-Jade, Kirschblüte; Kristallglas, Glow-Text, Steuerelemente.
static class Theme
{
    public static readonly Color Bg = Color.FromArgb(9, 12, 27);          // Nachtblau
    public static readonly Color Surface = Color.FromArgb(15, 20, 40);
    public static readonly Color Surface2 = Color.FromArgb(22, 29, 56);
    public static readonly Color Hover = Color.FromArgb(30, 39, 72);
    public static readonly Color Line = Color.FromArgb(42, 53, 90);
    public static readonly Color Text = Color.FromArgb(238, 242, 252);
    public static readonly Color Mute = Color.FromArgb(146, 156, 192);
    public static readonly Color Dim = Color.FromArgb(86, 96, 132);
    public static readonly Color Silver = Color.FromArgb(206, 214, 234); // Silberhaar / Klinge

    public static readonly Color Cyan = Color.FromArgb(110, 232, 196);   // Geister-Jade
    public static readonly Color Magenta = Color.FromArgb(255, 138, 188); // Kirschblüte
    public static readonly Color Lime = Color.FromArgb(168, 238, 112);
    public static readonly Color Amber = Color.FromArgb(255, 196, 61);
    public static readonly Color Orange = Color.FromArgb(255, 128, 64);
    public static readonly Color Red = Color.FromArgb(255, 96, 112);
    public static readonly Color Violet = Color.FromArgb(160, 170, 255);
    // Herbstlaub: Ahornrot, Orange, Gold, Weinrot
    public static readonly Color LeafRed = Color.FromArgb(222, 74, 48), LeafOrange = Color.FromArgb(242, 128, 44), LeafGold = Color.FromArgb(238, 184, 64), LeafWine = Color.FromArgb(184, 48, 66);
    public static readonly Color[] Autumn = { LeafRed, LeafOrange, LeafGold, LeafWine, LeafOrange };

    /// Kristallglas-Fläche: dunkles Glas, heller Lichtreflex oben, feine Kante, kleine Facette rechts oben.
    public static void Glass(Graphics g, RectangleF r, float radius, Color accent, bool hover = false)
    {
        using var p = Round(r, radius);
        using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(RectangleF.Inflate(r, 0, 2), A(Surface2, 238), A(Surface, 242), 90f)) g.FillPath(b, p);
        // Kristallglas: schräge Facetten-Bänder (Lichtbrechung), auf die Fläche beschnitten
        var st = g.Save(); g.SetClip(p, System.Drawing.Drawing2D.CombineMode.Intersect);
        float fw = Math.Min(r.Width * 0.22f, 90);
        using (var fb = new SolidBrush(Color.FromArgb(hover ? 11 : 7, 255, 255, 255)))
            g.FillPolygon(fb, new[] { new PointF(r.X + r.Width * 0.18f, r.Y), new PointF(r.X + r.Width * 0.18f + fw, r.Y), new PointF(r.X + r.Width * 0.18f + fw - r.Height * 0.9f, r.Bottom), new PointF(r.X + r.Width * 0.18f - r.Height * 0.9f, r.Bottom) });
        using (var fb2 = new SolidBrush(A(accent, hover ? 12 : 7)))
            g.FillPolygon(fb2, new[] { new PointF(r.Right - fw * 0.9f, r.Y), new PointF(r.Right, r.Y), new PointF(r.Right, r.Y + r.Height * 0.5f) });
        g.Restore(st);
        var hr = new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, Math.Max(2, r.Height * 0.45f));
        using (var hp = Round(hr, radius))
        using (var hb = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(hr.X, hr.Y - 1, hr.Width, hr.Height + 4), Color.FromArgb(hover ? 30 : 20, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f)) g.FillPath(hb, hp);
        using (var pen = new System.Drawing.Drawing2D.LinearGradientBrush(r, A(accent, hover ? 200 : 120), A(Magenta, hover ? 120 : 50), 35f))
        using (var pp = new Pen(pen, 1.2f)) g.DrawPath(pp, p);
        float f = Math.Min(14, r.Height * 0.3f);
        using var fp = new Pen(A(Color.White, hover ? 90 : 50), 1f);
        g.DrawLine(fp, r.Right - radius - f, r.Y + 1.5f, r.Right - 1.5f, r.Y + radius + f * 0.4f);
        // kleine Kristalle wachsen aus der linken oberen Ecke
        if (r.Width >= 220 && r.Height >= 130)
        {
            var b0 = new PointF(r.X + 5, r.Y + 5);
            var ca = Mix(accent, Cyan, 0.4);
            Deco.Crystal(g, new PointF(b0.X + 4, b0.Y), 9, 6f, -12, Magenta, hover ? 150 : 105);
            Deco.Crystal(g, new PointF(b0.X, b0.Y + 4), 8, 5.5f, -78, Silver, hover ? 150 : 105);
            Deco.Crystal(g, b0, 13, 8f, -45, ca, hover ? 175 : 125);
            Deco.Sparkle(g, new PointF(b0.X - 7, b0.Y - 7), 1.8f, Color.White, hover ? 220 : 150);
        }
    }

    /// Ein paar schwebende Kirschblütenblätter als Hintergrund-Deko.
    public static void Petals(Graphics g, RectangleF area, float time, int count)
    {
        var st = g.Save();
        for (int i = 0; i < count; i++)
        {
            float seed = i * 97.31f;
            float fx = (float)((Math.Sin(seed) * 0.5 + 0.5)), speed = 6f + (i % 3) * 3f;
            float y = area.Y + ((seed * 13 + time * speed * 10) % (area.Height + 40)) - 20;
            float x = area.X + fx * area.Width + (float)Math.Sin(time * 0.8 + i) * 10;
            float s = 5 + (i % 3) * 2;
            g.TranslateTransform(x, y); g.RotateTransform((time * 40 + i * 50) % 360);
            using (var pb = new SolidBrush(A(Magenta, 26 + (i % 3) * 10)))
            using (var pp = new System.Drawing.Drawing2D.GraphicsPath())
            {
                pp.AddBezier(0, -s, s * 0.9f, -s * 0.5f, s * 0.6f, s * 0.7f, 0, s);
                pp.AddBezier(0, s, -s * 0.6f, s * 0.7f, -s * 0.9f, -s * 0.5f, 0, -s);
                g.FillPath(pb, pp);
            }
            g.ResetTransform(); g.Restore(st); st = g.Save();
        }
        g.Restore(st);
    }
    // Schriftliste nur einmal laden (vorher 4× InstalledFontCollection beim Start)
    static HashSet<string> fonts;
    static string Pick(params string[] names)
    {
        if (fonts == null)
        {
            using var fc = new InstalledFontCollection();
            fonts = new HashSet<string>(fc.Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
        }
        foreach (var n in names) if (fonts.Contains(n)) return n;
        return "Segoe UI";
    }
    public static readonly string UiFamily = Pick("Segoe UI Variable Text", "Segoe UI");
    public static readonly string DisplayFamily = Pick("Segoe UI Variable Display", "Segoe UI");
    public static readonly string MonoFamily = Pick("Cascadia Mono", "Consolas");
    public static readonly string IconFamily = Pick("Segoe Fluent Icons", "Segoe MDL2 Assets");

    public static Font Ui(float size, FontStyle s = FontStyle.Regular) => new(UiFamily, size, s);
    public static Font Display(float size, FontStyle s = FontStyle.Bold) => new(DisplayFamily, size, s);
    public static Font Mono(float size) => new(MonoFamily, size);
    public static Font Icon(float size) => new(IconFamily, size);

    public static Color A(Color c, int alpha) => Color.FromArgb(Math.Clamp(alpha, 0, 255), c);
    public static Color Mix(Color a, Color b, double t) => Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    public static Color ScoreColor(int s) => s >= 85 ? Lime : s >= 65 ? Amber : s >= 45 ? Orange : Red;

    public static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        if (rad <= 0) { p.AddRectangle(r); return p; }
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }

    /// Fokusrahmen für alle gezeichneten Bedienelemente (nur bei Tastaturbedienung): Silber, 2 px, knapp außerhalb der Fläche.
    public static void FocusRing(Graphics g, RectangleF r, float radius)
    {
        using var p = Round(RectangleF.Inflate(r, 2.5f, 2.5f), radius + 2.5f);
        using var pen = new Pen(Silver, 2f);
        g.DrawPath(pen, p);
    }

    public static void Hq(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
    }

    /// Neon-Schrift: weicher Lichthof + heller Kern.
    public static void GlowText(Graphics g, string s, Font f, Color c, PointF at, int glow = 6, StringFormat sf = null)
    {
        if (string.IsNullOrEmpty(s)) return;
        using var path = new GraphicsPath();
        float em = g.DpiY * f.SizeInPoints / 72f;
        path.AddString(s, f.FontFamily, (int)f.Style, em, at, sf ?? StringFormat.GenericTypographic);
        var old = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
        for (int i = glow; i >= 1; i--)
        {
            using var pen = new Pen(A(c, (int)(26 * (1 - (i - 1) / (double)glow)) + 4), i * 2) { LineJoin = LineJoin.Round };
            g.DrawPath(pen, path);
        }
        using var b = new SolidBrush(Mix(c, Color.White, 0.25));
        g.FillPath(b, path);
        g.SmoothingMode = old;
    }

    public static SizeF Measure(Graphics g, string s, Font f) => g.MeasureString(s, f, PointF.Empty, StringFormat.GenericTypographic);

    public static void GlowLine(Graphics g, PointF a, PointF b, Color c, float w)
    {
        for (int i = 4; i >= 1; i--) { using var p = new Pen(A(c, 22), w + i * 3) { StartCap = LineCap.Round, EndCap = LineCap.Round }; g.DrawLine(p, a, b); }
        using var core = new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round }; g.DrawLine(core, a, b);
    }

    /// Fortschrittsbalken mit Neon-Verlauf.
    public static void Bar(Graphics g, RectangleF r, double pct, Color a, Color b, bool glow = true)
    {
        using (var bg = Round(r, r.Height / 2)) using (var br = new SolidBrush(Surface2)) g.FillPath(br, bg);
        if (pct <= 0) return;
        var w = (float)Math.Max(r.Height, r.Width * Math.Min(1, pct));
        var fr = new RectangleF(r.X, r.Y, w, r.Height);
        if (glow)
            for (int i = 3; i >= 1; i--)
            {
                var gr = RectangleF.Inflate(fr, i * 2, i * 2);
                using var gp = Round(gr, gr.Height / 2); using var gb = new SolidBrush(A(b, 16)); g.FillPath(gb, gp);
            }
        using var p = Round(fr, r.Height / 2);
        using var lg = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y, r.Width + 2, r.Height), a, b, 0f);
        g.FillPath(lg, p);
    }

    public static string Fmt(long b) => b >= 1L << 30 ? $"{b / (double)(1L << 30):0.0} GB" : $"{b / (double)(1 << 20):0} MB";
    public static string Dur(double sec) => sec >= 60 ? $"{(int)sec / 60}:{(int)sec % 60:00} min" : $"{Math.Max(1, (int)Math.Round(sec))} s";

    // ---------------------------------------------------------------- dunkle, gezeichnete ListView
    public static void Style(ListView lv, int rowHeight = 30)
    {
        lv.OwnerDraw = true; lv.View = View.Details; lv.FullRowSelect = true; lv.HideSelection = false;
        lv.BackColor = Surface; lv.ForeColor = Text; lv.BorderStyle = BorderStyle.None; lv.Font = Ui(9.5f);
        // Zeilenhöhe über leere ImageList
        lv.SmallImageList = new ImageList { ImageSize = new Size(1, rowHeight) };
        typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(lv, true);
        lv.DrawColumnHeader += (_, e) =>
        {
            using var bg = new SolidBrush(Bg); e.Graphics.FillRectangle(bg, e.Bounds);
            using var f = Ui(9f, FontStyle.Bold);
            Txt.Draw(e.Graphics, e.Header!.Text.ToUpperInvariant(), f, Rectangle.Inflate(e.Bounds, -10, 0), Mute, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            using var pen = new Pen(Line); e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        };
        lv.DrawItem += (_, e) => { };
        lv.DrawSubItem += (_, e) =>
        {
            var g = e.Graphics; var it = e.Item!;
            bool sel = it.Selected;
            var row = new Rectangle(e.Bounds.X, e.Bounds.Y, e.Bounds.Width, e.Bounds.Height);
            using (var bg = new SolidBrush(sel ? Hover : (e.ItemIndex % 2 == 0 ? Surface : Color.FromArgb(13, 18, 26)))) g.FillRectangle(bg, row);
            var rect = Rectangle.Inflate(row, -10, 0);
            if (e.ColumnIndex == 0)
            {
                if (sel) { using var nb = new SolidBrush(Cyan); g.FillRectangle(nb, row.X, row.Y + 4, 3, row.Height - 8); }
                if (lv.CheckBoxes)
                {
                    var cb = new Rectangle(row.X + 4, row.Y + (row.Height - 16) / 2, 16, 16);
                    Hq(g);
                    using var cp = Round(cb, 4);
                    if (it.Checked)
                    {
                        using var fb = new SolidBrush(Cyan); g.FillPath(fb, cp);
                        using var tick = new Pen(Bg, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                        g.DrawLines(tick, new[] { new PointF(cb.X + 4, cb.Y + 8.5f), new PointF(cb.X + 7, cb.Y + 11.5f), new PointF(cb.X + 12.5f, cb.Y + 5) });
                    }
                    else { using var bp = new Pen(Dim, 1.4f); g.DrawPath(bp, cp); }
                    rect = new Rectangle(cb.Right + 10, row.Y, row.Right - cb.Right - 14, row.Height);
                }
            }
            var sub = e.SubItem!;
            var col = e.ColumnIndex == 0 ? it.ForeColor : sub.ForeColor;
            var font = e.ColumnIndex == 0 ? it.Font : sub.Font;
            Txt.Draw(g, sub.Text, font, rect, col, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };

        lv.ItemChecked += (_, _) => lv.Invalidate();
        lv.Resize += (_, _) => lv.Invalidate();
        lv.HandleCreated += (_, _) => SetWindowTheme(lv.Handle, "DarkMode_ItemsView", null);
    }

    [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr h, string app, string id);

    /// Erste Spalte füllt die Breite, keine horizontale Scrollleiste.
    public static void FillFirstColumn(ListView lv)
    {
        void Fit() { if (lv.Columns.Count == 0) return; int rest = 0; for (int i = 1; i < lv.Columns.Count; i++) rest += lv.Columns[i].Width; lv.Columns[0].Width = Math.Max(120, lv.ClientSize.Width - rest - 2); }
        lv.Resize += (_, _) => Fit(); lv.HandleCreated += (_, _) => Fit();
    }

    public static void StyleText(TextBox t, bool mono = true)
    {
        t.BackColor = Surface; t.ForeColor = Mute; t.BorderStyle = BorderStyle.None;
        t.Font = mono ? Mono(9.5f) : Ui(9.5f);
    }
}

/// Gezeichneter Button: Neon-Umrandung, Hover-Glow, abgerundet.
class NeonButton : Control
{
    public bool Primary { get; set; }
    public Color Accent { get; set; } = Theme.Cyan;
    public string Glyph { get; set; }
    bool hover, down;
    Keys tasteGedrueckt;   // Taste, die auf diesem Knopf gedrückt wurde (Enter/Leertaste lösen erst beim Loslassen aus)

    public NeonButton(string text, bool primary = false)
    {
        Text = text; Primary = primary;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        Cursor = Cursors.Hand; Height = 38; Font = Theme.Ui(9.5f, FontStyle.Bold); BackColor = Color.Transparent;
        Margin = new Padding(0, 0, 10, 0);
        TabStop = true; AccessibleRole = AccessibleRole.PushButton; AccessibleName = text;
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnTextChanged(EventArgs e) { AccessibleName = Text; Invalidate(); base.OnTextChanged(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { tasteGedrueckt = Keys.None; down = false; Invalidate(); base.OnLostFocus(e); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Space && Enabled)
        {
            tasteGedrueckt = e.KeyCode; down = e.KeyCode == Keys.Space; Invalidate();
            e.Handled = e.SuppressKeyPress = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        // nur wenn die Taste hier gedrückt wurde: ein Enter, das einen Dialog geöffnet hat, löst im neuen Dialog nichts aus
        if (e.KeyCode == tasteGedrueckt && tasteGedrueckt != Keys.None)
        {
            tasteGedrueckt = Keys.None; down = false; Invalidate();
            e.Handled = true;
            OnClick(EventArgs.Empty);
        }
        base.OnKeyUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Hq(g);
        Deco.PaintBehind(this, g);
        var r = new RectangleF(3.5f, 3.5f, Width - 7, Height - 7);
        var acc = Enabled ? Accent : Theme.Dim;
        using var path = Theme.Round(r, 8);
        if (Primary && Enabled)
        {
            using (var bb = new SolidBrush(Theme.A(Theme.Bg, 215))) g.FillPath(bb, path);
            for (int i = hover ? 4 : 2; i >= 1; i--) { using var gp = new Pen(Theme.A(acc, 30), i * 2.2f); g.DrawPath(gp, path); }
            using var fill = new LinearGradientBrush(RectangleF.Inflate(r, 2, 0), Theme.A(acc, down ? 90 : hover ? 70 : 48), Theme.A(Theme.Magenta, down ? 70 : hover ? 55 : 34), 0f);
            g.FillPath(fill, path);
            using var bp = new Pen(acc, 1.4f); g.DrawPath(bp, path);
        }
        else
        {
            using var fill = new LinearGradientBrush(RectangleF.Inflate(r, 0, 2), hover && Enabled ? Theme.Hover : Theme.Surface2, Theme.Surface, 90f); g.FillPath(fill, path);
            using var bp = new Pen(hover && Enabled ? Theme.A(acc, 180) : Theme.Line, 1.2f); g.DrawPath(bp, path);
        }
        // Glanz oben und Facetten-Kante rechts (Kristallglas)
        var hr = new RectangleF(r.X + 2, r.Y + 1.5f, r.Width - 4, r.Height * 0.42f);
        using (var hp = Theme.Round(hr, 6))
        using (var hb = new LinearGradientBrush(new RectangleF(hr.X, hr.Y - 1, hr.Width, hr.Height + 4), Color.FromArgb(hover ? 34 : 22, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f)) g.FillPath(hb, hp);
        if (Enabled) using (var fp = new Pen(Theme.A(Color.White, hover ? 110 : 60), 1f)) g.DrawLine(fp, r.Right - 16, r.Y + 1.5f, r.Right - 2, r.Y + 11);
        if (Primary && Enabled) { Deco.Sparkle(g, new PointF(r.Right - 9, r.Y + 6), hover ? 2.6f : 2f, Color.White, hover ? 220 : 160); }
        if (Focused && ShowFocusCues) Theme.FocusRing(g, r, 8);
        var fc = !Enabled ? Theme.Dim : Primary ? Color.White : hover ? acc : Theme.Text;
        var textRect = Rectangle.Round(r);
        if (!string.IsNullOrEmpty(Glyph))
        {
            using var gf = Theme.Icon(11f);
            var gs = TextRenderer.MeasureText(Glyph, gf);
            // Schrift verkleinern, bis Symbol + Text mit Rand in den Knopf passen (sonst ragt der Text rechts hinaus)
            var font = Font; Font? small = null;
            var ts = TextRenderer.MeasureText(Text, font, Size.Empty, TextFormatFlags.NoPadding);
            while (gs.Width + ts.Width + 6 > r.Width - 14 && font.Size > 7.5f)
            {
                small?.Dispose(); small = new Font(Font.FontFamily, font.Size - 0.5f, Font.Style); font = small;
                ts = TextRenderer.MeasureText(Text, font, Size.Empty, TextFormatFlags.NoPadding);
            }
            int total = gs.Width + 6 + ts.Width, x0 = (int)(r.X + (r.Width - total) / 2);
            Txt.Draw(g, Glyph, gf, new Rectangle(x0, (int)r.Y, gs.Width, (int)r.Height), Primary ? Color.White : acc, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            textRect = new Rectangle(x0 + gs.Width + 6, (int)r.Y, ts.Width + 2, (int)r.Height);
            Txt.Draw(g, Text, font, textRect, fc, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding);
            small?.Dispose();
        }
        else Txt.Draw(g, Text, Font, textRect, fc, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
    }
}

/// Eigener Dialog im App-Design statt Windows-MessageBox.
class NeonDialog : Form
{
    public static bool Ask(IWin32Window owner, string title, string body, string yes = "OK", string no = "Abbrechen", Color? accent = null, Mascot.Mood? youmu = Mascot.Mood.Normal)
    {
        using var d = new NeonDialog(title, body, yes, no, accent ?? Theme.Cyan, youmu);
        return d.ShowDialog(owner) == DialogResult.OK;
    }

    NeonDialog(string title, string body, string yes, string no, Color accent, Mascot.Mood? youmu)
    {
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
        BackColor = Theme.Surface; ForeColor = Theme.Text; Font = Theme.Ui(10f); KeyPreview = true;
        Padding = new Padding(28, 24, 28, 22);
        var bodyFont = Theme.Ui(10f);
        var sz = TextRenderer.MeasureText(body, bodyFont, new Size(520, 0), TextFormatFlags.WordBreak);
        int sideW = youmu == null ? 0 : (YoumuArt.Has ? 150 : 96) + 24, artW = sideW - 24;   // Youmu links neben dem Text, 24 px Abstand zum Text
        int wunschHoehe = Math.Min(720, Math.Max(youmu != null ? 270 : 0, sz.Height + 170));
        Size = Mass.Begrenzen(new Size(600 + sideW, wunschHoehe), Mass.Arbeitsbereich(ActiveForm));   // Ask wird vom aktiven Fenster aus gerufen
        bool rollt = sz.Height > 520 || Height < wunschHoehe;   // zu wenig Platz auf dem Bildschirm: Text rollt
        if (youmu != null)
        {
            var side = new Panel { Dock = DockStyle.Left, Width = sideW, BackColor = Theme.Surface };
            side.Paint += (_, e) =>
            {
                var g = e.Graphics; Theme.Hq(g);
                Deco.Glow(g, new PointF(artW / 2f, side.Height - 40), artW * 0.8f, youmu == Mascot.Mood.Worried ? Theme.Amber : accent, 34);
                Deco.Glow(g, new PointF(0, 0), artW, Theme.Magenta, 16);
                // Schatten hinter der Figur, hängende Kristalle oben, Cluster unten, Herbstlaub
                YoumuArt.Shadow(g, artW * 0.42f, side.Height * 0.7f, side.Height * 0.62f, false, Theme.Magenta, 16);
                YoumuArt.Shadow(g, artW * 0.8f, side.Height + 20, side.Height * 0.9f, true, Theme.Cyan, 12);
                var rnd = new Random(5);
                for (float x = 6; x < sideW; x += 13 + rnd.Next(14)) { float hh = 8 + rnd.Next(22); Deco.Crystal(g, new PointF(x, -2), hh, hh * 0.38f, 180 + rnd.Next(-12, 12), rnd.Next(3) == 0 ? Theme.Magenta : accent, 60 + rnd.Next(40)); }
                Deco.Cluster(g, new PointF(artW * 0.15f, side.Height + 6), 70, 14, 6, rnd, 70);
                for (int i = 0; i < 6; i++) Deco.Leaf(g, new PointF(rnd.Next(8, artW), rnd.Next(30, side.Height - 20)), 6 + rnd.Next(5), rnd.Next(360), Theme.Autumn[i % Theme.Autumn.Length], 90 + rnd.Next(60));
                for (int i = 0; i < 6; i++) Deco.Sparkle(g, new PointF(rnd.Next(4, artW), rnd.Next(10, side.Height)), 1.5f + rnd.Next(3), i % 2 == 0 ? Theme.Cyan : Theme.Magenta, 120 + rnd.Next(100));
                var fig = YoumuArt.Figure(Math.Min(190, side.Height - 30), true, accent, false, YoumuArt.PoseFor(youmu ?? Mascot.Mood.Normal, title + " " + body));
                if (fig != null) g.DrawImageUnscaled(fig, (artW - fig.Width) / 2 + 6, side.Height - fig.Height + YoumuArt.Pad - 4);
                else
                {
                    Deco.Crystal(g, new PointF(artW / 2f + 6, side.Height - 26), 120, 30, -8, accent, 110);
                    Deco.Crystal(g, new PointF(artW / 2f + 32, side.Height - 22), 76, 22, 16, Theme.Magenta, 90);
                }
                if (youmu == Mascot.Mood.Happy) { Deco.Sparkle(g, new PointF(artW - 10, 30), 4, Theme.Cyan, 230); Deco.Sparkle(g, new PointF(artW - 28, 52), 2.6f, Theme.Magenta, 200); }
                using var lp = new Pen(Theme.A(accent, 50)); g.DrawLine(lp, artW + 10, 24, artW + 10, side.Height - 24);
            };
            Controls.Add(side);
        }
        var head = new Panel { Dock = DockStyle.Top, Height = 44, BackColor = Theme.Surface };
        head.Paint += (_, e) =>
        {
            var g = e.Graphics; Theme.Hq(g); using var f = Theme.Display(14f); Theme.GlowText(g, title, f, accent, new PointF(0, 4), 5);
            Deco.Leaf(g, new PointF(head.Width - 170, 14), 8, 30, Theme.LeafOrange, 150); Deco.Leaf(g, new PointF(head.Width - 196, 26), 6, -40, Theme.LeafRed, 120);
            Deco.Divider(g, 0, head.Width - 10, head.Height - 6, accent);
        };
        var txt = new TextBox { Text = body.Replace("\r\n", "\n").Replace("\n", "\r\n"), Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = rollt ? ScrollBars.Vertical : ScrollBars.None, TabStop = rollt };   // langer Text: mit Tab erreichbar, damit er sich mit Pfeiltasten lesen lässt
        Theme.StyleText(txt, false); txt.ForeColor = Theme.Text; txt.Font = bodyFont;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Surface, Padding = new Padding(0, 6, 0, 0) };
        var by = new NeonButton(yes, true) { Width = Mass.KnopfBreite(yes), Accent = accent, Margin = new Padding(10, 0, 0, 0) };
        by.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        bar.Controls.Add(by);
        // Mit Auswahl ist »Abbrechen« der Standard: Enter bestätigt nie versehentlich (Abbruch, Neustart, Installation, Zurücksetzen).
        // Tab-Reihenfolge wie sichtbar (links »Abbrechen«, rechts die Bestätigung).
        NeonButton bn = null;
        if (no != null) { bn = new NeonButton(no) { Width = Mass.KnopfBreite(no), Margin = new Padding(0), TabIndex = 0 }; bn.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); }; bar.Controls.Add(bn); }
        by.TabIndex = 1;
        var standard = bn ?? by;
        Controls.Add(txt); Controls.Add(bar); Controls.Add(head);
        foreach (Control c in Controls) if (c is Panel { Dock: DockStyle.Left } sp) { Controls.SetChildIndex(sp, Controls.Count - 1); Padding = new Padding(0, 24, 28, 22); }
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };   // Enter löst der fokussierte Knopf aus
        ActiveControl = standard;
        Shown += (_, _) => Win.FokusZeigen(this);
        Text = title; AccessibleName = title; AccessibleRole = AccessibleRole.Dialog; txt.AccessibleName = title;
        Win.Round(this);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics; Theme.Hq(g);
        // Kristallsaum oben (im freien Rand über dem Titel)
        var rnd = new Random(3);
        for (float x = 4; x < Width; x += 12 + rnd.Next(16))
        {
            bool right = x > Width * 0.55f;
            float hh = right ? 8 + rnd.Next(14) : 4 + rnd.Next(7);
            Deco.Crystal(g, new PointF(x, -1), hh, hh * 0.38f, 180 + rnd.Next(-12, 12), rnd.Next(3) == 0 ? Theme.Magenta : Theme.Cyan, right ? 80 + rnd.Next(50) : 50 + rnd.Next(30));
        }
        using var p = new Pen(Theme.A(Theme.Cyan, 90)); g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }
}

/// Maße, die vom Bildschirm und vom Text abhängen: Dialoggröße begrenzen, Knopfbreite aus dem Text. Die Rechnung selbst ist rein (Tests: SkalierungTests).
static class Mass
{
    const int DialogRand = 24;   // so viel Luft bleibt mindestens zwischen Dialog und Rand des Arbeitsbereichs

    /// Wunschgröße, aber nie größer als der Arbeitsbereich abzüglich Rand (Taskleiste ist darin schon abgezogen).
    public static Size Begrenzen(Size wunsch, Rectangle arbeitsbereich) =>
        new(Math.Min(wunsch.Width, Math.Max(1, arbeitsbereich.Width - 2 * DialogRand)), Math.Min(wunsch.Height, Math.Max(1, arbeitsbereich.Height - 2 * DialogRand)));

    /// Breite eines Dialogknopfs: Text plus je 20 px Rand, mindestens 130 px.
    public static int KnopfBreite(int textBreite) => Math.Max(130, textBreite + 40);

    /// Breite aus der Schrift des Knopfs (fett 9,5 pt wie NeonButton).
    public static int KnopfBreite(string text) { using var f = Theme.Ui(9.5f, FontStyle.Bold); return KnopfBreite(TextRenderer.MeasureText(text, f).Width); }

    /// Arbeitsbereich des Bildschirms, auf dem das Elternfenster liegt.
    public static Rectangle Arbeitsbereich(IWin32Window owner) =>
        (owner is { Handle: var h } && h != IntPtr.Zero ? Screen.FromHandle(h) : Screen.PrimaryScreen!).WorkingArea;
}

/// TextRenderer ohne »&«-Kürzel (sonst wird »Speicher & Laufwerke« zu »Speicher_Laufwerke«).
static class Txt
{
    const TextFormatFlags NP = TextFormatFlags.NoPrefix;
    public static void Draw(IDeviceContext g, string s, Font f, Point p, Color c) => TextRenderer.DrawText(g, s, f, p, c, NP);
    public static void Draw(IDeviceContext g, string s, Font f, Rectangle r, Color c) => TextRenderer.DrawText(g, s, f, r, c, NP | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    public static void Draw(IDeviceContext g, string s, Font f, Rectangle r, Color c, TextFormatFlags fl) => TextRenderer.DrawText(g, s, f, r, c, fl | NP);
    public static void Draw(IDeviceContext g, string s, Font f, Point p, Color c, TextFormatFlags fl) => TextRenderer.DrawText(g, s, f, p, c, fl | NP);
}