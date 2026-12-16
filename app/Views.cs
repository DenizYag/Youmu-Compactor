using System.Drawing.Drawing2D;

namespace YoumuCompactor;

abstract class PaintedControl : Control
{
    protected PaintedControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
    }
}

/// Seitenleiste mit Bereichen.
class NavBar : PaintedControl
{
    public record Item(string Key, string Glyph, string Text);
    public readonly List<Item> Items = new();
    public string Selected { get; set; }
    public Dictionary<string, string> Badges = new();
    public string Footer { get; set; } = "";
    public event Action<string> Navigate;
    int hover = -1;
    const int Top0 = 20, ItemH = 46;

    public NavBar() { Dock = DockStyle.Left; Width = 216; BackColor = Theme.Bg; Cursor = Cursors.Hand; }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = (e.Y - Top0) / ItemH; if (e.Y < Top0 || h >= Items.Count) h = -1;
        if (h != hover) { hover = h; Invalidate(); }
    }
    protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); }
    protected override void OnMouseClick(MouseEventArgs e) { if (hover >= 0) Navigate?.Invoke(Items[hover].Key); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Hq(g); g.Clear(Theme.Bg);
        using var gf = Theme.Icon(13f);
        using var tf = Theme.Ui(10f);
        using var tfb = Theme.Ui(10f, FontStyle.Bold);
        using var bf = Theme.Ui(8f, FontStyle.Bold);
        for (int i = 0; i < Items.Count; i++)
        {
            var it = Items[i]; bool sel = it.Key == Selected;
            var r = new RectangleF(12, Top0 + i * ItemH, Width - 24, ItemH - 6);
            if (sel || i == hover)
            {
                using var p = Theme.Round(r, 10);
                using var b = new LinearGradientBrush(r, Theme.A(Theme.Cyan, sel ? 34 : 14), Theme.A(Theme.Magenta, sel ? 14 : 4), 0f);
                g.FillPath(b, p);
                if (sel) Theme.GlowLine(g, new PointF(r.X + 1, r.Y + 10), new PointF(r.X + 1, r.Bottom - 10), Theme.Cyan, 2.5f);
            }
            var col = sel ? Theme.Cyan : i == hover ? Theme.Text : Theme.Mute;
            Txt.Draw(g, it.Glyph, gf, new Rectangle((int)r.X + 14, (int)r.Y, 28, (int)r.Height), col, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
            if (sel) Theme.GlowText(g, it.Text, tfb, Theme.Cyan, new PointF(r.X + 52, r.Y + r.Height / 2 - 9), 4);
            else Txt.Draw(g, it.Text, tf, new Rectangle((int)r.X + 52, (int)r.Y, (int)r.Width - 60, (int)r.Height), col, TextFormatFlags.VerticalCenter);
            if (Badges.TryGetValue(it.Key, out var badge) && !string.IsNullOrEmpty(badge))
            {
                var bs = TextRenderer.MeasureText(badge, bf);
                var br = new RectangleF(r.Right - bs.Width - 18, r.Y + r.Height / 2 - 10, bs.Width + 10, 20);
                using var bp = Theme.Round(br, 10);
                using (var bb = new SolidBrush(Theme.A(Theme.Magenta, 40))) g.FillPath(bb, bp);
                Txt.Draw(g, badge, bf, Rectangle.Round(br), Theme.Magenta, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }
        using var ff = Theme.Ui(8f);
        Txt.Draw(g, Footer, ff, new Rectangle(24, Height - 54, Width - 36, 44), Theme.Dim, TextFormatFlags.WordBreak | TextFormatFlags.Bottom);
        using var lp = new Pen(Theme.Line); g.DrawLine(lp, Width - 1, 0, Width - 1, Height);
    }
}

/// Übersicht: Note, Schweregrade, Bereichs-Kacheln, System.
class OverviewView : PaintedControl
{
    public int Score = -1;
    public string Headline = "", When = "";
    public int[] Counts = new int[4];
    public long Freeable;
    public List<(string Label, string Value, string Sub, Color C)> Summary = new();
    public List<(string Key, string Name, int Score, int Issues)> Cats = new();
    public List<(string Glyph, string Text)> SysInfo = new();
    public List<int> History = new();
    public event Action<string> CategoryClicked;
    public readonly NeonButton BtnScan = new("NEU SCANNEN") { Glyph = "\uE721", Height = 44 };
    public readonly NeonButton BtnFix = new("PROBLEME BEHEBEN", true) { Glyph = "\uE90F", Height = 56 };
    public readonly NeonButton BtnTasks = new("AUFGABEN") { Glyph = "\uE762", Height = 44 };
    public int FixCount;
    readonly List<(RectangleF R, string Key)> hits = new();
    int hoverTile = -1;

    public OverviewView()
    {
        BtnFix.Font = Theme.Ui(11.5f, FontStyle.Bold);
        Controls.Add(BtnFix); Controls.Add(BtnTasks); Controls.Add(BtnScan);
        Resize += (_, _) => { BtnFix.SetBounds(40, 386, 300, 58); BtnTasks.SetBounds(40, 450, 146, 46); BtnScan.SetBounds(194, 450, 146, 46); };
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = hits.FindIndex(x => x.R.Contains(e.Location));
        if (h != hoverTile) { hoverTile = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
    }
    protected override void OnMouseClick(MouseEventArgs e)
    {
        var h = hits.FindIndex(x => x.R.Contains(e.Location));
        if (h >= 0) CategoryClicked?.Invoke(hits[h].Key);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Hq(g); g.Clear(Theme.Bg); hits.Clear();
        // ---- Note
        var col = Score >= 0 ? Theme.ScoreColor(Score) : Theme.Dim;
        var rr = new RectangleF(70, 34, 240, 240);
        using (var bgp = new Pen(Theme.Surface2, 16)) g.DrawEllipse(bgp, rr);
        if (Score >= 0)
        {
            float sweep = 360f * Math.Max(1, Score) / 100f;
            for (int i = 5; i >= 1; i--) { using var gp = new Pen(Theme.A(col, 18), 16 + i * 6) { StartCap = LineCap.Round, EndCap = LineCap.Round }; g.DrawArc(gp, rr, -90, sweep); }
            using var lg = new LinearGradientBrush(rr, col, Theme.Mix(col, Theme.Cyan, 0.45), 45f);
            using var p = new Pen(lg, 16) { StartCap = LineCap.Round, EndCap = LineCap.Round }; g.DrawArc(p, rr, -90, sweep);
        }
        using (var big = Theme.Display(64f))
        {
            var s = Score >= 0 ? Score.ToString() : "–";
            var sz = Theme.Measure(g, s, big);
            Theme.GlowText(g, s, big, col, new PointF(rr.X + rr.Width / 2 - sz.Width / 2, rr.Y + rr.Height / 2 - sz.Height / 2 - 10), 9);
            using var sm = Theme.Ui(8.5f, FontStyle.Bold);
            Txt.Draw(g, "VON 100", sm, new Rectangle((int)rr.X, (int)(rr.Y + rr.Height / 2 + 36), (int)rr.Width, 20), Theme.Mute, TextFormatFlags.HorizontalCenter);
        }
        using (var hf = Theme.Display(15f))
        {
            var hs = Theme.Measure(g, Headline, hf);
            Theme.GlowText(g, Headline, hf, col, new PointF(190 - hs.Width / 2, 300), 5);
        }
        using (var wf = Theme.Ui(9f))
            Txt.Draw(g, When, wf, new Rectangle(40, 336, 300, 40), Theme.Mute, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak);

        // Verlauf
        if (History.Count > 1)
        {
            var hr = new RectangleF(40, 540, 300, 70);
            using var lf = Theme.Ui(8f, FontStyle.Bold);
            Txt.Draw(g, "VERLAUF", lf, new Point((int)hr.X, (int)hr.Y - 4), Theme.Mute);
            var pts = History.Select((v, i) => new PointF(hr.X + i * hr.Width / (History.Count - 1), hr.Bottom - (v - 40) / 60f * (hr.Height - 22))).ToArray();
            for (int i = 3; i >= 1; i--) { using var gp = new Pen(Theme.A(Theme.Cyan, 25), 2 + i * 3) { LineJoin = LineJoin.Round }; g.DrawLines(gp, pts); }
            using (var lp = new Pen(Theme.Cyan, 2) { LineJoin = LineJoin.Round }) g.DrawLines(lp, pts);
            using var nb = new SolidBrush(Theme.Magenta);
            foreach (var p in pts) g.FillEllipse(nb, p.X - 3, p.Y - 3, 6, 6);
            using var vf = Theme.Ui(8f);
            Txt.Draw(g, History[^1].ToString(), vf, new Point((int)pts[^1].X - 8, (int)pts[^1].Y - 20), Theme.Text);
        }

        // ---- rechte Seite
        float x0 = 400, w = Width - x0 - 36;
        if (w < 300) return;
        // Einfache Zusammenfassung: was gefunden wurde, in Worten statt Schweregraden
        int tiles = Summary.Count;
        float tw = tiles > 0 ? (w - 14 * (tiles - 1)) / tiles : w;
        for (int i = 0; i < tiles; i++)
        {
            var (label, value, sub, c) = Summary[i];
            var r = new RectangleF(x0 + i * (tw + 14), 40, tw, 92);
            bool any = value != "0" && value != "–";
            Card(g, r, any ? Theme.A(c, 90) : Theme.Line);
            using var lf = Theme.Ui(8f, FontStyle.Bold);
            Txt.Draw(g, label, lf, new Point((int)r.X + 16, (int)r.Y + 14), Theme.Mute);
            using var vf = Theme.Display(value.Length > 4 ? 19f : 24f);
            if (any) Theme.GlowText(g, value, vf, c, new PointF(r.X + 16, r.Y + 34), 6);
            else Txt.Draw(g, "✓", vf, new Point((int)r.X + 14, (int)r.Y + 34), Theme.Lime);
            using var sf = Theme.Ui(8.5f);
            Txt.Draw(g, sub, sf, new Rectangle((int)r.X + 16, (int)r.Y + 68, (int)r.Width - 24, 18), Theme.Mute, TextFormatFlags.EndEllipsis);
        }
        using (var lf = Theme.Ui(8f, FontStyle.Bold)) Txt.Draw(g, "BEREICHE", lf, new Point((int)x0, 156), Theme.Mute);
        int cols = w > 900 ? 4 : w > 620 ? 3 : 2;
        float cw = (w - 14 * (cols - 1)) / cols, ch = 96;
        for (int i = 0; i < Cats.Count; i++)
        {
            var (key, name, sc, issues) = Cats[i];
            var r = new RectangleF(x0 + (i % cols) * (cw + 14), 180 + (i / cols) * (ch + 14), cw, ch);
            hits.Add((r, key));
            bool hv = hits.Count - 1 == hoverTile;
            var c = Theme.ScoreColor(sc);
            Card(g, r, hv ? Theme.A(Theme.Cyan, 160) : Theme.Line, hv);
            using var nf = Theme.Ui(9.5f, FontStyle.Bold);
            Txt.Draw(g, name, nf, new Rectangle((int)r.X + 16, (int)r.Y + 12, (int)cw - 80, 22), Theme.Text, TextFormatFlags.EndEllipsis);
            using var sf = Theme.Display(22f);
            var ss = Theme.Measure(g, sc.ToString(), sf);
            Theme.GlowText(g, sc.ToString(), sf, c, new PointF(r.Right - 16 - ss.Width, r.Y + 10), 5);
            using var inf = Theme.Ui(8.5f);
            Txt.Draw(g, issues > 0 ? $"{issues} {(issues == 1 ? "Punkt" : "Punkte")}" : "alles in Ordnung", inf, new Point((int)r.X + 16, (int)r.Y + 46), issues > 0 ? Theme.Mute : Theme.Lime);
            Theme.Bar(g, new RectangleF(r.X + 16, r.Bottom - 22, r.Width - 32, 5), sc / 100.0, Theme.Mix(c, Theme.Cyan, 0.3), c, false);
        }

        // System
        float sy = 180 + ((Cats.Count + cols - 1) / Math.Max(1, cols)) * (ch + 14) + 14;
        if (SysInfo.Count > 0 && sy + 60 < Height)
        {
            using var lf = Theme.Ui(8f, FontStyle.Bold);
            Txt.Draw(g, "SYSTEM", lf, new Point((int)x0, (int)sy), Theme.Mute);
            float cx = x0, cy = sy + 24;
            using var gf = Theme.Icon(10f);
            using var tf = Theme.Ui(9f);
            foreach (var (gl, t) in SysInfo)
            {
                var ts = TextRenderer.MeasureText(t, tf);
                var r = new RectangleF(cx, cy, ts.Width + 44, 32);
                if (r.Right > x0 + w) { cx = x0; cy += 40; r = new RectangleF(cx, cy, ts.Width + 44, 32); }
                using var p = Theme.Round(r, 16);
                using (var b = new SolidBrush(Theme.Surface)) g.FillPath(b, p);
                using (var pen = new Pen(Theme.Line)) g.DrawPath(pen, p);
                Txt.Draw(g, gl, gf, new Rectangle((int)r.X + 10, (int)r.Y, 22, (int)r.Height), Theme.Cyan, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
                Txt.Draw(g, t, tf, new Rectangle((int)r.X + 34, (int)r.Y, ts.Width + 6, (int)r.Height), Theme.Text, TextFormatFlags.VerticalCenter);
                cx = r.Right + 10;
            }
        }
    }

    static void Card(Graphics g, RectangleF r, Color border, bool hover = false)
    {
        using var p = Theme.Round(r, 12);
        using (var b = new SolidBrush(hover ? Theme.Surface2 : Theme.Surface)) g.FillPath(b, p);
        using var pen = new Pen(border, 1.2f); g.DrawPath(pen, p);
    }
}

/// Filter-Chips (Bereiche).
class ChipBar : PaintedControl
{
    public List<(string Key, string Text)> Chips = new();
    public string Selected;
    public event Action<string> Changed;
    readonly List<(RectangleF R, string Key)> hits = new();
    int hover = -1;
    public ChipBar() { Height = 44; Dock = DockStyle.Top; }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = hits.FindIndex(x => x.R.Contains(e.Location));
        if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
    }
    protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); }
    protected override void OnMouseClick(MouseEventArgs e)
    {
        var h = hits.FindIndex(x => x.R.Contains(e.Location));
        if (h >= 0) { Selected = hits[h].Key; Invalidate(); Changed?.Invoke(Selected); }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Hq(g); g.Clear(Theme.Bg); hits.Clear();
        using var f = Theme.Ui(9f, FontStyle.Bold);
        float x = 0;
        foreach (var (key, text) in Chips)
        {
            var ts = TextRenderer.MeasureText(text, f);
            var r = new RectangleF(x + 1, 6, ts.Width + 24, 30);
            if (r.Right > Width) break;
            bool sel = key == Selected, hv = hits.Count == hover;
            using var p = Theme.Round(r, 15);
            using (var b = new SolidBrush(sel ? Theme.A(Theme.Cyan, 36) : hv ? Theme.Hover : Theme.Surface)) g.FillPath(b, p);
            using (var pen = new Pen(sel ? Theme.Cyan : Theme.Line, sel ? 1.3f : 1f)) g.DrawPath(pen, p);
            Txt.Draw(g, text, f, Rectangle.Round(r), sel ? Theme.Cyan : Theme.Mute, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            hits.Add((r, key));
            x = r.Right + 8;
        }
    }
}

/// Kopf des Detailbereichs: Stufe, Titel (Neon), Empfehlung.
class DetailHeader : PaintedControl
{
    public string Sev, Title, Rec;
    public DetailHeader() { Dock = DockStyle.Top; Height = 92; }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Hq(g); g.Clear(Theme.Bg);
        if (string.IsNullOrEmpty(Title))
        {
            using var ef = Theme.Ui(10f);
            Txt.Draw(g, "Punkt auswählen", ef, new Point(2, 14), Theme.Dim);
            return;
        }
        var c = Theme.Sev.GetValueOrDefault(Sev ?? "info", Theme.Mute);
        using var sf = Theme.Ui(7.5f, FontStyle.Bold);
        var sn = Theme.SevName.GetValueOrDefault(Sev ?? "", "");
        var ss = TextRenderer.MeasureText(sn, sf);
        var br = new RectangleF(1, 8, ss.Width + 12, 20);
        using (var bp = Theme.Round(br, 10)) { using var bb = new SolidBrush(Theme.A(c, 36)); g.FillPath(bb, bp); using var pen = new Pen(Theme.A(c, 170)); g.DrawPath(pen, bp); }
        Txt.Draw(g, sn, sf, Rectangle.Round(br), c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        using var tf = Theme.Display(13.5f);
        var t = Title.Length > 110 ? Title[..110] + "…" : Title;
        Theme.GlowText(g, t, tf, Sev == "ok" || Sev == "info" ? Theme.Text : c, new PointF(br.Right + 12, 7), 4);
        if (!string.IsNullOrEmpty(Rec))
        {
            using var gf = Theme.Icon(11f);
            Txt.Draw(g, "", gf, new Point(0, 44), Theme.Amber);
            using var rf = Theme.Ui(9.5f);
            Txt.Draw(g, Rec, rf, new Rectangle(24, 42, Width - 28, Height - 44), Theme.Text, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        }
    }
}

/// Kurzer Hinweis unten rechts, verschwindet von selbst.
class Toast : PaintedControl
{
    readonly System.Windows.Forms.Timer t = new() { Interval = 4500 };
    string msg; Color accent = Theme.Cyan;
    public Toast() { Visible = false; Height = 52; t.Tick += (_, _) => { t.Stop(); Visible = false; }; }
    public void Show(string text, Color? c = null)
    {
        msg = text; accent = c ?? Theme.Cyan;
        using var f = Theme.Ui(10f, FontStyle.Bold);
        Width = Math.Min(620, TextRenderer.MeasureText(text, f).Width + 70);
        if (Parent != null) Location = new Point(Parent.Width - Width - 28, Parent.Height - Height - 24);
        Visible = true; BringToFront(); Invalidate(); t.Stop(); t.Start();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Hq(g); g.Clear(Parent?.BackColor ?? Theme.Bg);
        var r = new RectangleF(2, 2, Width - 5, Height - 5);
        using var p = Theme.Round(r, 12);
        using (var b = new SolidBrush(Theme.Surface2)) g.FillPath(b, p);
        using (var pen = new Pen(Theme.A(accent, 200), 1.3f)) g.DrawPath(pen, p);
        using (var db = new SolidBrush(accent)) g.FillEllipse(db, 20, Height / 2f - 5, 9, 9);
        using var f = Theme.Ui(10f, FontStyle.Bold);
        Txt.Draw(g, msg, f, new Rectangle(40, 0, Width - 50, Height - 2), Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}

/// Dunkles Kontextmenü.
class DarkMenuRenderer : ToolStripProfessionalRenderer
{
    public DarkMenuRenderer() : base(new Colors()) { RoundedEdges = false; }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = e.Item.Selected ? Theme.Cyan : Theme.Text; base.OnRenderItemText(e); }
    class Colors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Theme.Surface2;
        public override Color MenuItemSelected => Theme.Hover;
        public override Color MenuItemBorder => Theme.A(Theme.Cyan, 120);
        public override Color MenuBorder => Theme.Line;
        public override Color ImageMarginGradientBegin => Theme.Surface2;
        public override Color ImageMarginGradientMiddle => Theme.Surface2;
        public override Color ImageMarginGradientEnd => Theme.Surface2;
        public override Color SeparatorDark => Theme.Line;
    }
}
