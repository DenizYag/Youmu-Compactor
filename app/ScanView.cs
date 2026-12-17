using System.Drawing.Drawing2D;
using System.Text.Json;

namespace YoumuCompactor;

class ScanStep
{
    public string Group, Name;
    public int State;            // 0 wartet, 1 läuft, 2 fertig, 3 Fehler
    public double ExpectedMs, ElapsedMs;
    public DateTime Started;
    public double LiveMs => State == 1 ? (DateTime.Now - Started).TotalMilliseconds : ElapsedMs;
}

/// Scan-Ansicht: Kopf mit Prozent/Restzeit, darunter abhakbare Checkliste in Gruppen-Karten.
class ScanView : Control, Deco.IBackdrop
{
    public int Style => 2;
    public List<ScanStep> Steps = new();
    public bool Running;
    public DateTime Start;
    public string Mode = "scan";
    readonly System.Windows.Forms.Timer anim = new() { Interval = 40 };
    float spin;
    int scrollY, contentH, tick;
    readonly List<Rectangle> live = new(); // Zeilen laufender Schritte: nur diese pro Frame neu zeichnen
    public readonly NeonButton BtnCancel = new("Abbrechen") { Width = 130, Glyph = "" };

    static readonly string TimingFile = AppPaths.In("timings.json");
    static readonly Dictionary<string, double> Defaults = new()
    {
        ["Aufteilung"] = 25000, ["Duplikate"] = 8000, ["Leistung & Updates"] = 15000, ["Netzwerk"] = 9000, ["Windows-Einstellungen"] = 4000, ["Sensoren"] = 6000,
        ["Systemdateien"] = 60000, ["Datenmüll"] = 25000, ["Updates"] = 20000, ["Treiber"] = 6000, ["Programme"] = 8000, ["Ungenutzte Programme"] = 6000,
        ["Dateisysteme"] = 15000, ["Laufwerks-Gesundheit"] = 4000, ["Prozessor"] = 4000, ["Spiele"] = 4000, ["Dienste"] = 3000, ["Schutz"] = 6000, ["Programmliste"] = 3000
    };
    Dictionary<string, double> timings = new();

