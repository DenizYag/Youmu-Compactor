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
class NavBar : PaintedControl, Deco.IBackdrop
{
    public int Style => Deco.SideStyle;
    public record Item(string Key, string Glyph, string Text);
    public readonly List<Item> Items = new();
    public string Selected { get; set; }
    public Dictionary<string, string> Badges = new();
    public event Action<string> Navigate;
    int hover = -1, fokus = -1;   // fokus: Eintrag, den die Tastatur ansteuert
    Keys tasteGedrueckt;
    const int Top0 = 20, ItemH = 46;

    public NavBar()
    {
        Dock = DockStyle.Left; Width = 216; BackColor = Theme.Bg; Cursor = Cursors.Hand;
        TabStop = true; AccessibleName = "Bereiche"; AccessibleRole = AccessibleRole.List;
        ControlAdded += (_, e) => e.Control.TabStop = false;   // das Maskottchen ist nur Schmuck, kein Tab-Halt
    }

    Rectangle ItemRect(int i) => new(12, Top0 + i * ItemH, Width - 24, ItemH - 6);

    // ---- Tastatur: Tab erreicht die Liste, Pfeiltasten/Pos1/Ende wählen, Enter/Leertaste öffnen den Bereich
    protected override bool IsInputKey(Keys k) => k is Keys.Up or Keys.Down or Keys.Home or Keys.End || base.IsInputKey(k);
    protected override void OnGotFocus(EventArgs e) { fokus = Math.Max(0, Items.FindIndex(i => i.Key == Selected)); Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { tasteGedrueckt = Keys.None; Invalidate(); base.OnLostFocus(e); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        int n = Items.Count, neu = fokus;
        if (e.KeyCode == Keys.Down) neu = Math.Min(n - 1, fokus + 1);
        else if (e.KeyCode == Keys.Up) neu = Math.Max(0, fokus - 1);
        else if (e.KeyCode == Keys.Home) neu = 0;
        else if (e.KeyCode == Keys.End) neu = n - 1;
        else if (e.KeyCode is Keys.Enter or Keys.Space) { tasteGedrueckt = e.KeyCode; e.Handled = e.SuppressKeyPress = true; }
        if (neu != fokus) { fokus = neu; e.Handled = true; Invalidate(); }
        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.KeyCode == tasteGedrueckt && tasteGedrueckt != Keys.None && fokus >= 0 && fokus < Items.Count)
        {
            tasteGedrueckt = Keys.None; e.Handled = true;
            Navigate?.Invoke(Items[fokus].Key);
        }
        base.OnKeyUp(e);
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ZeichenTeile(this, () =>
        Items.Select((it, i) =>
        {
            var plakette = Badges.TryGetValue(it.Key, out var b) && !string.IsNullOrEmpty(b) ? ", " + b : "";
            var zustand = AccessibleStates.Focusable | AccessibleStates.Selectable | (it.Key == Selected ? AccessibleStates.Selected : 0);
            return new ZeichenTeile.Teil(it.Text + plakette, AccessibleRole.ListItem, ItemRect(i), zustand, () => Navigate?.Invoke(it.Key));
        }).ToList());

    /// Maskottchen unten bekommt nur den Platz unter den Menüpunkten (überdeckt sonst »Protokoll«).
    protected override void OnResize(EventArgs e)
    {
        foreach (Control c in Controls) if (c is Mascot m) m.Height = Math.Clamp(Height - (Top0 + Items.Count * ItemH + 20), 0, 380);
        base.OnResize(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = (e.Y - Top0) / ItemH; if (e.Y < Top0 || h >= Items.Count) h = -1;
        if (h != hover) { hover = h; Invalidate(); }
    }
    protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); }
    protected override void OnMouseClick(MouseEventArgs e) { if (hover >= 0) Navigate?.Invoke(Items[hover].Key); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Hq(g); Deco.Backdrop(g, this);
        using var gf = Theme.Icon(13f);
        using var tf = Theme.Ui(10f);
        using var tfb = Theme.Ui(10f, FontStyle.Bold);
        using var bf = Theme.Ui(9f, FontStyle.Bold);
        for (int i = 0; i < Items.Count; i++)
        {
            var it = Items[i]; bool sel = it.Key == Selected;
            var r = new RectangleF(12, Top0 + i * ItemH, Width - 24, ItemH - 6);
            bool tastaturFokus = Focused && ShowFocusCues && i == fokus;
            bool hv = i == hover || tastaturFokus;   // Tastaturfokus zeigt wie Hover, dazu der Rahmen
            if (sel || hv)
            {
                using var p = Theme.Round(r, 10);
                using (var gb = new SolidBrush(Theme.A(Theme.Bg, 150))) g.FillPath(gb, p);
                using var b = new LinearGradientBrush(RectangleF.Inflate(r, 2, 0), Theme.A(Theme.Cyan, sel ? 34 : 14), Theme.A(Theme.Magenta, sel ? 14 : 4), 0f);
                g.FillPath(b, p);
                if (sel) Theme.GlowLine(g, new PointF(r.X + 1, r.Y + 10), new PointF(r.X + 1, r.Bottom - 10), Theme.Cyan, 2.5f);
            }
            var col = sel ? Theme.Cyan : hv ? Theme.Text : Theme.Mute;
            if (tastaturFokus) Theme.FocusRing(g, r, 10);
            Txt.Draw(g, it.Glyph, gf, new Rectangle((int)r.X + 14, (int)r.Y, 28, (int)r.Height), col, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
            if (sel) { Theme.GlowText(g, it.Text, tfb, Theme.Cyan, new PointF(r.X + 52, r.Y + r.Height / 2 - 9), 4); Deco.Crystal(g, new PointF(r.Right - 12, r.Bottom - 6), 14, 6, 18, Theme.Cyan, 150); Deco.Crystal(g, new PointF(r.Right - 18, r.Bottom - 5), 9, 4.5f, -16, Theme.Magenta, 130); }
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
        Deco.Divider(g, 20, Width - 20, Top0 + Items.Count * ItemH + 8, Theme.Cyan);
        using var lp = new Pen(Theme.Line); g.DrawLine(lp, Width - 1, 0, Width - 1, Height);
    }
}

/// Übersicht: Note, Schweregrade, Bereichs-Kacheln, System.
class OverviewView : PaintedControl, Deco.IBackdrop
{
    public int Score = -1;
    public string Headline = "", When = "";
    public List<(string Label, string Value, string Sub, Color C)> Summary = new();
    public List<(string Key, string Name, int Score, int Issues)> Cats = new();
    public List<(string Glyph, string Text)> SysInfo = new();
    public List<int> History = new();
    public event Action<string> CategoryClicked;
    public readonly NeonButton BtnScan = new("VOLLSTÄNDIGER SCAN") { Glyph = "\uE721", Height = 44 };
    public readonly NeonButton BtnFix = new("PROBLEME BEHEBEN", true) { Glyph = "\uE90F", Height = 56 };
    public readonly NeonButton BtnTasks = new("AUFGABEN") { Glyph = "\uE762", Height = 44 };
    public readonly NeonButton BtnAdmin = new("ALS ADMIN NEU STARTEN") { Glyph = "\uE7EF", Height = 40 };
    readonly List<(RectangleF R, string Key)> hits = new();
    int hoverTile = -1, fokusTile = -1, tileSpalten = 1;   // fokusTile: Kachel, die die Tastatur ansteuert
    Keys tasteGedrueckt;

    public OverviewView()
    {
        AccessibleName = "Übersicht"; AccessibleRole = AccessibleRole.Grouping; TabStop = false;
        BtnFix.Font = Theme.Ui(11.5f, FontStyle.Bold);
        Controls.Add(BtnFix); Controls.Add(BtnTasks); Controls.Add(BtnScan);
        BtnAdmin.Visible = !Program.IsAdmin;
        Controls.Add(BtnAdmin);
        Resize += (_, _) => { BtnFix.SetBounds(40, 386, 300, 58); BtnTasks.SetBounds(40, 450, 110, 46); BtnScan.SetBounds(156, 450, 184, 46); BtnAdmin.SetBounds(40, 556, 300, 40); };
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = hits.FindIndex(x => x.R.Contains(e.Location));
        if (h != hoverTile)
        {
            // nur die beiden betroffenen Kacheln neu zeichnen (nicht den ganzen Score-Ring mit Glow)
            if (hoverTile >= 0 && hoverTile < hits.Count) Invalidate(Rectangle.Inflate(Rectangle.Ceiling(hits[hoverTile].R), 6, 6));
            if (h >= 0) Invalidate(Rectangle.Inflate(Rectangle.Ceiling(hits[h].R), 6, 6));
            hoverTile = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
        }
    }
    protected override void OnMouseClick(MouseEventArgs e)
    {
        var h = hits.FindIndex(x => x.R.Contains(e.Location));
        if (h >= 0) CategoryClicked?.Invoke(hits[h].Key);
    }

    // ---- Tastatur: Bereichs-Kacheln mit Pfeiltasten wählen, Enter/Leertaste öffnen sie (wie ein Klick)
    protected override bool IsInputKey(Keys k) => k is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Home or Keys.End || base.IsInputKey(k);
    protected override void OnGotFocus(EventArgs e) { if (fokusTile < 0 || fokusTile >= hits.Count) fokusTile = 0; Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { tasteGedrueckt = Keys.None; Invalidate(); base.OnLostFocus(e); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        int n = hits.Count, neu = fokusTile;
        if (n > 0)
        {
            if (e.KeyCode == Keys.Right) neu = Math.Min(n - 1, fokusTile + 1);
            else if (e.KeyCode == Keys.Left) neu = Math.Max(0, fokusTile - 1);
            else if (e.KeyCode == Keys.Down) neu = Math.Min(n - 1, fokusTile + tileSpalten);
            else if (e.KeyCode == Keys.Up) neu = Math.Max(0, fokusTile - tileSpalten);
            else if (e.KeyCode == Keys.Home) neu = 0;
            else if (e.KeyCode == Keys.End) neu = n - 1;
            else if (e.KeyCode is Keys.Enter or Keys.Space) { tasteGedrueckt = e.KeyCode; e.Handled = e.SuppressKeyPress = true; }
        }
        if (neu != fokusTile) { fokusTile = neu; e.Handled = true; Invalidate(); }
        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.KeyCode == tasteGedrueckt && tasteGedrueckt != Keys.None && fokusTile >= 0 && fokusTile < hits.Count)
        {
            tasteGedrueckt = Keys.None; e.Handled = true;
            CategoryClicked?.Invoke(hits[fokusTile].Key);
        }
        base.OnKeyUp(e);
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ZeichenTeile(this, () =>
        hits.Select((h, i) => i < Cats.Count
            ? new ZeichenTeile.Teil($"{Cats[i].Name}, Note {Cats[i].Score} von 100, {(Cats[i].Issues > 0 ? Cats[i].Issues + " Punkte" : "alles in Ordnung")}", AccessibleRole.PushButton, Rectangle.Round(h.R), AccessibleStates.Focusable, () => CategoryClicked?.Invoke(h.Key))
            : null).Where(t => t != null).ToList());

    protected override void OnPaint(PaintEventArgs e)
    {
        // Kacheln gibt es erst nach dem ersten Scan; ohne sie ist die Fläche kein Tab-Halt
        TabStop = Score >= 0 && Cats.Count > 0;
        var g = e.Graphics; Theme.Hq(g); Deco.Backdrop(g, this); hits.Clear();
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
            using var sm = Theme.Ui(9f, FontStyle.Bold);
            Txt.Draw(g, "VON 100", sm, new Rectangle((int)rr.X, (int)(rr.Y + rr.Height / 2 + 36), (int)rr.Width, 20), Theme.Mute, TextFormatFlags.HorizontalCenter);
        }
        using (var hf = Theme.Display(15f))
        {
            var hs = Theme.Measure(g, Headline, hf);
            Theme.GlowText(g, Headline, hf, col, new PointF(190 - hs.Width / 2, 300), 5);
        }
        using (var wf = Theme.Ui(9f))
            Txt.Draw(g, When, wf, new Rectangle(40, 336, 300, 40), Theme.Mute, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak);
        Deco.Divider(g, 40, 340, 376, Theme.Cyan);
        // Kristall-Funkeln am Ring
        Deco.Sparkle(g, new PointF(rr.Right + 4, rr.Y + 28), 4f, Theme.Magenta, 170);
        Deco.Sparkle(g, new PointF(rr.X - 2, rr.Bottom - 30), 3f, Theme.Silver, 150);

        // Ohne Adminrechte: sagen, was fehlt (Knopf darunter startet neu mit Adminrechten)
        if (!Program.IsAdmin)
            using (var af = Theme.Ui(9f))
                Txt.Draw(g, "Ohne Adminrechte fehlen einige Prüfungen, und vieles lässt sich nicht reparieren.", af, new Rectangle(40, 508, 300, 40), Theme.Amber, TextFormatFlags.WordBreak);

        // Verlauf
        if (History.Count > 1)
        {
            var hr = new RectangleF(40, Program.IsAdmin ? 540 : 630, 300, 70);
            using var lf = Theme.Ui(9f, FontStyle.Bold);
            Txt.Draw(g, "VERLAUF", lf, new Point((int)hr.X, (int)hr.Y - 4), Theme.Mute);
            var pts = History.Select((v, i) => new PointF(hr.X + i * hr.Width / (History.Count - 1), hr.Bottom - (v - 40) / 60f * (hr.Height - 22))).ToArray();
            for (int i = 3; i >= 1; i--) { using var gp = new Pen(Theme.A(Theme.Cyan, 25), 2 + i * 3) { LineJoin = LineJoin.Round }; g.DrawLines(gp, pts); }
            using (var lp = new Pen(Theme.Cyan, 2) { LineJoin = LineJoin.Round }) g.DrawLines(lp, pts);
            using var nb = new SolidBrush(Theme.Magenta);
            foreach (var p in pts) g.FillEllipse(nb, p.X - 3, p.Y - 3, 6, 6);
            using var vf = Theme.Ui(9f);
            Txt.Draw(g, History[^1].ToString(), vf, new Point((int)pts[^1].X - 8, (int)pts[^1].Y - 20), Theme.Text);
        }

        // ---- rechte Seite
        float x0 = 400, w = Width - x0 - 36;
        if (w < 300) return;
        if (Score < 0)
        {
            EmptyState.Scene(g, new Rectangle((int)x0, 0, (int)w, Height), "WILLKOMMEN",
                "Hi, ich bin Youmu! Starte links den Scan – ich bewerte deinen PC und ändere erst etwas, wenn du zustimmst.", Mascot.Mood.Happy);
            return;
        }
        // Youmu-Schatten liegen im gecachten Seitenhintergrund (Deco.Paint)
        // Einfache Zusammenfassung: was gefunden wurde, in Worten statt Schweregraden
        int tiles = Summary.Count;
        float tw = tiles > 0 ? (w - 14 * (tiles - 1)) / tiles : w;
        for (int i = 0; i < tiles; i++)
        {
            var (label, value, sub, c) = Summary[i];
            var r = new RectangleF(x0 + i * (tw + 14), 34, tw, 108);
            bool any = value != "0" && value != "–";
            Card(g, r, any ? Theme.A(c, 90) : Theme.Line);
            using var lf = Theme.Ui(9f, FontStyle.Bold);
            Txt.Draw(g, label, lf, new Point((int)r.X + 16, (int)r.Y + 13), Theme.Mute);
            using var vf = Theme.Display(value.Length > 4 ? 19f : 24f);
            if (any) Theme.GlowText(g, value, vf, c, new PointF(r.X + 18, r.Y + 33), 6);
            else Txt.Draw(g, "✓", vf, new Point((int)r.X + 15, (int)r.Y + 33), Theme.Lime);
            using var sf = Theme.Ui(9f);
            Txt.Draw(g, sub, sf, new Rectangle((int)r.X + 16, (int)r.Y + 80, (int)r.Width - 24, 18), Theme.Mute, TextFormatFlags.EndEllipsis);
        }
        using (var lf = Theme.Ui(9f, FontStyle.Bold)) Txt.Draw(g, "BEREICHE", lf, new Point((int)x0, 152), Theme.Mute);
        Deco.Divider(g, x0 + 90, x0 + w, 160, Theme.Silver);
        int cols = w > 900 ? 4 : w > 620 ? 3 : 2; tileSpalten = cols;
        float cw = (w - 14 * (cols - 1)) / cols, ch = 96;
        for (int i = 0; i < Cats.Count; i++)
        {
            var (key, name, sc, issues) = Cats[i];
            var r = new RectangleF(x0 + (i % cols) * (cw + 14), 180 + (i / cols) * (ch + 14), cw, ch);
            hits.Add((r, key));
            bool tastaturFokus = Focused && ShowFocusCues && hits.Count - 1 == fokusTile;
            bool hv = hits.Count - 1 == hoverTile || tastaturFokus;   // Tastaturfokus zeigt wie Hover, dazu der Rahmen
            var c = Theme.ScoreColor(sc);
            Card(g, r, hv ? Theme.A(Theme.Cyan, 160) : Theme.Line, hv);
            if (tastaturFokus) Theme.FocusRing(g, r, 12);
            using var nf = Theme.Ui(9.5f, FontStyle.Bold);
            Txt.Draw(g, name, nf, new Rectangle((int)r.X + 16, (int)r.Y + 12, (int)cw - 80, 22), Theme.Text, TextFormatFlags.EndEllipsis);
            using var sf = Theme.Display(22f);
            var ss = Theme.Measure(g, sc.ToString(), sf);
            Theme.GlowText(g, sc.ToString(), sf, c, new PointF(r.Right - 16 - ss.Width, r.Y + 10), 5);
            using var inf = Theme.Ui(9f);
            Txt.Draw(g, issues > 0 ? $"{issues} {(issues == 1 ? "Punkt" : "Punkte")}" : "alles in Ordnung", inf, new Point((int)r.X + 16, (int)r.Y + 46), issues > 0 ? Theme.Mute : Theme.Lime);
            Theme.Bar(g, new RectangleF(r.X + 16, r.Bottom - 22, r.Width - 32, 5), sc / 100.0, Theme.Mix(c, Theme.Cyan, 0.3), c, false);
        }

        // System
        float sy = 180 + ((Cats.Count + cols - 1) / Math.Max(1, cols)) * (ch + 14) + 14;
        if (SysInfo.Count > 0 && sy + 60 < Height)
        {
            using var lf = Theme.Ui(9f, FontStyle.Bold);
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

    static void Card(Graphics g, RectangleF r, Color border, bool hover = false) => Theme.Glass(g, r, 12, border == Theme.Line ? Theme.Mute : Color.FromArgb(255, border), hover);

}

/// Kurzer Hinweis unten rechts, verschwindet von selbst.
class Toast : PaintedControl
{
    readonly System.Windows.Forms.Timer t = new() { Interval = 4500 };
    string msg; Color accent = Theme.Cyan;
    public Toast() { Visible = false; Height = 52; TabStop = false; AccessibleRole = AccessibleRole.Alert; t.Tick += (_, _) => { t.Stop(); Visible = false; }; }
    public void Show(string text, Color? c = null)
    {
        msg = text; accent = c ?? Theme.Cyan; AccessibleName = text;
        using var f = Theme.Ui(10f, FontStyle.Bold);
        Width = Math.Min(620, TextRenderer.MeasureText(text, f).Width + 70);
        if (Parent != null) Location = new Point(Parent.Width - Width - 28, Parent.Height - Height - 24);
        Visible = true; BringToFront(); Invalidate(); t.Stop(); t.Start();
        AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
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

/// Bericht nach dem Umsetzen (Stil wie NeonDialog): Fehler mit Grund und »Lösung suchen«, Umzüge mit Von/Nach,
/// Punkte, die auf einen Neustart warten, Übersprungenes und ein Hinweis zu Updates.
class ReportDialog : Form
{
    // Reihenfolge der Abschnitte im Bericht; »warn« = Hinweis ohne eigenen Schritt (Wiederherstellungspunkt fehlgeschlagen)
    static readonly string[] Abschnitte = { "warn", "err", "timeout", "move", "reboot", "skip", "open" };

    static readonly Dictionary<string, (string Head, Color C)> Sec = new()
    {
        ["warn"] = ("HINWEIS", Theme.Amber), ["err"] =("NICHT GEKLAPPT", Theme.Red), ["timeout"] = ("ZEITLIMIT ERREICHT", Theme.Orange), ["skip"] = ("ÜBERSPRUNGEN", Theme.Mute),
        ["reboot"] = ("WARTET AUF NEUSTART", Theme.Violet), ["move"] = ("VERSCHOBEN", Theme.Cyan), ["open"] = ("NICHT MEHR DRANGEKOMMEN", Theme.Dim),
    };

    static string Group(FixOutcome o) => o.State == "ok" && o.From.Length > 0 && o.To.Length > 0 ? "move" : o.State;

    public const string PunktId = "restore-point";

    /// Eigene Zeile für den Bericht, wenn der Wiederherstellungspunkt vor dem Umsetzen fehlschlug (ok = false); sonst null.
    /// War »Wiederherstellungspunkt erstellen« selbst ein gewählter Schritt, steht sein Ergebnis schon in der Liste.
    public static FixOutcome PunktZeile(FixResult punkt, IEnumerable<string> schritte)
    {
        if (punkt == null || schritte.Contains(PunktId)) return null;
        if (punkt.Ok) return punkt.Hinweis.Length == 0 ? null : new FixOutcome { Id = PunktId, Title = "Kein neuer Wiederherstellungspunkt", State = "warn", Msg = punkt.Hinweis };
        var grund = punkt.Msg.Length > 0 ? punkt.Msg : "Es wurde kein Wiederherstellungspunkt erstellt.";
        return new FixOutcome
        {
            Id = PunktId, Title = "Kein Wiederherstellungspunkt", State = "warn",
            Msg = grund + "\nWas tun: Unter »Rückgängig« steht, was sich zurücksetzen lässt. Einen Wiederherstellungspunkt kannst du in Windows selbst anlegen."
        };
    }

    /// Zusammenfassung als Klartext (für reports\umsetzen-*.txt).
    public static string BerichtText(List<FixOutcome> outs, bool complete)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"Youmu Compactor – Umsetzen am {DateTime.Now:dd.MM.yyyy HH:mm}");
        sb.AppendLine(Summary(outs, complete)).AppendLine();
        foreach (var key in Abschnitte)
        {
            var items = outs.Where(o => Group(o) == key).ToList();
            if (items.Count == 0) continue;
            sb.AppendLine($"== {Sec[key].Head} ({items.Count}) ==");
            foreach (var o in items)
            {
                sb.AppendLine("- " + o.Title);
                if (key == "move") sb.AppendLine($"    von: {o.From}").AppendLine($"    nach: {o.To}");
                if (o.Msg.Length > 0) sb.AppendLine("    " + o.Msg.Replace("\n", " "));
                if (o.Url.Length > 0 && key is "err" or "timeout") sb.AppendLine("    Lösung suchen: " + o.Url);
            }
            sb.AppendLine();
        }
        var ok = outs.Where(o => Group(o) == "ok").ToList();
        if (ok.Count > 0)
        {
            sb.AppendLine($"== ERLEDIGT ({ok.Count}) ==");
            foreach (var o in ok) sb.AppendLine("- " + o.Title + (o.Msg.Length > 0 ? " – " + o.Msg.Replace("\n", " ") : ""));
            sb.AppendLine();
        }
        if (outs.Any(IsUpdate)) sb.AppendLine("Hinweis zu Updates: " + TaskList.UpdateNote);
        return sb.ToString();
    }

    static bool IsUpdate(FixOutcome o) => o.Id.StartsWith("winget");

    static string Summary(List<FixOutcome> outs, bool complete)
    {
        int ok = outs.Count(o => o.State is "ok" or "reboot"), bad = outs.Count(o => o.State is "err" or "timeout"), skip = outs.Count(o => o.State == "skip"), boot = outs.Count(o => o.State == "reboot");
        var s = $"{ok} von {outs.Count(o => o.State != "warn")} erledigt";
        if (boot > 0) s += $" ({boot} {(boot == 1 ? "wirkt" : "wirken")} erst nach einem Neustart)";
        if (bad > 0) s += $", {bad} nicht geklappt";
        if (skip > 0) s += $", {skip} übersprungen";
        s += ".";
        if (!complete) s += " Der Vorgang wurde vorzeitig beendet – Details im Protokoll.";
        return s;
    }

    /// Zeigt den Bericht; true = »Neu scannen«.
    public static bool Show(IWin32Window owner, List<FixOutcome> outs, bool complete, string file)
    {
        using var d = new ReportDialog(outs, complete, file, Mass.Arbeitsbereich(owner));
        return d.ShowDialog(owner) == DialogResult.OK;
    }

    readonly FlowLayoutPanel list = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Theme.Surface };

    ReportDialog(List<FixOutcome> outs, bool complete, string file, Rectangle arbeitsbereich)
    {
        bool bad = outs.Any(o => o.State is "err" or "timeout" or "warn") || !complete;
        var accent = bad ? Theme.Amber : Theme.Lime;
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
        BackColor = Theme.Surface; ForeColor = Theme.Text; Font = Theme.Ui(10f); KeyPreview = true;
        Padding = new Padding(28, 22, 28, 18);
        Size = Mass.Begrenzen(new Size(820, 640), arbeitsbereich);   // Ergebnisliste rollt selbst

        var head = new Panel { Dock = DockStyle.Top, Height = 82, BackColor = Theme.Surface };
        var summary = Summary(outs, complete);
        head.Paint += (_, e) =>
        {
            var g = e.Graphics; Theme.Hq(g);
            using var f = Theme.Display(14f); Theme.GlowText(g, "FERTIG – DEIN BERICHT", f, accent, new PointF(0, 4), 5);
            using var sf = Theme.Ui(9.5f);
            Txt.Draw(g, summary, sf, new Rectangle(2, 36, head.Width - 4, 36), Theme.Text, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
            Deco.Leaf(g, new PointF(head.Width - 40, 14), 8, 30, Theme.LeafOrange, 150);
            Deco.Divider(g, 0, head.Width - 10, head.Height - 6, accent);
        };

        int W() => Math.Max(300, list.ClientSize.Width - 24);
        void Add(Control c) { c.Margin = new Padding(0, 0, 0, 2); list.Controls.Add(c); }
        Label L(string text, Font f, Color c, int top = 0) => new() { Text = text, Font = f, ForeColor = c, AutoSize = true, MaximumSize = new Size(W(), 0), Padding = new Padding(0, top, 0, 0), BackColor = Theme.Surface, UseMnemonic = false };
        var headF = Theme.Ui(9f, FontStyle.Bold); var titF = Theme.Ui(10f, FontStyle.Bold); var msgF = Theme.Ui(9f);

        Load += (_, _) =>
        {
            foreach (var key in Abschnitte)
            {
                var items = outs.Where(o => Group(o) == key).ToList();
                if (items.Count == 0) continue;
                var (h, c) = Sec[key];
                Add(L($"{h}  ·  {items.Count}", headF, c, 12));
                foreach (var o in items)
                {
                    Add(L(o.Title, titF, Theme.Text, 4));
                    if (key == "move") Add(L($"von  {o.From}\nnach  {o.To}", msgF, Theme.Cyan));
                    var msg = o.Msg.Length > 0 ? o.Msg : key switch { "skip" => "Übersprungen.", "reboot" => "Erledigt – wirkt nach dem nächsten Neustart.", "open" => "Wurde wegen des Abbruchs nicht mehr ausgeführt.", _ => "" };
                    if (msg.Length > 0) Add(L(msg, msgF, key is "err" or "timeout" or "warn" ? Theme.A(Theme.Amber, 230) : Theme.Mute));
                    if (o.Url.Length > 0 && key is "err" or "timeout")
                    {
                        var url = o.Url;
                        var link = new LinkLabel { Text = "Lösung suchen (Websuche nach dem Hersteller-Update)", Font = msgF, AutoSize = true, LinkColor = Theme.Cyan, ActiveLinkColor = Theme.Magenta, VisitedLinkColor = Theme.Violet, BackColor = Theme.Surface, Padding = new Padding(0, 2, 0, 4) };
                        link.LinkClicked += (_, _) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception ex) { Protokoll.Fehler("Bericht: Link öffnen", ex); } };
                        Add(link);
                    }
                }
            }
            var ok = outs.Where(o => Group(o) == "ok").ToList();
            if (ok.Count > 0)
            {
                Add(L($"ERLEDIGT  ·  {ok.Count}", headF, Theme.Lime, 12));
                Add(L(string.Join("\n", ok.Take(40).Select(o => "✓  " + o.Title)) + (ok.Count > 40 ? $"\n… und {ok.Count - 40} weitere (siehe Textbericht)" : ""), msgF, Theme.Mute));
            }
            if (outs.Any(IsUpdate)) { Add(L("GUT ZU WISSEN", headF, Theme.Cyan, 12)); Add(L(TaskList.UpdateNote, msgF, Theme.Text)); }
            if (file.Length > 0) Add(L("Bericht gespeichert: " + Path.GetFileName(file) + " (im Ordner »reports«)", msgF, Theme.Dim, 12));
        };

        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 50, FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Surface, Padding = new Padding(0, 8, 0, 0) };
        var yes = new NeonButton("Neu scannen", true) { Width = 160, Accent = accent, Margin = new Padding(10, 0, 0, 0) };
        var no = new NeonButton("Später") { Width = 120, Margin = new Padding(0) };
        yes.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        no.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        bar.Controls.Add(yes); bar.Controls.Add(no);
        if (file.Length > 0)
        {
            var open = new NeonButton("Textbericht öffnen") { Width = 180, Margin = new Padding(0, 0, 10, 0) };
            open.Click += (_, _) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file) { UseShellExecute = true }); } catch (Exception ex) { Protokoll.Fehler("Bericht: Textbericht öffnen", ex); } };
            bar.Controls.Add(open);
            open.TabIndex = 0;
        }
        // Tab-Reihenfolge wie sichtbar (links nach rechts): Textbericht, Später, Neu scannen
        no.TabIndex = 1; yes.TabIndex = 2;
        Controls.Add(list); Controls.Add(bar); Controls.Add(head);
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
        Shown += (_, _) => { yes.Focus(); Win.FokusZeigen(this); };
        base.Text = "Dein Bericht"; AccessibleName = "Dein Bericht"; AccessibleRole = AccessibleRole.Dialog; list.AccessibleName = "Ergebnisse";
        Win.Round(this);
    }

    /// Pfeiltasten, Bild auf/ab, Pos1/Ende blättern die Ergebnisliste (die Knöpfe brauchen diese Tasten nicht).
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        int y = -list.AutoScrollPosition.Y, seite = Math.Max(40, list.ClientSize.Height - 40);
        int? neu = keyData switch
        {
            Keys.Up => y - 40, Keys.Down => y + 40, Keys.PageUp => y - seite, Keys.PageDown => y + seite,
            Keys.Home => 0, Keys.End => int.MaxValue / 2, _ => null,
        };
        if (neu == null) return base.ProcessCmdKey(ref msg, keyData);
        list.AutoScrollPosition = new Point(0, Math.Max(0, neu.Value));
        return true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var p = new Pen(Theme.A(Theme.Cyan, 90)); e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }
}
