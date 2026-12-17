using System.Drawing.Drawing2D;

namespace YoumuCompactor;

/// Eine Aufgabe in der einfachen Ansicht (ein Fund oder ein Bündel gleichartiger Funde).
class TaskItem
{
    public string Key = "", Title = "", Why = "", Todo = "", Kind = "";
    public readonly List<Finding> Members = new();
    public readonly HashSet<string> Off = new();   // abgewählte Unterpunkte (Finding-Ids)
    public long Bytes;
    public bool Checked, Expanded, ShowTech;
    public string Status = ""; public Color StatusColor = Theme.Mute;
    public string StatusMsg = "";

    public bool Checkable => Kind is "auto" or "plan" or "ask" && Ready;
    public bool Ready => Members.Any(m => m.Ready && m.Pick.Length > 0);
    public IEnumerable<Finding> Active => Members.Where(m => m.Ready && m.Pick.Length > 0 && !Off.Contains(m.Id));
    public IEnumerable<string> FixIds => Active.Select(m => m.Pick).Distinct();
    public bool WillRun => Checked && Checkable && Active.Any();
    public bool NeedsAdmin => Kind is "auto" or "plan" or "ask" && !Ready && Members.Any(m => m.Pick.Length > 0);
    public FixItem OpenFix => Members.SelectMany(m => m.Fixes).FirstOrDefault(x => x.Available && (x.Id.StartsWith("open:") || x.Id.StartsWith("run:") || x.Id.StartsWith("start-app:")));
    public long ActiveBytes => Members.Count > 1 ? Active.Sum(m => m.Bytes) : Bytes;
    public string Tech => string.Join("\n\n", Members.Select(m => (Members.Count > 1 ? "■ " + m.Title + "\n" : "") + (m.Detail ?? "").Replace("\r\n", "\n")).Where(x => x.Trim().Length > 0));
}

/// Gezeichnete Aufgabenliste: Abschnitte, Haken in der Zeile, Klick klappt Details auf.
class TaskList : PaintedControl
{
    public record Section(string Title, string Sub, Color Accent);
    public readonly List<object> Rows = new();
    public bool Locked, Compact;
    public string EmptyTitle = "", EmptyBody = "";
    public Mascot.Mood EmptyMood = Mascot.Mood.Normal;
    public event Action CheckedChanged;
    public event Action<TaskItem> KeepClicked, OpenClicked;

    int scroll, contentH;
    object hoverRow; Finding hoverMember; string hoverLink;
    readonly List<(RectangleF R, object Row)> layout = new();
    readonly List<(RectangleF R, TaskItem T, Finding M)> memberHits = new();
    readonly List<(RectangleF R, TaskItem T, string Link)> linkHits = new();
    const int RowH = 60, SecH = 46, Gap = 6, MemH = 26, TextW0 = 54;

    static readonly Font TitF = Theme.Ui(10.5f, FontStyle.Bold), WhyF = Theme.Ui(9f), BodyF = Theme.Ui(9.5f), HeadF = Theme.Ui(8f, FontStyle.Bold),
        SecF = Theme.Ui(8.5f, FontStyle.Bold), SubF = Theme.Ui(8.5f), SizeF = Theme.Ui(9.5f, FontStyle.Bold), StF = Theme.Ui(8.5f, FontStyle.Bold),
        IcoF = Theme.Icon(11f), IcoS = Theme.Icon(9f), MemF = Theme.Ui(9f), TechF = Theme.Mono(8.5f), LinkF = Theme.Ui(9f, FontStyle.Bold);

    public void SetRows(IEnumerable<object> rows) { Rows.Clear(); Rows.AddRange(rows); Relayout(); }
    public void Relayout() { DoLayout(); Invalidate(); }
    public void ScrollTo(object row) { DoLayout(); var hit = layout.FirstOrDefault(x => x.Row == row); if (hit.Row != null) { scroll = Math.Clamp((int)hit.R.Y - 60, 0, Math.Max(0, contentH - Height)); Invalidate(); } }