    public ScanView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
        anim.Tick += (_, _) =>
        {
            spin = (spin + 9) % 360;
            if (++tick % 8 == 0) Invalidate(new Rectangle(0, 0, Width, Head));   // Kopf (Prozent, Zeiten) ~3×/s
            foreach (var r in live) Invalidate(r);
        };
        BtnCancel.Visible = false; // nur während eines Laufs
        Controls.Add(BtnCancel);
        Resize += (_, _) => BtnCancel.Location = new Point(Width - BtnCancel.Width - 28, 30);
        try { timings = JsonSerializer.Deserialize<Dictionary<string, double>>(File.ReadAllText(TimingFile)) ?? new(); } catch { }
    }

    double Expect(string name) => timings.TryGetValue(name, out var v) ? v : Defaults.TryGetValue(name, out var d) ? d : 2500;

    public void Begin(string[] names)
    {
        Steps = names.Select(n => { var p = n.Split('>'); return new ScanStep { Group = p.Length > 1 ? p[0] : "Scan", Name = p[^1] }; }).ToList();
        foreach (var s in Steps) s.ExpectedMs = Expect(s.Name);
        Start = DateTime.Now; Running = true; scrollY = 0; anim.Start(); BtnCancel.Visible = true; Invalidate();
    }

    public void StepStart(int i) { if (i < Steps.Count) { Steps[i].State = 1; Steps[i].Started = DateTime.Now; EnsureVisible(i); Invalidate(); } }

    public void StepEnd(int i, double ms, bool ok)
    {
        if (i >= Steps.Count) return;
        var s = Steps[i]; s.State = ok ? 2 : 3; s.ElapsedMs = ms; Invalidate();
        timings[s.Name] = timings.TryGetValue(s.Name, out var old) ? old * 0.4 + ms * 0.6 : ms;
    }

    public void Finish()
    {
        Running = false; anim.Stop(); BtnCancel.Visible = false;
        try { File.WriteAllText(TimingFile, JsonSerializer.Serialize(timings)); } catch { }
        Invalidate();
    }

    /// Fortschritt 0–1 gewichtet nach erwarteter Dauer; Restzeit in Sekunden.
    public (double Pct, double RemainSec) Estimate()
    {
        if (Steps.Count == 0) return (0, 0);
        double total = 0, done = 0, remain = 0;
        foreach (var s in Steps)
        {
            total += s.ExpectedMs;
            if (s.State >= 2) done += s.ExpectedMs;
            else if (s.State == 1)
            {
                var frac = Math.Min(0.95, s.LiveMs / s.ExpectedMs);
                done += s.ExpectedMs * frac;
                remain += Math.Max(800, s.ExpectedMs - s.LiveMs);
            }
            else remain += s.ExpectedMs;
        }
        return (Running ? Math.Min(0.99, done / total) : 1, remain / 1000);
    }

    // ---------------------------------------------------------------- Layout der Karten
    const int Head = 150, RowH = 30, CardHead = 46, Gap = 16;
    List<(string Group, RectangleF R, List<int> Idx)> Cards()
    {
        var groups = Steps.Select((s, i) => (s, i)).GroupBy(x => x.s.Group).Select(g => (g.Key, g.Select(x => x.i).ToList())).ToList();
        int cols = Width > 1250 ? 3 : Width > 760 ? 2 : 1;
        float cw = (Width - 56 - Gap * (cols - 1)) / (float)cols;
        var colY = new float[cols]; for (int c = 0; c < cols; c++) colY[c] = Head + 10;
        var res = new List<(string, RectangleF, List<int>)>();
        foreach (var (g, idx) in groups)
        {
            int c = Array.IndexOf(colY, colY.Min());
            var h = CardHead + idx.Count * RowH + 12;
            res.Add((g, new RectangleF(28 + c * (cw + Gap), colY[c], cw, h), idx));
            colY[c] += h + Gap;
        }
        contentH = (int)(colY.Max() + 20);
        return res;
    }

    void EnsureVisible(int i)
    {
        foreach (var (_, r, idx) in Cards())
        {
            int k = idx.IndexOf(i); if (k < 0) continue;
            float y = r.Y + CardHead + k * RowH;
            if (y - scrollY > Height - 60) scrollY = (int)Math.Min(contentH - Height, y - Height / 2);
            if (y - scrollY < Head + 20) scrollY = Math.Max(0, (int)y - Head - 60);
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        scrollY = Math.Clamp(scrollY - e.Delta / 2, 0, Math.Max(0, contentH - Height));
        Invalidate(); base.OnMouseWheel(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Hq(g); Deco.Backdrop(g, this);
        live.Clear();
        if (Steps.Count == 0)
        {
            EmptyState.Scene(g, ClientRectangle, "KEIN SCAN AKTIV", "Starte auf der Übersicht einen Scan – hier siehst du dann live, was ich prüfe.", Mascot.Mood.Normal);
            return;
        }
        var cards = Cards();

        // Karten (scrollen unter dem Kopf)
        g.SetClip(new Rectangle(0, Head, Width, Height - Head));
        foreach (var (grp, r, idx) in cards) { var rs = new RectangleF(r.X, r.Y - scrollY, r.Width, r.Height); if (rs.Bottom > Head && rs.Top < Height) DrawCard(g, grp, rs, idx); }
        g.ResetClip();

        // Kopf
        g.SetClip(new Rectangle(0, 0, Width, Head)); Deco.Backdrop(g, this); g.ResetClip();
        var (pct, remain) = Estimate();
        using var big = Theme.Display(40f);
        var ptxt = $"{(int)Math.Round(pct * 100)}%";
        Theme.GlowText(g, ptxt, big, Running ? Theme.Cyan : Theme.Lime, new PointF(26, 14), 8);
        float px = 34 + Theme.Measure(g, ptxt, big).Width + 22;
        using var lab = Theme.Ui(8f, FontStyle.Bold);
        using var val = Theme.Ui(13f, FontStyle.Bold);
        var elapsed = (DateTime.Now - Start).TotalSeconds;
        int doneN = Steps.Count(s => s.State >= 2);
        void Stat(float x, string l, string v, Color c)
        {
            Txt.Draw(g, l, lab, new Point((int)x, 26), Theme.Mute);
            Txt.Draw(g, v, val, new Point((int)x - 2, 44), c);
        }
        if (Running)
        {
            Stat(px, "VERBLEIBEND", "~ " + Theme.Dur(remain), Theme.Text);
            Stat(px + 150, "VERGANGEN", Theme.Dur(elapsed), Theme.Text);
            Stat(px + 290, "PRÜFUNGEN", $"{doneN} / {Steps.Count}", Theme.Text);
        }
        else
        {
            Stat(px, "DAUER", Theme.Dur(Steps.Sum(s => s.ElapsedMs) / 1000), Theme.Text);
            Stat(px + 150, "PRÜFUNGEN", $"{doneN} / {Steps.Count}", Theme.Lime);
            int err = Steps.Count(s => s.State == 3);
            if (err > 0) Stat(px + 290, "FEHLER", err.ToString(), Theme.Amber);
        }
        Theme.Bar(g, new RectangleF(28, 102, Width - 56, 8), pct, Theme.Cyan, Theme.Magenta);
        var cur = Steps.FirstOrDefault(s => s.State == 1);
        // Youmu kommentiert, was gerade passiert
        float ax = px + 440, bx = ax + 70, bw = BtnCancel.Visible ? BtnCancel.Left - 18 - bx : Width - 28 - bx;
        if (bw >= 220)
        {
            var mood = !Running ? (Steps.Any(s => s.State == 3) ? Mascot.Mood.Worried : Mascot.Mood.Happy) : Mascot.Mood.Busy;
            // Gesichts-Ausschnitt des zweiten Bildes (falls vorhanden), bei Fehler leicht bernsteinfarben getönt
            YoumuArt.Avatar(g, new RectangleF(ax, 20, 56, 56), mood == Mascot.Mood.Worried ? Theme.Amber : Theme.Cyan, YoumuArt.Alt, YoumuArt.Alt > 0, mood == Mascot.Mood.Worried ? Theme.A(Theme.Amber, 90) : default);
            using var cf2 = Theme.Ui(9f);
            Deco.Bubble(g, new RectangleF(bx, 14, Math.Min(bw, 460), 70), Comment(cur), mood == Mascot.Mood.Worried ? Theme.Amber : Theme.Cyan, 'L', cf2);
        }
        if (cur != null)
        {
            using var cf = Theme.Ui(9f);
            Txt.Draw(g, $"{cur.Group}  ›  {cur.Name}", cf, new Point(28, 120), Theme.Mute);
        }
        // Scroll-Hinweis
        if (contentH > Height)
        {
            float vis = Height - Head, th = Math.Max(30, vis * vis / (contentH - Head));
            float ty = Head + (vis - th) * scrollY / Math.Max(1, contentH - Height);
            using var sb = new SolidBrush(Theme.Line); g.FillRectangle(sb, Width - 6, ty, 3, th);
        }
    }

    /// Kurzer Satz je Schritt (Verb zuerst, »gerade« wird nach dem ersten Wort eingefügt). Fehlt ein Schritt: »Prüfe <Schritt>«.
    static readonly Dictionary<string, string> StepLine = new()
    {
        ["Systemübersicht"] = "Lese die Systemübersicht", ["Prozessor"] = "Prüfe den Prozessor", ["Arbeitsspeicher"] = "Prüfe den Arbeitsspeicher",
        ["Laufwerks-Gesundheit"] = "Prüfe die Laufwerks-Gesundheit", ["Grafikkarte"] = "Prüfe die Grafikkarte", ["Sensoren"] = "Lese die Sensoren",
        ["Hardware-Fehler"] = "Suche Hardware-Fehler", ["Geräte"] = "Prüfe die Geräte", ["BIOS"] = "Prüfe das BIOS", ["Tiefenprüfung"] = "Mache die Tiefenprüfung",
        ["Akku"] = "Prüfe den Akku", ["Speicherplatz"] = "Messe den Speicherplatz", ["TRIM"] = "Prüfe TRIM", ["Dateisysteme"] = "Prüfe die Dateisysteme",
        ["Benutzerordner"] = "Schaue in die Benutzerordner", ["Programmliste"] = "Lese die Programmliste", ["Spiele"] = "Suche Spiele",
        ["Aufteilung"] = "Prüfe die Aufteilung der Laufwerke", ["Duplikate"] = "Vergleiche Duplikate", ["Downloads"] = "Durchsuche die Downloads",
        ["Datenmüll"] = "Suche Datenmüll", ["Leistung & Updates"] = "Prüfe Leistung & Updates", ["Autostart"] = "Prüfe den Autostart",
        ["Aufgaben"] = "Prüfe geplante Aufgaben", ["Dienste"] = "Prüfe die Dienste", ["Schutz"] = "Prüfe den Schutz", ["Netzwerk"] = "Teste das Netzwerk",
        ["Windows-Einstellungen"] = "Prüfe Windows-Einstellungen", ["Entschlacken"] = "Suche vorinstallierten Ballast", ["Programme"] = "Prüfe Programme",
        ["Treiber"] = "Prüfe die Treiber", ["Ungenutzte Programme"] = "Suche ungenutzte Programme", ["Updates"] = "Suche Programm-Updates",
        ["Systemdateien"] = "Prüfe Systemdateien", ["Gaming"] = "Prüfe Gaming-Einstellungen",
    };

    /// Satz zum aktuellen Schritt, z. B. »Suche gerade Datenmüll«.
    static string Now(ScanStep s, bool scan)
    {
        // Beim Umsetzen heißt ein Einzelpunkt nur »Ausführen« – dann den Aufgabentitel nennen
        var l = scan ? (StepLine.TryGetValue(s.Name, out var x) ? x : "Prüfe " + s.Name) : "Erledige " + (s.Name == "Ausführen" ? s.Group : s.Name);
        int sp = l.IndexOf(' ');
        return sp > 0 ? l[..sp] + " gerade" + l[sp..] : l;
    }

    /// Läuft der Schritt deutlich länger als üblich (ab ~60 s)?
    public static bool Slow(ScanStep s) => s is { State: 1 } && s.LiveMs > Math.Max(60000, s.ExpectedMs * 1.5);
    public ScanStep Current => Steps.FirstOrDefault(s => s.State == 1);

    string Comment(ScanStep cur)
    {
        if (!Running)
        {
            int err = Steps.Count(s => s.State == 3);
            return Mode == "scan"
                ? (err == 0 ? $"Fertig – {Steps.Count} Prüfungen in {Theme.Dur(Steps.Sum(s => s.ElapsedMs) / 1000)}." : $"Fertig, {err} mit Fehler oder Zeitlimit (siehe Protokoll).")
                : (err == 0 ? "Alles erledigt!" : $"Erledigt, {err} mit Fehler.");
        }
        // Die große Zahl links zeigt den Gesamtfortschritt; die Blase nur den aktuellen Punkt
        if (cur == null) return Mode == "scan" ? "Gleich geht's los …" : "Lege los …";
        int no = Steps.IndexOf(cur) + 1;
        string part = cur.ExpectedMs > 0 && !Slow(cur)
            ? $"{Math.Clamp((int)(cur.LiveMs / cur.ExpectedMs * 100), 1, 99)} %"
            : $"läuft seit {Theme.Dur((int)(cur.LiveMs / 1000))}";
        var now = Now(cur, Mode == "scan");
        return Slow(cur) ? $"{now} – dauert etwas länger, {part}  ·  Punkt {no}/{Steps.Count}" : $"{now} … {part}  ·  Punkt {no}/{Steps.Count}";
    }

    /// Kurzer Status für Youmus Sprechblase in der Seitenleiste.
    public string Status() => Comment(Steps.FirstOrDefault(s => s.State == 1));

    void DrawCard(Graphics g, string grp, RectangleF r, List<int> idx)
    {
        bool active = idx.Any(i => Steps[i].State == 1), allDone = idx.All(i => Steps[i].State >= 2);
        Theme.Glass(g, r, 12, active ? Theme.Cyan : allDone ? Theme.Lime : Theme.Mute, active);
        using var hf = Theme.Display(10.5f);
        var title = grp.ToUpperInvariant();
        if (active) Theme.GlowText(g, title, hf, Theme.Cyan, new PointF(r.X + 18, r.Y + 15), 4);
        else Txt.Draw(g, title, hf, new Point((int)r.X + 17, (int)r.Y + 13), allDone ? Theme.Lime : Theme.Text);
        using var cf = Theme.Ui(8.5f, FontStyle.Bold);
        var cnt = $"{idx.Count(i => Steps[i].State >= 2)}/{idx.Count}";
        var cs = TextRenderer.MeasureText(cnt, cf);
        Txt.Draw(g, cnt, cf, new Point((int)(r.Right - 18 - cs.Width), (int)r.Y + 16), allDone ? Theme.Lime : Theme.Mute);

        using var nf = Theme.Ui(9.5f);
        using var nfb = Theme.Ui(9.5f, FontStyle.Bold);
        using var sf = Theme.Ui(8.5f);
        for (int k = 0; k < idx.Count; k++)
        {
            var s = Steps[idx[k]];
            float y = r.Y + CardHead + k * RowH;
            var ic = new RectangleF(r.X + 18, y + 7, 16, 16);
            switch (s.State)
            {
                case 0: { using var p = new Pen(Theme.Dim, 1.4f); g.DrawEllipse(p, ic); break; }
                case 1:
                    {
                        using var p0 = new Pen(Theme.A(Theme.Cyan, 50), 2f); g.DrawEllipse(p0, ic);
                        using var p = new Pen(Theme.Cyan, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round }; g.DrawArc(p, ic, spin, 110);
                        break;
                    }
                case 2:
                    {
                        using var b = new SolidBrush(Theme.A(Theme.Lime, 40)); g.FillEllipse(b, ic);
                        using var p = new Pen(Theme.Lime, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                        g.DrawLines(p, new[] { new PointF(ic.X + 4, ic.Y + 8.5f), new PointF(ic.X + 7, ic.Y + 11.5f), new PointF(ic.X + 12.5f, ic.Y + 5) });
                        break;
                    }
                default:
                    {
                        using var b = new SolidBrush(Theme.A(Theme.Amber, 50)); g.FillEllipse(b, ic);
                        Txt.Draw(g, "!", nfb, Rectangle.Round(ic), Theme.Amber, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                        break;
                    }
            }
            var nameCol = s.State switch { 0 => Theme.Mute, 1 => Theme.Cyan, 3 => Theme.Amber, _ => Theme.Text };
            Txt.Draw(g, s.Name, s.State == 1 ? nfb : nf, new Rectangle((int)r.X + 44, (int)y, (int)r.Width - 170, RowH), nameCol, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            if (s.State >= 2)
            {
                var t = $"{s.ElapsedMs / 1000:0.0} s";
                var ts = TextRenderer.MeasureText(t, sf);
                Txt.Draw(g, t, sf, new Point((int)(r.Right - 18 - ts.Width), (int)y + 8), Theme.Dim);
            }
            else if (s.State == 1)
            {
                live.Add(Rectangle.Intersect(new Rectangle((int)r.X + 10, (int)y, (int)r.Width - 20, RowH), new Rectangle(0, Head, Width, Height - Head)));
                var frac = Math.Min(0.95, s.LiveMs / s.ExpectedMs);
                var rem = Math.Max(1, (s.ExpectedMs - s.LiveMs) / 1000);
                var t = Slow(s) ? $"{Theme.Dur(s.LiveMs / 1000)} …" : s.LiveMs > s.ExpectedMs ? "gleich" : $"~{Theme.Dur(rem)}";
                var ts = TextRenderer.MeasureText(t, sf);
                Txt.Draw(g, t, sf, new Point((int)(r.Right - 18 - ts.Width), (int)y + 8), Theme.Cyan);
                Theme.Bar(g, new RectangleF(r.Right - 30 - ts.Width - 70, y + 13, 64, 5), frac, Theme.Cyan, Theme.Magenta, false);
            }
        }
    }
}
