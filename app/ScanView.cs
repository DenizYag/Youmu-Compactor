using System.Drawing.Drawing2D;
using System.Text.Json;

namespace YoumuCompactor;

class ScanStep
{
    public string Group, Name;
    /// 0 wartet, 1 läuft, 2 fertig, 3 Fehler, 4 Zeitlimit, 5 übersprungen, 6 erledigt – wirkt nach Neustart
    public int State;
    public double ExpectedMs, ElapsedMs;
    public DateTime Started;
    public string FixId = "", Key = "", Reason = "", Note = "";
    public long Bytes;
    public int Count;
    public bool SkipReq;
    public DateTime NoteAt;
    public double LiveMs => State == 1 ? (DateTime.Now - Started).TotalMilliseconds : ElapsedMs;
    public bool Done => State >= 2;
    public bool Bad => State is 3 or 4;
    /// Zweite, kleine Zeile in der Checkliste: Fehlergrund, Zwischenstand der Engine oder Hinweis.
    public string Detail => State switch
    {
        1 => SkipReq ? "Wird übersprungen …" : Note,
        3 or 4 => Reason.Length > 0 ? Reason : State == 4 ? "Zeitlimit erreicht – abgebrochen" : "",
        5 => Reason.Length > 0 ? Reason : "Übersprungen",
        6 => Reason.Length > 0 ? Reason : "Wartet auf Neustart – wirkt erst danach",
        _ => ""
    };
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
    public readonly NeonButton BtnCancel = new("Abbrechen") { Width = 130, Height = 34, Glyph = "\uE711" };
    public readonly NeonButton BtnSkip = new("Überspringen") { Width = 150, Height = 34, Glyph = "\uE893" };

    static readonly string TimingFile = AppPaths.In("timings.json");
    static readonly Dictionary<string, double> Defaults = new()
    {
        ["Aufteilung"] = 25000, ["Duplikate"] = 8000, ["Leistung & Updates"] = 15000, ["Netzwerk"] = 9000, ["Windows-Einstellungen"] = 4000, ["Sensoren"] = 6000,
        ["Systemdateien"] = 60000, ["Datenmüll"] = 25000, ["Updates"] = 20000, ["Treiber"] = 6000, ["Programme"] = 8000, ["Ungenutzte Programme"] = 6000,
        ["Dateisysteme"] = 15000, ["Laufwerks-Gesundheit"] = 4000, ["Prozessor"] = 4000, ["Spiele"] = 4000, ["Dienste"] = 3000, ["Schutz"] = 6000, ["Programmliste"] = 3000,
        // Umsetzen: Startwerte je Fix-Art (werden aus echten Läufen gelernt)
        ["fix:winget"] = 45000, ["fix:wu"] = 600000, ["fix:wu-drivers"] = 600000, ["fix:sfc"] = 900000, ["fix:dism"] = 900000,
        ["fix:virus"] = 600000, ["fix:defender-update"] = 60000, ["fix:uninstall"] = 60000, ["fix:appx"] = 15000, ["fix:clean"] = 20000,
        ["fix:setting"] = 2000, ["fix:chkdsk"] = 300000, ["fix:restore"] = 60000, ["fix:feature"] = 60000, ["fix:move"] = 20000,
    };
    /// Umzug: Bytes je Millisekunde (Start ~60 MB/s).
    const double MoveRate0 = 60.0 * 1048576 / 1000;
    static Dictionary<string, double> timings;
    static Dictionary<string, double> T
    {
        get
        {
            if (timings != null) return timings;
            try { timings = JsonSerializer.Deserialize<Dictionary<string, double>>(File.ReadAllText(TimingFile)) ?? new(); } catch { timings = new(); }
            return timings;
        }
    }