    int TextWidth => Width - 14 - TextW0 - 24;

    static int Measure(string s, Font f, int w) => string.IsNullOrWhiteSpace(s) ? 0 : TextRenderer.MeasureText(s, f, new Size(w, 10000), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;

    IEnumerable<(string Head, string Text, Color C, Font F)> Blocks(TaskItem t)
    {
        if (t.StatusMsg.Length > 0) yield return (t.StatusColor == Theme.Red ? "FEHLER" : "ERGEBNIS", t.StatusMsg, t.StatusColor, BodyF);
        if (t.Kind == "report") { }
        else if (t.Kind == "manual") { yield return ("SO GEHT'S", t.Todo, Theme.Amber, BodyF); if (t.Why != t.Todo && t.Why.Length > 0) yield return ("WARUM", t.Why, Theme.Mute, BodyF); }
        else yield return (t.Kind == "ask" ? "WARUM" : "WAS PASSIERT", t.Why, Theme.Mute, BodyF);
        if (t.NeedsAdmin) yield return ("HINWEIS", "Braucht Adminrechte: App schließen, neu öffnen und die Windows-Abfrage mit »Ja« bestätigen.", Theme.Amber, BodyF);
        if (t.ShowTech) yield return ("TECHNISCHE DETAILS", t.Tech, Theme.Dim, TechF);
    }

    public static List<(string K, string V, string R, string Tip)> ReportRows(TaskItem t) =>
        (t.Todo ?? "").Split('\n').Select(l => l.Split('|')).Where(p => p.Length >= 3)
            .Select(p => (p[0].Trim(), p[1].Trim(), p[2].Trim(), p.Length > 3 ? p[3].Replace(" ¶ ", "\n").Trim() : "")).ToList();
    public static Color RateColor(string r) => r switch { "optimal" => Theme.Lime, "gut" => Theme.Cyan, "optimierbar" => Theme.Amber, "schlecht" => Theme.Red, _ => Theme.Mute };
    static readonly Font RateF = Theme.Ui(8f, FontStyle.Bold), RowKF = Theme.Ui(9.5f), RowVF = Theme.Ui(9.5f, FontStyle.Bold);
    int RowHeight((string K, string V, string R, string Tip) r, int w) => 30 + (r.Tip.Length > 0 && r.R != "optimal" ? Measure("→ " + r.Tip, WhyF, w - 24) + 6 : 0);

    int ExpandedHeight(TaskItem t)
    {
        int h = 4, w = TextWidth;
        if (t.Kind == "report") h += ReportRows(t).Sum(r => RowHeight(r, w)) + 12;
        foreach (var b in Blocks(t)) if (!string.IsNullOrWhiteSpace(b.Text)) h += 18 + Measure(b.Text, b.F, w) + 10;
        if (t.Members.Count > 1) h += 20 + t.Members.Count * MemH + 8;
        h += Compact ? 6 : 36;
        return h;
    }

    readonly Dictionary<Section, int> secCount = new();
    void DoLayout()
    {
        layout.Clear(); secCount.Clear(); int y = 4;
        Section cur = null;
        foreach (var r in Rows) { if (r is Section sc) { cur = sc; secCount[sc] = 0; } else if (cur != null) secCount[cur]++; }
        foreach (var r in Rows)
        {
            if (r is Section s) { int h = SecH + (string.IsNullOrEmpty(s.Sub) ? 0 : 18); layout.Add((new RectangleF(0, y, Width - 14, h), r)); y += h; }
            else { var t = (TaskItem)r; int h = RowH + (t.Expanded ? ExpandedHeight(t) : 0); layout.Add((new RectangleF(0, y, Width - 14, h), r)); y += h + Gap; }
        }
        contentH = y + 10;
        scroll = Math.Clamp(scroll, 0, Math.Max(0, contentH - Height));
    }

    protected override void OnResize(EventArgs e) { DoLayout(); base.OnResize(e); }
    protected override void OnMouseWheel(MouseEventArgs e) { scroll = Math.Clamp(scroll - e.Delta / 2, 0, Math.Max(0, contentH - Height)); Invalidate(); }

    RectangleF Shift(RectangleF r) => new(r.X, r.Y - scroll, r.Width, r.Height);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.Location;
        var mh = memberHits.FirstOrDefault(x => x.R.Contains(p)); var lh = linkHits.FirstOrDefault(x => x.R.Contains(p));
        var row = layout.FirstOrDefault(x => x.Row is TaskItem && Shift(x.R).Contains(p)).Row;
        if (row != hoverRow || mh.M != hoverMember || lh.Link != hoverLink) { hoverRow = row; hoverMember = mh.M; hoverLink = lh.Link; Invalidate(); }
        Cursor = row != null ? Cursors.Hand : Cursors.Default;
    }
    protected override void OnMouseLeave(EventArgs e) { hoverRow = null; hoverMember = null; hoverLink = null; Invalidate(); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        var p = e.Location;
        var lh = linkHits.FirstOrDefault(x => x.R.Contains(p));
        if (lh.T != null)
        {
            if (lh.Link == "keep") KeepClicked?.Invoke(lh.T);
            else if (lh.Link == "open") OpenClicked?.Invoke(lh.T);
            else if (lh.Link == "tech") { lh.T.ShowTech = !lh.T.ShowTech; Relayout(); }
            return;
        }
        var mh = memberHits.FirstOrDefault(x => x.R.Contains(p));
        if (mh.T != null)
        {
            if (!Locked && mh.T.Checkable && mh.M.Ready && mh.M.Pick.Length > 0)
            {
                if (!mh.T.Off.Remove(mh.M.Id)) mh.T.Off.Add(mh.M.Id);
                if (mh.T.Active.Any()) mh.T.Checked = true;
                CheckedChanged?.Invoke();
            }
            Invalidate(); return;
        }
        var hit = layout.FirstOrDefault(x => x.Row is TaskItem && Shift(x.R).Contains(p));
        if (hit.Row is not TaskItem t) return;
        var r = Shift(hit.R);
        if (p.X < r.X + 52 && p.Y < r.Y + RowH)
        {
            if (t.Checkable && !Locked) { t.Checked = !t.Checked; if (t.Checked && !t.Active.Any()) t.Off.Clear(); CheckedChanged?.Invoke(); }
            Invalidate(); return;
        }
        if (p.Y < r.Y + RowH) { t.Expanded = !t.Expanded; Relayout(); }
    }