    protected override void OnVisibleChanged(EventArgs e) { AnimUpdate(); base.OnVisibleChanged(e); }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (FindForm() is { } f) f.SizeChanged += (_, _) => AnimUpdate(); // minimiert = Zeitgeber aus, Zurückholen = wieder an
        AnimUpdate();
    }
    void AnimUpdate() { anim.Enabled = Running && Visible && FindForm() is { WindowState: not FormWindowState.Minimized }; factorsCache = null; }

    public ScanView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
        anim.Tick += (_, _) =>
        {
            spin = (spin + 9) % 360; factorsCache = null;
            if (++tick % 8 == 0) Invalidate(new Rectangle(0, 0, Width, Head));   // Kopf (Prozent, Zeiten) ~3×/s
            foreach (var r in live) Invalidate(r);
        };
        BtnCancel.Visible = BtnSkip.Visible = false; // nur während eines Laufs
        Controls.Add(BtnCancel); Controls.Add(BtnSkip);
        Resize += (_, _) => PlaceButtons();
    }

    // Knöpfe in der Zeile unter dem Balken (rechts), damit die Sprechblase oben die volle Breite hat
    void PlaceButtons()
    {
        BtnCancel.Location = new Point(Width - BtnCancel.Width - 24, 112);
        BtnSkip.Location = new Point(BtnCancel.Left - BtnSkip.Width - 6, 112);
    }

    // ---------------------------------------------------------------- erwartete Dauern
    /// Fix-Art (Schlüssel für timings.json) aus der Fix-Id.
    public static string FixKind(string id)
    {
        var i = (id ?? "").IndexOf(':'); var n = i > 0 ? id[..i] : id ?? ""; var arg = i > 0 ? id[(i + 1)..] : "";
        if (n == "winget" || n == "winget-all") return "fix:winget";
        if (n == "wu-install") return arg == "drivers" ? "fix:wu-drivers" : "fix:wu";
        if (n == "sfc") return "fix:sfc";
        if (n.StartsWith("dism")) return "fix:dism";
        if (n is "defender-quickscan") return "fix:virus";
        if (n is "defender-update") return "fix:defender-update";
        if (n is "uninstall" or "uninstall-game") return "fix:uninstall";
        if (n is "appx-remove") return "fix:appx";
        if (n.StartsWith("move-")) return "fix:move";
        if (n is "clean" or "recycle-empty" or "dupes-recycle" or "installers-recycle" or "steam-dl-clean" or "remove-oldcopy" or "path-clean-user") return "fix:clean";
        if (n.StartsWith("chkdsk")) return "fix:chkdsk";
        if (n.StartsWith("restore-")) return "fix:restore";
        if (n.StartsWith("feature-")) return "fix:feature";
        return "fix:setting";
    }

    static double Learned(string key) => T.TryGetValue(key, out var v) && v > 0 ? v : Defaults.TryGetValue(key, out var d) ? d : 2500;

    /// Erwartete Dauer eines Fixes in ms (vor dem Start; die Engine kann mit @S genauer werden).
    public static double ExpectFix(string id, long bytes, int count)
    {
        var key = FixKind(id);
        if (key == "fix:move" && bytes > 0)
        {
            var rate = T.TryGetValue("rate:move", out var r) && r > 0 ? r : MoveRate0;
            return Math.Max(10000, bytes / rate + 5000);
        }
        if ((id ?? "").StartsWith("winget-all")) return Math.Max(1, count) * Learned(key);
        return Learned(key);
    }

    public void Begin(string[] names)
    {
        Steps = names.Select(n => { var p = n.Split('>'); return new ScanStep { Group = p.Length > 1 ? p[0] : "Scan", Name = p[^1] }; }).ToList();
        foreach (var s in Steps) { s.Key = s.Name; s.ExpectedMs = Learned(s.Name); }
        Started();
    }

    /// Umsetzen: Schritte mit Fix-Id (für Dauer je Fix-Art), Größe (Umzug) und Paketzahl (winget-all).
    public void BeginFix(IEnumerable<(string Id, string Label, long Bytes, int Count)> steps)   // Reihenfolge wie in MainForm.StartFix (Tupel werden nach Position übergeben)
    {
        Steps = steps.Select(x =>
        {
            var p = x.Label.Split('>');
            return new ScanStep { Group = p.Length > 1 ? p[0] : "Umsetzen", Name = p[^1], FixId = x.Id, Key = FixKind(x.Id), Bytes = x.Bytes, Count = x.Count, ExpectedMs = ExpectFix(x.Id, x.Bytes, x.Count) };
        }).ToList();
        Started();
    }

    void Started()
    {
        Start = DateTime.Now; Running = true; scrollY = 0; AnimUpdate(); BtnCancel.Visible = BtnSkip.Visible = true; BtnSkip.Enabled = false; PlaceButtons(); Invalidate();
    }

    public void StepStart(int i, double expectMs = 0)
    {
        if (i < 0 || i >= Steps.Count) return;
        var s = Steps[i]; s.State = 1; s.Started = DateTime.Now; s.Note = ""; s.SkipReq = false;
        if (expectMs > 0) s.ExpectedMs = expectMs;   // Engine weiß es genauer (z. B. Paketzahl)
        BtnSkip.Enabled = true;
        EnsureVisible(i); Invalidate();
    }

    /// Zwischenstand (@P) des laufenden Schritts.
    public void StepNote(int i, string text)
    {
        // Meldung eines schon beendeten (z. B. übersprungenen, im Hintergrund weiterlaufenden) Schritts nicht dem aktuellen zuschreiben
        if (i >= 0 && i < Steps.Count && Steps[i].Done) return;
        var s = i >= 0 && i < Steps.Count && Steps[i].State == 1 ? Steps[i] : Current;
        if (s == null || string.IsNullOrWhiteSpace(text) || text.Trim() == "Fertig") return;
        text = text.Trim();
        if (s.Note == text) { s.NoteAt = DateTime.Now; return; }
        bool grow = s.Note.Length == 0;
        s.Note = text; s.NoteAt = DateTime.Now;
        if (grow) Invalidate(); else foreach (var r in live) Invalidate(r);
    }

    /// Nutzer hat »Überspringen« gedrückt – Index des laufenden Schritts (oder -1).
    public int RequestSkip()
    {
        var s = Current; if (s == null) return -1;
        s.SkipReq = true; BtnSkip.Enabled = false; Invalidate();
        return Steps.IndexOf(s);
    }

    /// st: ok, err, timeout, skip, reboot (ältere Engine: nur ok/err).
    public void StepEnd(int i, double ms, string st, string reason = "")
    {
        if (i < 0 || i >= Steps.Count) return;
        var s = Steps[i];
        s.State = st switch { "ok" => 2, "timeout" => 4, "skip" => 5, "reboot" => 6, _ => 3 };
        s.ElapsedMs = ms; s.Reason = (reason ?? "").Trim(); s.SkipReq = false;
        if (Current == null) BtnSkip.Enabled = false;
        Invalidate();
        if (s.State is not (2 or 6) || ms <= 0) return;   // nur echte Erfolge lernen (Fehler enden oft sofort)
        void Learn(string key, double v) => T[key] = T.TryGetValue(key, out var old) && old > 0 ? old * 0.4 + v * 0.6 : v;
        if (s.Key == "fix:move" && s.Bytes > 0) { if (ms > 3000) Learn("rate:move", s.Bytes / ms); }
        else if (s.FixId.StartsWith("winget-all")) Learn(s.Key, ms / Math.Max(1, s.Count));
        else if (s.Key.Length > 0) Learn(s.Key, ms);
    }

    public void Finish()
    {
        Running = false; AnimUpdate(); BtnCancel.Visible = BtnSkip.Visible = false;
        foreach (var s in Steps.Where(s => s.State == 1)) { s.ElapsedMs = s.LiveMs; s.State = 3; if (s.Reason.Length == 0) s.Reason = "Abgebrochen"; }
        try { File.WriteAllText(TimingFile, JsonSerializer.Serialize(T)); } catch { }
        Invalidate();
    }

    // ---------------------------------------------------------------- Schätzung
    /// Verhältnis echt/erwartet der fertigen Schritte – je Art, sonst über alle. Gedämpft, solange wenig gemessen ist.
    (Dictionary<string, double> ByKey, double All) Factors()
    {
        var by = new Dictionary<string, (double A, double E, int N)>();
        double a = 0, e = 0; int n = 0;
        foreach (var s in Steps)
        {
            if (s.State is not (2 or 6) || s.ExpectedMs <= 0) continue;
            a += s.ElapsedMs; e += s.ExpectedMs; n++;
            var k = s.Key ?? "";
            by[k] = by.TryGetValue(k, out var x) ? (x.A + s.ElapsedMs, x.E + s.ExpectedMs, x.N + 1) : (s.ElapsedMs, s.ExpectedMs, 1);
        }
        static double Damp(double act, double exp, int cnt) => 1 + (Math.Clamp(act / exp, 0.3, 4) - 1) * Math.Min(1, cnt / 3.0);
        double all = n > 0 && e > 0 ? Damp(a, e, n) : 1;
        return (by.ToDictionary(k => k.Key, k => Damp(k.Value.A, k.Value.E, k.Value.N)), all);
    }

    /// Erwartete Gesamtdauer eines Schritts nach bisherigen Messungen; laufend mindestens seine bisherige Zeit.
    static double Eff(ScanStep s, (Dictionary<string, double> ByKey, double All) f)
    {
        if (s.Done) return s.ElapsedMs;
        var e = s.ExpectedMs * (f.ByKey.TryGetValue(s.Key ?? "", out var k) ? k : f.All);
        return s.State == 1 ? Math.Max(e, s.LiveMs * 1.15 + 2000) : e;
    }

    // Faktoren nur einmal je Takt rechnen (Zeichnen fragt je laufender Zeile); ohne Takt immer frisch
    (Dictionary<string, double> ByKey, double All)? factorsCache;
    (Dictionary<string, double> ByKey, double All) CurrentFactors() => anim.Enabled ? factorsCache ??= Factors() : Factors();

    public double EffMs(ScanStep s) => Eff(s, CurrentFactors());

    /// Fortschritt 0–1 gewichtet nach (angepassten) Dauern; Restzeit in Sekunden. 100 % erst am Ende.
    public (double Pct, double RemainSec) Estimate()
    {
        if (Steps.Count == 0) return (0, 0);
        var f = Factors();
        double total = 0, done = 0, remain = 0;
        foreach (var s in Steps)
        {
            var e = Eff(s, f);
            total += e;
            if (s.Done) done += e;
            else if (s.State == 1) { done += s.LiveMs; remain += Math.Max(800, e - s.LiveMs); }
            else remain += e;
        }
        return (Running ? Math.Min(0.99, done / Math.Max(1, total)) : 1, remain / 1000);
    }

    /// Erwartete Gesamtdauer in Sekunden für eine Liste von Fixes (Ankündigung vor dem Start).
    public static double ForecastSec(IEnumerable<(string Id, long Bytes, int Count)> fixes) => fixes.Sum(x => ExpectFix(x.Id, x.Bytes, x.Count)) / 1000;

    // ---------------------------------------------------------------- Layout der Karten
    const int Head = 150, RowH = 30, DetH = 15, CardHead = 46, Gap = 16;
    // Fehlergründe fertiger Schritte werden vollständig umgebrochen (nie »…«), laufende Zwischenstände bleiben einzeilig
    static readonly Font DetF = Theme.Ui(8f);
    const TextFormatFlags DetWrap = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;
    static int DetHOf(ScanStep s, float cardW)
    {
        var det = s.Detail;
        if (det.Length == 0) return 0;
        if (!s.Done) return DetH;
        return Math.Max(DetH, TextRenderer.MeasureText(det, DetF, new Size(Math.Max(40, (int)cardW - 62), 4000), DetWrap).Height + 3);
    }
    static int RowHOf(ScanStep s, float cardW) => RowH + DetHOf(s, cardW);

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
            var h = CardHead + idx.Sum(i => RowHOf(Steps[i], cw)) + 12;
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
            float y = r.Y + CardHead + idx.Take(k).Sum(j => RowHOf(Steps[j], r.Width));
            if (y - scrollY > Height - 60) scrollY = (int)Math.Min(contentH - Height, y - Height / 2);
            if (y - scrollY < Head + 20) scrollY = Math.Max(0, (int)y - Head - 60);
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        scrollY = Math.Clamp(scrollY - e.Delta / 2, 0, Math.Max(0, contentH - Height));
        Invalidate(); base.OnMouseWheel(e);
    }

    /// Kürzt einen Text wortweise (mit »…«), bis die Sprechblase höchstens maxH hoch ist.
    static string FitBubble(string text, int width, int maxH, Font f)
    {
        if (Deco.BubbleHeight(text, width, f) <= maxH) return text;
        var words = text.Split(' ').ToList();
        while (words.Count > 1)
        {
            words.RemoveAt(words.Count - 1);
            var t = string.Join(" ", words).TrimEnd(',', ';', ':', '–', '-', '·', ' ') + " …";
            if (Deco.BubbleHeight(t, width, f) <= maxH) return t;
        }
        return text.Length > 40 ? text[..40] + " …" : text;
    }

    static string Short(string s, int max) => s.Length <= max ? s : s[..(max - 1)].TrimEnd() + "…";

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
        var ptxt = $"{(int)Math.Floor(pct * 100)}%";
        Theme.GlowText(g, ptxt, big, Running ? Theme.Cyan : Theme.Lime, new PointF(26, 14), 8);
        float px = 34 + Theme.Measure(g, ptxt, big).Width + 22;
        using var lab = Theme.Ui(8f, FontStyle.Bold);
        using var val = Theme.Ui(13f, FontStyle.Bold);
        var elapsed = (DateTime.Now - Start).TotalSeconds;
        int doneN = Steps.Count(s => s.Done);
        void Stat(float x, string l, string v, Color c)
        {
            Txt.Draw(g, l, lab, new Point((int)x, 26), Theme.Mute);
            Txt.Draw(g, v, val, new Point((int)x - 2, 44), c);
        }
        string unit = Mode == "scan" ? "PRÜFUNGEN" : "PUNKTE";
        if (Running)
        {
            Stat(px, "VERBLEIBEND", "~ " + Theme.Dur(remain), Theme.Text);
            Stat(px + 150, "VERGANGEN", Theme.Dur(elapsed), Theme.Text);
            Stat(px + 290, unit, $"{doneN} / {Steps.Count}", Theme.Text);
        }
        else
        {
            Stat(px, "DAUER", Theme.Dur(Steps.Sum(s => s.ElapsedMs) / 1000), Theme.Text);
            Stat(px + 150, unit, $"{doneN} / {Steps.Count}", Theme.Lime);
            int err = Steps.Count(s => s.Bad), skip = Steps.Count(s => s.State == 5);
            if (err > 0) Stat(px + 290, "FEHLER", err.ToString(), Theme.Amber);
            else if (skip > 0) Stat(px + 290, "ÜBERSPRUNGEN", skip.ToString(), Theme.Mute);
        }
        Theme.Bar(g, new RectangleF(28, 102, Width - 56, 8), pct, Theme.Cyan, Theme.Magenta);
        var cur = Current;
        // Youmu kommentiert, was gerade passiert – die Blase wächst mit dem Text (bis über den Balken), sonst wird gekürzt
        float ax = px + 440, bx = ax + 70, bw = Width - 28 - bx;
        if (bw >= 220)
        {
            var mood = !Running ? (Steps.Any(s => s.Bad) ? Mascot.Mood.Worried : Mascot.Mood.Happy) : Mascot.Mood.Busy;
            using var cf2 = Theme.Ui(9f);
            int w = (int)Math.Min(bw, 560), maxH = 96 - 10;
            var text = FitBubble(Comment(cur), w, maxH, cf2);
            // Pose passend zum Blasentext (C2: staunen / verschmitzt / fröhlich)
            YoumuArt.AvatarFor(g, new RectangleF(ax, 20, 56, 56), mood == Mascot.Mood.Worried ? Theme.Amber : Theme.Cyan, mood, text, mood == Mascot.Mood.Worried ? Theme.A(Theme.Amber, 90) : default);
            int h = Math.Clamp(Deco.BubbleHeight(text, w, cf2), 62, maxH);
            Deco.Bubble(g, new RectangleF(bx, 10, w, h), text, mood == Mascot.Mood.Worried ? Theme.Amber : Theme.Cyan, 'L', cf2);
        }
        if (cur != null)
        {
            using var cf = Theme.Ui(9f);
            int right = BtnSkip.Visible ? BtnSkip.Left - 16 : Width - 28;
            Txt.Draw(g, $"{cur.Group}  ›  {cur.Name}", cf, new Rectangle(28, 118, Math.Max(50, right - 28), 20), Theme.Mute, TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter);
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

    /// Anzeigename eines Schritts (beim Umsetzen heißt ein Einzelpunkt nur »Ausführen« – dann den Aufgabentitel).
    static string Label(ScanStep s) => s.Name == "Ausführen" ? s.Group : s.Name;

    /// Satz zum aktuellen Schritt, z. B. »Suche gerade Datenmüll«.
    static string Now(ScanStep s, bool scan)
    {
        var l = scan ? (StepLine.TryGetValue(s.Name, out var x) ? x : "Prüfe " + s.Name) : "Erledige " + Short(Label(s), 70);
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
            int err = Steps.Count(s => s.Bad), skip = Steps.Count(s => s.State == 5), boot = Steps.Count(s => s.State == 6);
            var extra = (skip > 0 ? $", {skip} übersprungen" : "") + (boot > 0 ? $", {boot} wirken nach Neustart" : "");
            return Mode == "scan"
                ? (err == 0 ? $"Fertig – {Steps.Count} Prüfungen in {Theme.Dur(Steps.Sum(s => s.ElapsedMs) / 1000)}{extra}." : $"Fertig, {err} mit Fehler oder Zeitlimit{extra} (siehe Protokoll).")
                : (err == 0 ? $"Alles erledigt{extra}!" : $"Erledigt, {err} mit Fehler{extra}.");
        }
        // Die große Zahl links zeigt den Gesamtfortschritt; die Blase nur den aktuellen Punkt
        if (cur == null) return Mode == "scan" ? "Gleich geht's los …" : "Lege los …";
        int no = Steps.IndexOf(cur) + 1;
        var eff = EffMs(cur);
        bool slow = Slow(cur);
        string part = !slow && cur.LiveMs < eff
            ? $"{Math.Clamp((int)(cur.LiveMs / eff * 100), 1, 99)} %"
            : $"läuft seit {Theme.Dur(cur.LiveMs / 1000)}";
        var now = Now(cur, Mode == "scan");
        if (cur.SkipReq) return $"{now} – wird übersprungen …  ·  Punkt {no}/{Steps.Count}";
        return slow ? $"{now} – dauert etwas länger, {part}  ·  Punkt {no}/{Steps.Count}" : $"{now} … {part}  ·  Punkt {no}/{Steps.Count}";
    }

    /// Kurzer Status für Youmus Sprechblase in der Seitenleiste.
    public string Status() => Comment(Current);

    /// Wer arbeitet gerade (für Zwischenmeldungen): »Windows Update«, »Systemdatei-Prüfung« … sonst der Aufgabenname.
    static string Who(ScanStep s)
    {
        var id = s.FixId ?? "";
        return s.Key switch
        {
            "fix:wu" => "Windows Update",
            "fix:wu-drivers" => "Das Treiber-Update",
            "fix:sfc" => "Die Systemdatei-Prüfung",
            "fix:dism" => "DISM",
            "fix:virus" => "Der Virenscan",
            "fix:move" => "Der Umzug von " + Short(Label(s), 40),
            "fix:uninstall" => "Die Deinstallation von " + Short(Label(s), 40),
            _ => id.StartsWith("winget-all") ? "Die Programm-Updates" : "»" + Short(Label(s), 48) + "«"
        };
    }

    /// Zwischenmeldung für die Blase unten links: »Punkt 12 von 40 · Windows Update läuft seit 4 min – normal bis etwa 15 min«.
    public (string Text, bool Slow) ProgressLine()
    {
        var cur = Current;
        if (cur == null) return ("", false);
        int no = Steps.IndexOf(cur) + 1;
        double live = cur.LiveMs / 1000, eff = EffMs(cur) / 1000, exp = Math.Max(cur.ExpectedMs / 1000, 1);
        var head = $"Punkt {no} von {Steps.Count} · ";
        if (cur.SkipReq) return (head + "wird übersprungen …", false);
        string what = Mode == "scan" ? Now(cur, true) : $"{Who(cur)} läuft seit {Theme.Dur(live)}";
        if (Mode == "scan") what += $" (seit {Theme.Dur(live)})";
        bool fresh = cur.Note.Length > 0 && (DateTime.Now - cur.NoteAt).TotalSeconds < 90;
        if (fresh) what += ": " + Short(cur.Note, 70);
        bool slow = Slow(cur);
        string tail = live < exp * 0.9 ? $" – normal bis etwa {Theme.Dur(Math.Max(exp, eff))}"
            : !slow ? " – gleich fertig"
            : " – länger als üblich. Tut sich nichts mehr, überspringe ich den Punkt von selbst (oder du drückst »Überspringen«).";
        return (head + what + tail, slow);
    }

    // ---------------------------------------------------------------- Karte
    static void DrawIcon(Graphics g, RectangleF ic, int state, float spin)
    {
        float cx = ic.X + ic.Width / 2f, cy = ic.Y + ic.Height / 2f;
        switch (state)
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
            case 5: // übersprungen: ⏭
                {
                    using var b = new SolidBrush(Theme.A(Theme.Mute, 36)); g.FillEllipse(b, ic);
                    using var tb = new SolidBrush(Theme.Mute);
                    g.FillPolygon(tb, new[] { new PointF(cx - 4.5f, cy - 3.5f), new PointF(cx - 0.5f, cy), new PointF(cx - 4.5f, cy + 3.5f) });
                    g.FillPolygon(tb, new[] { new PointF(cx - 0.5f, cy - 3.5f), new PointF(cx + 3.5f, cy), new PointF(cx - 0.5f, cy + 3.5f) });
                    g.FillRectangle(tb, cx + 3.5f, cy - 3.5f, 1.4f, 7);
                    break;
                }
            case 6: // wartet auf Neustart: ⟳
                {
                    using var b = new SolidBrush(Theme.A(Theme.Violet, 40)); g.FillEllipse(b, ic);
                    var ar = RectangleF.Inflate(ic, -4, -4);
                    using var p = new Pen(Theme.Violet, 1.6f) { StartCap = LineCap.Round }; g.DrawArc(p, ar, -60, 290);
                    using var tb = new SolidBrush(Theme.Violet);
                    float ex = ar.X + ar.Width * 0.75f + 1, ey = ar.Y + 0.5f;
                    g.FillPolygon(tb, new[] { new PointF(ex - 3.5f, ey - 2.5f), new PointF(ex + 2.5f, ey - 1), new PointF(ex - 1, ey + 3.5f) });
                    break;
                }
            default: // Fehler / Zeitlimit: »!« gezeichnet, exakt auf der Achse der übrigen Symbole
                {
                    var c = state == 4 ? Theme.Orange : Theme.Amber;
                    using var b = new SolidBrush(Theme.A(c, 50)); g.FillEllipse(b, ic);
                    using var p = new Pen(c, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                    g.DrawLine(p, cx, ic.Y + 4f, cx, ic.Y + 9f);
                    using var db = new SolidBrush(c); g.FillEllipse(db, cx - 1.2f, ic.Y + 11f, 2.4f, 2.4f);
                    break;
                }
        }
    }

    void DrawCard(Graphics g, string grp, RectangleF r, List<int> idx)
    {
        bool active = idx.Any(i => Steps[i].State == 1), allDone = idx.All(i => Steps[i].Done);
        Theme.Glass(g, r, 12, active ? Theme.Cyan : allDone ? Theme.Lime : Theme.Mute, active);
        using var hf = Theme.Display(10.5f);
        using var cf = Theme.Ui(8.5f, FontStyle.Bold);
        var cnt = $"{idx.Count(i => Steps[i].Done)}/{idx.Count}";
        var cs = TextRenderer.MeasureText(cnt, cf);
        var title = grp.ToUpperInvariant();
        int titleW = (int)r.Width - 17 - 18 - cs.Width - 12;
        if (TextRenderer.MeasureText(title, hf).Width > titleW) title = Short(title, Math.Max(8, title.Length * titleW / Math.Max(1, TextRenderer.MeasureText(title, hf).Width)));
        if (active) Theme.GlowText(g, title, hf, Theme.Cyan, new PointF(r.X + 18, r.Y + 15), 4);
        else Txt.Draw(g, title, hf, new Point((int)r.X + 17, (int)r.Y + 13), allDone ? Theme.Lime : Theme.Text);
        Txt.Draw(g, cnt, cf, new Point((int)(r.Right - 18 - cs.Width), (int)r.Y + 16), allDone ? Theme.Lime : Theme.Mute);

        using var nf = Theme.Ui(9.5f);
        using var nfb = Theme.Ui(9.5f, FontStyle.Bold);
        using var sf = Theme.Ui(8.5f);
        using var df = Theme.Ui(8f);
        float y = r.Y + CardHead;
        foreach (var i in idx)
        {
            var s = Steps[i];
            int rh = RowHOf(s, r.Width);
            DrawIcon(g, new RectangleF(r.X + 18, y + 7, 16, 16), s.State, spin);
            var nameCol = s.State switch { 0 => Theme.Mute, 1 => Theme.Cyan, 3 => Theme.Amber, 4 => Theme.Orange, 5 => Theme.Mute, 6 => Theme.Violet, _ => Theme.Text };
            // rechts Platz für Zeit (und Balken) reservieren, Name davor mit »…« kürzen
            int reserve = 18;
            if (s.Done)
            {
                var t = s.State switch
                {
                    5 => "übersprungen",
                    4 => "Zeitlimit · " + Secs(s.ElapsedMs),
                    6 => Secs(s.ElapsedMs) + " · Neustart",
                    _ => Secs(s.ElapsedMs)
                };
                var ts = TextRenderer.MeasureText(t, sf);
                Txt.Draw(g, t, sf, new Point((int)(r.Right - 18 - ts.Width), (int)y + 8), s.State == 6 ? Theme.Violet : Theme.Dim);
                reserve += ts.Width + 12;
            }
            else if (s.State == 1)
            {
                live.Add(Rectangle.Intersect(new Rectangle((int)r.X + 10, (int)y, (int)r.Width - 20, rh), new Rectangle(0, Head, Width, Height - Head)));
                var eff = EffMs(s);
                var frac = Math.Min(0.97, s.LiveMs / Math.Max(1, eff));
                var rem = Math.Max(1, (eff - s.LiveMs) / 1000);
                var t = s.SkipReq ? "überspringe …" : Slow(s) ? $"{Theme.Dur(s.LiveMs / 1000)} …" : s.LiveMs > eff ? "gleich" : $"~{Theme.Dur(rem)}";
                var ts = TextRenderer.MeasureText(t, sf);
                Txt.Draw(g, t, sf, new Point((int)(r.Right - 18 - ts.Width), (int)y + 8), s.SkipReq ? Theme.Mute : Theme.Cyan);
                Theme.Bar(g, new RectangleF(r.Right - 18 - ts.Width - 10 - 64, y + 13, 64, 5), frac, Theme.Cyan, Theme.Magenta, false);
                reserve += ts.Width + 10 + 64 + 12;
            }
            int nameW = Math.Max(40, (int)r.Width - 44 - reserve);
            Txt.Draw(g, s.Name, s.State == 1 ? nfb : nf, new Rectangle((int)r.X + 44, (int)y, nameW, RowH), nameCol, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            var det = s.Detail;
            if (det.Length > 0)
            {
                var dc = s.State switch { 3 => Theme.A(Theme.Amber, 210), 4 => Theme.A(Theme.Orange, 210), 6 => Theme.A(Theme.Violet, 220), 1 => Theme.A(Theme.Cyan, 200), _ => Theme.Mute };
                if (s.Done) Txt.Draw(g, det, DetF, new Rectangle((int)r.X + 44, (int)y + RowH - 7, (int)r.Width - 62, rh - RowH + 4), dc, DetWrap | TextFormatFlags.Top);
                else Txt.Draw(g, det, df, new Rectangle((int)r.X + 44, (int)y + RowH - 7, (int)r.Width - 44 - 18, DetH + 2), dc, TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.Top);
            }
            y += rh;
        }
    }

    static string Secs(double ms) => ms >= 60000 ? Theme.Dur(ms / 1000) : $"{ms / 1000:0.0} s";
}