    void Check(Graphics g, RectangleF cb, bool on, bool hov, float rad = 6)
    {
        using var cp = Theme.Round(cb, rad);
        if (on)
        {
            using var gb = new LinearGradientBrush(cb, Theme.Cyan, Theme.Magenta, 45f); g.FillPath(gb, cp);
            Txt.Draw(g, "", cb.Width > 18 ? IcoF : IcoS, Rectangle.Round(cb), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        else { using var pp = new Pen(hov ? Theme.Cyan : Theme.Mute, 1.6f); g.DrawPath(pp, cp); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Hq(g);
        if (Compact) g.Clear(BackColor); else Deco.Backdrop(g, this);
        memberHits.Clear(); linkHits.Clear();
        if (Rows.Count == 0 && !Compact && EmptyTitle.Length > 0) { EmptyState.Scene(g, ClientRectangle, EmptyTitle, EmptyBody, EmptyMood); return; }
        int tw = TextWidth;
        for (int i = 0; i < layout.Count; i++)
        {
            var (r0, row) = layout[i];
            var r = Shift(r0);
            if (r.Bottom < 0 || r.Top > Height) continue;
            if (row is Section s)
            {
                using (var b = new SolidBrush(s.Accent)) g.FillRectangle(b, r.X + 2, r.Y + 22, 3, 14);
                var cnt = secCount.GetValueOrDefault(s);
                Txt.Draw(g, s.Title, SecF, new Point((int)r.X + 12, (int)r.Y + 21), s.Accent);
                Txt.Draw(g, cnt.ToString(), SecF, new Point((int)r.X + 14 + TextRenderer.MeasureText(s.Title, SecF).Width, (int)r.Y + 21), Theme.Dim);
                if (!string.IsNullOrEmpty(s.Sub)) Txt.Draw(g, s.Sub, SubF, new Rectangle((int)r.X + 12, (int)r.Y + 40, (int)r.Width - 20, 18), Theme.Mute, TextFormatFlags.EndEllipsis);
                continue;
            }
            var t = (TaskItem)row;
            bool hov = row == hoverRow, kept = t.Kind == "kept";
            using (var p = Theme.Round(r, 10))
            {
                using var fb = new SolidBrush(t.Expanded ? Theme.Surface2 : hov ? Theme.Hover : Theme.Surface); g.FillPath(fb, p);
                if (t.Expanded) { using var bp = new Pen(Theme.A(Theme.Cyan, 140), 1.2f); g.DrawPath(bp, p); }
            }
            var cb = new RectangleF(r.X + 16, r.Y + RowH / 2 - 11, 22, 22);
            if (t.Checkable) Check(g, cb, t.Checked && t.Active.Any(), hov);
            else
            {
                var (glyph, gc) = t.Kind switch { "manual" => ("", Theme.Amber), "report" => ("", Theme.Lime), "kept" => ("", Theme.Dim), _ => ("", Theme.Dim) };
                Txt.Draw(g, glyph, IcoF, Rectangle.Round(cb), gc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            int right = 18, tx = TextW0;
            long bytes = t.ActiveBytes;
            string size = bytes > 0 ? Theme.Fmt(bytes) : "";
            int sw = size.Length > 0 ? TextRenderer.MeasureText(size, SizeF).Width + 8 : 0;
            int stw = t.Status.Length > 0 ? TextRenderer.MeasureText(t.Status, StF).Width + 12 : 0;
            int w2 = (int)r.Width - tx - right - Math.Max(sw, stw) - 22;
            Txt.Draw(g, t.Title, TitF, new Rectangle((int)r.X + tx, (int)r.Y + 10, w2, 22), kept ? Theme.Dim : Theme.Text, TextFormatFlags.EndEllipsis);
            int on = t.Active.Count();
            var sub = t.Members.Count > 1 ? $"{(on < t.Members.Count(m => m.Ready) ? $"{on} von {t.Members.Count}" : t.Members.Count.ToString())} Punkte · {FirstLine(t.Why)}" : FirstLine(t.Kind == "manual" && t.Todo.Length > 0 ? t.Todo : t.Why);
            Txt.Draw(g, sub, WhyF, new Rectangle((int)r.X + tx, (int)r.Y + 33, w2, 18), kept ? Theme.Dim : Theme.Mute, TextFormatFlags.EndEllipsis);
            if (size.Length > 0) Txt.Draw(g, size, SizeF, new Rectangle((int)r.Right - right - 22 - sw, (int)r.Y + 10, sw, 22), kept ? Theme.Dim : Theme.Cyan, TextFormatFlags.Right);
            if (t.Status.Length > 0) Txt.Draw(g, t.Status, StF, new Rectangle((int)r.Right - right - 22 - stw, (int)r.Y + 33, stw, 18), t.StatusColor, TextFormatFlags.Right);
            else if (t.NeedsAdmin) Txt.Draw(g, "Admin nötig", StF, new Rectangle((int)r.Right - right - 122, (int)r.Y + 33, 100, 18), Theme.Dim, TextFormatFlags.Right);
            Txt.Draw(g, t.Expanded ? "" : "", IcoS, new Rectangle((int)r.Right - 30, (int)r.Y + 20, 18, 18), hov || t.Expanded ? Theme.Cyan : Theme.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            if (!t.Expanded) continue;

            // ---- aufgeklappt
            int y = (int)r.Y + RowH + 2, x = (int)r.X + tx;
            using (var lp = new Pen(Theme.Line)) g.DrawLine(lp, x, y - 4, r.Right - 18, y - 4);
            if (t.Kind == "report")
            {
                y += 6;
                int cK = Math.Min(230, tw / 3), cV = Math.Min(220, tw / 3);
                foreach (var rr in ReportRows(t))
                {
                    var c = RateColor(rr.R);
                    int rh = RowHeight(rr, tw);
                    using (var dot = new SolidBrush(c)) g.FillEllipse(dot, x, y + 11, 8, 8);
                    Txt.Draw(g, rr.K, RowKF, new Rectangle(x + 18, y + 4, cK - 20, 22), Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    Txt.Draw(g, rr.V, RowVF, new Rectangle(x + cK, y + 4, cV, 22), Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    var label = rr.R.ToUpperInvariant();
                    int bw = TextRenderer.MeasureText(label, RateF).Width + 18;
                    var br = new RectangleF(x + cK + cV + 8, y + 5, bw, 20);
                    using (var bp = Theme.Round(br, 10)) { using var bb = new SolidBrush(Theme.A(c, 40)); g.FillPath(bb, bp); using var pen = new Pen(Theme.A(c, 160)); g.DrawPath(pen, bp); }
                    Txt.Draw(g, label, RateF, Rectangle.Round(br), c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    if (rr.Tip.Length > 0 && rr.R != "optimal")
                        Txt.Draw(g, "→ " + rr.Tip, WhyF, new Rectangle(x + 18, y + 30, tw - 24, rh - 30), rr.R is "optimierbar" or "schlecht" ? Theme.Text : Theme.Mute, TextFormatFlags.WordBreak);
                    y += rh;
                    using (var lp = new Pen(Theme.A(Theme.Line, 120))) g.DrawLine(lp, x, y - 1, r.Right - 18, y - 1);
                }
                y += 12;
            }
            foreach (var b in Blocks(t))
            {
                if (string.IsNullOrWhiteSpace(b.Text)) continue;
                Txt.Draw(g, b.Head, HeadF, new Point(x, y + 4), b.C); y += 18;
                int h = Measure(b.Text, b.F, tw);
                Txt.Draw(g, b.Text, b.F, new Rectangle(x, y + 2, tw, h + 2), b.F == TechF && t.Kind != "report" ? Theme.Mute : Theme.Text, TextFormatFlags.WordBreak);
                y += h + 10;
            }
            if (t.Members.Count > 1)
            {
                Txt.Draw(g, "ENTHÄLT", HeadF, new Point(x, y + 4), Theme.Mute); y += 20;
                foreach (var m in t.Members)
                {
                    var mr = new RectangleF(x - 6, y, tw + 10, MemH);
                    bool mhov = m == hoverMember, selectable = t.Checkable && m.Ready && m.Pick.Length > 0;
                    if (mhov && selectable) { using var hb = new SolidBrush(Theme.Hover); using var hp = Theme.Round(mr, 6); g.FillPath(hb, hp); }
                    var mcb = new RectangleF(x, y + 5, 16, 16);
                    if (selectable) { Check(g, mcb, t.Checked && !t.Off.Contains(m.Id), mhov, 4); memberHits.Add((mr, t, m)); }
                    else Txt.Draw(g, "•", MemF, Rectangle.Round(mcb), Theme.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    string ms = m.Bytes > 0 && !m.STitle.Contains(" MB") && !m.STitle.Contains(" GB") ? Theme.Fmt(m.Bytes) : "";
                    int msw = ms.Length > 0 ? TextRenderer.MeasureText(ms, MemF).Width + 6 : 0;
                    bool off = t.Off.Contains(m.Id) || !t.Checked;
                    Txt.Draw(g, m.STitle, MemF, new Rectangle(x + 26, y, tw - 30 - msw, MemH), off && selectable ? Theme.Mute : Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    if (ms.Length > 0) Txt.Draw(g, ms, MemF, new Rectangle(x + tw - msw, y, msw, MemH), Theme.Mute, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
                    y += MemH;
                }
                y += 8;
            }
            if (!Compact)
            {
                int lx = x;
                void Link(string key, string glyph, string text)
                {
                    int w = TextRenderer.MeasureText(text, LinkF).Width + 30;
                    var lr = new RectangleF(lx - 4, y + 4, w, 26);
                    bool lh = hoverLink == key && hoverRow == row;
                    using (var lp = Theme.Round(lr, 6)) { using var lb = new SolidBrush(lh ? Theme.Hover : Theme.Surface); g.FillPath(lb, lp); using var pen = new Pen(lh ? Theme.Cyan : Theme.Line); g.DrawPath(pen, lp); }
                    Txt.Draw(g, glyph, IcoS, new Rectangle(lx + 2, (int)lr.Y, 18, 26), lh ? Theme.Cyan : Theme.Mute, TextFormatFlags.VerticalCenter);
                    Txt.Draw(g, text, LinkF, new Rectangle(lx + 22, (int)lr.Y, w - 24, 26), lh ? Theme.Cyan : Theme.Text, TextFormatFlags.VerticalCenter);
                    linkHits.Add((lr, t, key)); lx += w + 8;
                }
                if (t.Kind != "report") Link("keep", "", kept ? "Wieder vorschlagen" : "Behalten, nicht mehr vorschlagen");
                if (t.OpenFix is { } of) Link("open", "", of.Label);
                if (t.Kind != "report" && t.Tech.Trim().Length > 0) Link("tech", "", t.ShowTech ? "Details ausblenden" : "Technische Details");
            }
        }
        if (contentH > Height)
        {
            float h = Math.Max(30, Height * (float)Height / contentH), y = (Height - h) * scroll / Math.Max(1, contentH - Height);
            using var sp = Theme.Round(new RectangleF(Width - 6, y, 4, h), 2);
            using var sb = new SolidBrush(Theme.A(Theme.Cyan, 90)); g.FillPath(sb, sp);
        }
    }

    static string FirstLine(string s) => (s ?? "").Split('\n')[0].Trim();
}

/// Bestätigung vor dem Ausführen: alles aufgelistet, jede Aufgabe und jeder Unterpunkt abwählbar.
class FixConfirm : Form
{
    readonly TaskList list = new() { Dock = DockStyle.Fill, Compact = true };
    readonly NeonButton go = new("Los geht's", true) { Width = 200, Glyph = "" };
    readonly List<TaskItem> items;
    readonly string footer;
    readonly Panel head = new() { Dock = DockStyle.Top, Height = 112, BackColor = Theme.Surface };

    public static bool Ask(IWin32Window owner, List<TaskItem> items, string footer)
    {
        // Stand merken, damit »Abbrechen« nichts verändert
        var snap = items.ToDictionary(t => t, t => (t.Checked, Off: t.Off.ToList(), t.Expanded));
        foreach (var t in items) t.Expanded = false;
        using var d = new FixConfirm(items, footer);
        bool ok = d.ShowDialog(owner) == DialogResult.OK;
        foreach (var (t, s) in snap) { t.Expanded = s.Expanded; if (!ok) { t.Checked = s.Checked; t.Off.Clear(); foreach (var o in s.Off) t.Off.Add(o); } }
        return ok && items.Any(t => t.WillRun);
    }

    FixConfirm(List<TaskItem> items, string footer)
    {
        this.items = items; this.footer = footer;
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
        BackColor = Theme.Surface; Font = Theme.Ui(10f); KeyPreview = true;
        Size = new Size(900, 740); Padding = new Padding(26, 18, 26, 18);
        list.BackColor = Theme.Surface;
        list.SetRows(items.Cast<object>());
        list.CheckedChanged += Refresh2;
        head.Paint += (_, e) =>
        {
            var g = e.Graphics; Theme.Hq(g);
            // Deko hinter dem Kopf: Youmu-Schatten, hängende Kristalle, Herbstlaub (originale Formen)
            Deco.Glow(g, new PointF(head.Width * 0.5f, 0), 220, Theme.Magenta, 14);
            YoumuArt.Shadow(g, head.Width * 0.47f, head.Height + 90, 250, false, Theme.Magenta, 16);
            YoumuArt.Shadow(g, head.Width * 0.58f, head.Height + 40, 150, true, Theme.Cyan, 12);
            var rnd = new Random(11);
            for (float x = head.Width * 0.36f; x < head.Width - 470; x += 12 + rnd.Next(14)) { float hh = 6 + rnd.Next(20); Deco.Crystal(g, new PointF(x, -2), hh, hh * 0.4f, 180 + rnd.Next(-12, 12), rnd.Next(3) == 0 ? Theme.Magenta : Theme.Cyan, 60 + rnd.Next(50)); }
            for (int i = 0; i < 5; i++) Deco.Leaf(g, new PointF(head.Width * 0.34f + rnd.Next(Math.Max(1, head.Width / 4)), 20 + rnd.Next(70)), 6 + rnd.Next(4), rnd.Next(360), Theme.Autumn[i % Theme.Autumn.Length], 110 + rnd.Next(60));
            for (int i = 0; i < 5; i++) Deco.Sparkle(g, new PointF(head.Width * 0.32f + rnd.Next(Math.Max(1, head.Width / 3)), 10 + rnd.Next(90)), 1.6f + rnd.Next(3), i % 2 == 0 ? Theme.Cyan : Theme.Magenta, 140);
            using var tf = Theme.Display(15f);
            Theme.GlowText(g, "DAS WIRD ERLEDIGT", tf, Theme.Cyan, new PointF(0, 8), 5);
            // Youmu-Avatar rechts mit kurzer Sprechblase
            var av = new RectangleF(head.Width - 92, 6, 84, 84);
            YoumuArt.Avatar(g, av, Theme.Cyan);
            Deco.Sparkle(g, new PointF(av.X - 6, av.Y + 10), 3.2f, Theme.Magenta, 200);
            var br = new RectangleF(head.Width - 92 - 18 - 330, 10, 330, 70);
            if (br.X > 300) Deco.Bubble(g, br, "Alles vorbereitet. Haken weg = bleibt, wie es ist.", Theme.Cyan, 'R');
            using var sf = Theme.Ui(9.5f);
            Txt.Draw(g, "Klick auf eine Zeile zeigt die einzelnen Punkte.", sf, new Rectangle(2, 50, (int)Math.Max(200, br.X - 20), 40), Theme.Mute, TextFormatFlags.WordBreak);
            Deco.Divider(g, 0, head.Width, head.Height - 8, Theme.Cyan);
        };
        var foot = new Panel { Dock = DockStyle.Bottom, Height = 110, BackColor = Theme.Surface };
        var note = new Label { Text = footer, ForeColor = Theme.Mute, Font = Theme.Ui(9f), Dock = DockStyle.Fill, Padding = new Padding(0, 10, 0, 0) };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 50, FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Surface };
        var no = new NeonButton("Abbrechen") { Width = 140 };
        go.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        no.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        bar.Controls.Add(go); bar.Controls.Add(no);
        foot.Controls.Add(note); foot.Controls.Add(bar);
        Controls.Add(list); Controls.Add(foot); Controls.Add(head);
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
        Win.Round(this);
        Refresh2();
    }

    void Refresh2()
    {
        int n = items.Count(t => t.WillRun);
        go.Text = n > 0 ? $"{n} erledigen" : "Nichts ausgewählt";
        go.Enabled = n > 0;
        list.Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var p = new Pen(Theme.A(Theme.Cyan, 90)); e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }
}
