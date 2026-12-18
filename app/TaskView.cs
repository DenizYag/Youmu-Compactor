using System.Drawing.Drawing2D;

namespace YoumuCompactor;

/// Eine Aufgabe in der einfachen Ansicht (ein Fund oder ein Bündel gleichartiger Funde).
class TaskItem
{
    public string Key = "", Title = "", Why = "", Todo = "", Kind = "", Sub = "";
    public readonly List<Finding> Members = new();
    public readonly HashSet<string> Off = new();   // abgewählte Unterpunkte (Finding-Ids)
    public long Bytes;
    public bool Checked, Expanded, ShowTech;
    public string Status = ""; public Color StatusColor = Theme.Mute;
    public string StatusMsg = "";

    /// Vom Nutzer gewählte andere Aktion je Fund (Finding-Id → Fix-Id), z. B. »Verschieben« statt »Deinstallieren«.
    public readonly Dictionary<string, string> Choice = new();
    public string PickOf(Finding m) => Choice.TryGetValue(m.Id, out var c) && m.Fixes.Any(x => x.Id == c && x.Available) ? c : m.Pick;
    public string Cat => Members.Count > 0 ? Members[0].Cat : "";
    public string IconPath => Members.Select(m => m.Icon).FirstOrDefault(p => !string.IsNullOrWhiteSpace(p)) ?? "";
    static bool IsAction(FixItem x) => !(x.Id.StartsWith("open:") || x.Id.StartsWith("run:") || x.Id.StartsWith("start-app:"));
    /// Wählbare Aktionen eines Einzelfunds (nur wenn es mehr als eine gibt, wird eine Auswahl gezeigt).
    public List<FixItem> Options => Members.Count == 1 && Kind is "auto" or "plan" or "ask" && Members[0].Pick.Length > 0
        ? Members[0].Fixes.Where(x => x.Available && IsAction(x)).GroupBy(x => x.Id).Select(g => g.First()).ToList() : new();

    public bool Checkable => Kind is "auto" or "plan" or "ask" && Ready;
    public bool Ready => Members.Any(m => m.Ready && m.Pick.Length > 0);
    public IEnumerable<Finding> Active => Members.Where(m => m.Ready && PickOf(m).Length > 0 && !Off.Contains(m.Id));
    public IEnumerable<string> FixIds => Active.Select(PickOf).Distinct();
    public bool WillRun => Checked && Checkable && Active.Any();
    public bool NeedsAdmin => Kind is "auto" or "plan" or "ask" && !Ready && Members.Any(m => m.Pick.Length > 0);
    public FixItem OpenFix => Members.SelectMany(m => m.Fixes).FirstOrDefault(x => x.Available && (x.Id.StartsWith("open:") || x.Id.StartsWith("run:") || x.Id.StartsWith("start-app:")));
    public long ActiveBytes => Members.Count > 1 ? Active.Sum(m => m.Bytes) : Bytes;
    public string Tech => string.Join("\n\n", Members.Select(m => (Members.Count > 1 ? "■ " + m.Title + "\n" : "") + (m.Detail ?? "").Replace("\r\n", "\n")).Where(x => x.Trim().Length > 0));
}

/// Gezeichnete Aufgabenliste: Abschnitte, Haken in der Zeile, Klick klappt Details auf.
class TaskList : PaintedControl
{
    public record Section(string Title, string Sub, Color Accent, string Key = "");
    public readonly List<object> Rows = new();
    public bool Locked, Compact;
    public string EmptyTitle = "", EmptyBody = "";
    public Mascot.Mood EmptyMood = Mascot.Mood.Normal;
    public event Action CheckedChanged;
    public event Action<TaskItem> KeepClicked, OpenClicked;

    int scroll, contentH;
    object hoverRow; Finding hoverMember; string hoverLink, hoverKey;
    readonly List<(RectangleF R, object Row)> layout = new();
    readonly List<(RectangleF R, TaskItem T, Finding M)> memberHits = new();
    readonly List<(RectangleF R, TaskItem T, string Link)> linkHits = new();
    readonly List<(RectangleF R, Section S)> secHits = new();
    readonly List<(RectangleF R, TaskItem T, string Fix)> chipHits = new();
    const int RowH = 60, SecH = 46, Gap = 6, MemH = 26, TextW0 = 90, IcoX = 50, IcoS2 = 30, BarW = 14;
    bool iconPending;

    // Tastatur: fokussierbare Zeilen (Aufgaben und Abschnitte mit »alle auswählen«) in Anzeigereihenfolge
    readonly List<(string Key, object Row, RectangleF R)> nav = new();
    string focusKey;
    bool showFocus, dragBar, barHover;
    int dragOff;

    public TaskList()
    {
        TabStop = true; AccessibleName = "Aufgabenliste"; AccessibleRole = AccessibleRole.List;
        FileIcons.Loaded += OnIconLoaded;
        Disposed += (_, _) => FileIcons.Loaded -= OnIconLoaded;
    }
    void OnIconLoaded()
    {
        if (iconPending || IsDisposed || !IsHandleCreated) return;
        iconPending = true;
        try { BeginInvoke(() => { iconPending = false; Invalidate(); }); } catch (Exception ex) { iconPending = false; Protokoll.Fehler("Aufgabenliste: Symbol neu zeichnen", ex); }
    }

    // ---- Kategorien: Reihenfolge nach Wichtigkeit, Symbol und Farbe je Bereich (Schlüssel wie engine/common.ps1 $script:Categories)
    public static readonly string[] CatOrder = { "cleanup", "storage", "security", "stability", "performance", "startup", "software", "gaming", "network", "windows", "hardware" };
    static readonly Dictionary<string, (string Glyph, Color C)> CatLook = new()
    {
        ["security"] = ("", Theme.Magenta), ["stability"] = ("", Theme.Orange), ["cleanup"] = ("", Theme.Cyan),
        ["storage"] = ("", Theme.Violet), ["performance"] = ("", Theme.Lime), ["startup"] = ("", Theme.Amber),
        ["software"] = ("", Theme.Violet), ["gaming"] = ("", Theme.Magenta), ["network"] = ("", Theme.Cyan),
        ["windows"] = ("", Theme.Silver), ["hardware"] = ("", Theme.Lime),
    };
    public static (string Glyph, Color C) Look(string cat) => CatLook.TryGetValue(cat ?? "", out var v) ? v : ("", Theme.Mute);
    static string KindTag(string kind) => kind switch { "auto" => "automatisch", "plan" => "umräumen", "ask" => "deine Entscheidung", "manual" => "selbst erledigen", "pending" => "nach Neustart", _ => "" };

    /// Baut die Zeilen der Aufgabenseite: je Kategorie eine Überschrift (mit »alle auswählen«), danach »Dein System« und »Behalten«.
    public static List<object> Grouped(IEnumerable<TaskItem> tasks, Func<string, string> catName, string planSub)
    {
        var rows = new List<object>();
        var all = tasks.ToList();
        var act = all.Where(t => t.Kind is not ("report" or "kept" or "pending")).ToList();
        foreach (var g in act.GroupBy(t => t.Cat).OrderBy(g => { int i = Array.IndexOf(CatOrder, g.Key); return i < 0 ? 99 : i; }).ThenBy(g => g.Key))
        {
            var items = g.ToList();
            var sub = string.Join("  ·  ", new[] { "auto", "plan", "ask", "manual" }.Select(k => (k, n: items.Count(t => t.Kind == k))).Where(x => x.n > 0).Select(x => $"{x.n} {KindTag(x.k)}"));
            if ((g.Key == "storage" || items.Any(t => t.Kind == "plan")) && !string.IsNullOrWhiteSpace(planSub)) sub += "  ·  " + planSub;
            var name = catName?.Invoke(g.Key);
            if (string.IsNullOrWhiteSpace(name)) name = g.Key.Length > 0 ? g.Key : "Sonstiges";
            rows.Add(new Section(name.ToUpperInvariant(), sub, Look(g.Key).C, "cat:" + g.Key)); rows.AddRange(items);
        }
        void Fixed(string kind, string title, string sub, Color c)
        {
            var items = all.Where(t => t.Kind == kind).ToList();
            if (items.Count == 0) return;
            rows.Add(new Section(title, sub, c, "kind:" + kind)); rows.AddRange(items);
        }
        Fixed("pending", "WARTET AUF NEUSTART", "Schon erledigt – wirkt erst nach dem nächsten Neustart. Danach prüft der Scan es neu.", Theme.Violet);
        Fixed("report", "DEIN SYSTEM", "Ausgelesene Werte zum Nachschauen – aufklappen.", Theme.Lime);
        Fixed("kept", "BEHALTEN", "Wird nicht mehr vorgeschlagen.", Theme.Dim);
        return rows;
    }

    static readonly Font TitF = Theme.Ui(10.5f, FontStyle.Bold), WhyF = Theme.Ui(9f), BodyF = Theme.Ui(9.5f), HeadF = Theme.Ui(9f, FontStyle.Bold),
        SecF = Theme.Ui(9f, FontStyle.Bold), SubF = Theme.Ui(9f), SizeF = Theme.Ui(9.5f, FontStyle.Bold), StF = Theme.Ui(9f, FontStyle.Bold),
        IcoF = Theme.Icon(11f), IcoS = Theme.Icon(9f), MemF = Theme.Ui(9f), TechF = Theme.Mono(9f), LinkF = Theme.Ui(9f, FontStyle.Bold);

    public void SetRows(IEnumerable<object> rows) { Rows.Clear(); Rows.AddRange(rows); Relayout(); }
    public void Relayout() { DoLayout(); Invalidate(); }
    public void ScrollTo(object row) { DoLayout(); var hit = layout.FirstOrDefault(x => x.Row == row); if (hit.Row != null) { scroll = Math.Clamp((int)hit.R.Y - 60, 0, Math.Max(0, contentH - Height)); Invalidate(); } }

    int TextWidth => Width - 14 - TextW0 - 24;

    static int Measure(string s, Font f, int w) => string.IsNullOrWhiteSpace(s) ? 0 : TextRenderer.MeasureText(s, f, new Size(w, 10000), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;

    // ---- doppelte Texte: gleich (ohne Groß/Klein, Leerraum, Schlusspunkt) oder einer steckt ganz im anderen
    static string Norm(string s) => System.Text.RegularExpressions.Regex.Replace((s ?? "").Trim().ToLowerInvariant(), @"\s+", " ").TrimEnd('.', '!', ' ', '…');
    static bool Within(string inner, string outer) { var a = Norm(inner); var b = Norm(outer); return a.Length > 0 && b.Length > 0 && b.Contains(a); }
    public static bool Dup(string a, string b) => Within(a, b) || Within(b, a);
    /// Kerntext des Untertitels in der Zeile (ohne »n Punkte ·«).
    static string SubCore(TaskItem t) => t.Members.Count > 1 ? FirstLine(t.Why) : t.Sub.Length > 0 ? FirstLine(t.Sub) : FirstLine(t.Kind == "manual" && t.Todo.Length > 0 ? t.Todo : t.Why);
    /// Steht der Untertitel schon vollständig in einem aufgeklappten Textblock, wird er ausgeblendet.
    bool SubRepeated(TaskItem t) => t.Expanded && t.Members.Count <= 1 && Blocks(t).Any(b => b.Head is "WARUM" or "WAS PASSIERT" or "SO GEHT'S" && Within(SubCore(t), b.Text));

    IEnumerable<(string Head, string Text, Color C, Font F)> Blocks(TaskItem t)
    {
        if (t.StatusMsg.Length > 0) yield return (t.StatusColor == Theme.Red ? "FEHLER" : "ERGEBNIS", t.StatusMsg, t.StatusColor, BodyF);
        string sub = SubCore(t);
        // Textblock, der nur den Untertitel wiederholt, entfällt
        bool Show(string s) => !string.IsNullOrWhiteSpace(s) && !Within(s, sub);
        if (t.Kind == "report") { }
        else if (t.Kind == "manual")
        {
            string todo = t.Todo ?? "", why = t.Why ?? "";
            if (Dup(todo, why)) { todo = Norm(todo).Length >= Norm(why).Length ? todo : why; why = ""; }
            if (todo.Trim().Length > 0) yield return ("SO GEHT'S", todo, Theme.Amber, BodyF);   // Anleitung immer zeigen
            if (Show(why)) yield return ("WARUM", why, Theme.Mute, BodyF);
        }
        else if (Show(t.Why)) yield return (t.Kind == "ask" ? "WARUM" : "WAS PASSIERT", t.Why, Theme.Mute, BodyF);
        if (t.Kind != "kept" && t.Members.Any(m => m.Pick.StartsWith("winget")) && !(t.Why ?? "").Contains("Daten bleiben"))
            yield return ("GUT ZU WISSEN", UpdateNote, Theme.Cyan, BodyF);
        if (t.NeedsAdmin) yield return ("HINWEIS", "Braucht Adminrechte: App schließen, neu öffnen und die Windows-Abfrage mit »Ja« bestätigen.", Theme.Amber, BodyF);
        if (t.ShowTech) yield return ("TECHNISCHE DETAILS", t.Tech, Theme.Dim, TechF);
    }

    /// Fund 6: Was passiert bei einem Programm-Update?
    public const string UpdateNote = "Ein Update ersetzt die alte Version an Ort und Stelle – es bleibt keine zweite Kopie liegen. Einstellungen, Spielstände und gespeicherte Daten bleiben erhalten.";

    public static List<(string K, string V, string R, string Tip)> ReportRows(TaskItem t) =>
        (t.Todo ?? "").Split('\n').Select(l => l.Split('|')).Where(p => p.Length >= 3)
            .Select(p => (p[0].Trim(), p[1].Trim(), p[2].Trim(), p.Length > 3 ? p[3].Replace(" ¶ ", "\n").Trim() : "")).ToList();
    public static Color RateColor(string r) => r switch { "optimal" => Theme.Lime, "gut" => Theme.Cyan, "optimierbar" => Theme.Amber, "schlecht" => Theme.Red, _ => Theme.Mute };
    static readonly Font RateF = Theme.Ui(9f, FontStyle.Bold), RowKF = Theme.Ui(9.5f), RowVF = Theme.Ui(9.5f, FontStyle.Bold);
    int RowHeight((string K, string V, string R, string Tip) r, int w) => 30 + (r.Tip.Length > 0 && r.R != "optimal" ? Measure("→ " + r.Tip, WhyF, w - 24) + 6 : 0);

    int ExpandedHeight(TaskItem t)
    {
        int h = 4, w = TextWidth;
        if (t.Kind == "report") h += ReportRows(t).Sum(r => RowHeight(r, w)) + 12;
        foreach (var b in Blocks(t)) if (!string.IsNullOrWhiteSpace(b.Text)) h += 18 + Measure(b.Text, b.F, w) + 10;
        if (t.Options.Count >= 2) h += 18 + 36;
        if (t.Members.Count > 1) h += 20 + t.Members.Count * MemH + 8;
        h += Compact ? 6 : 36;
        return h;
    }

    readonly Dictionary<Section, int> secCount = new();
    readonly Dictionary<Section, List<TaskItem>> secItems = new();
    void DoLayout()
    {
        layout.Clear(); nav.Clear(); secCount.Clear(); secItems.Clear(); int y = 4;
        Section cur = null;
        foreach (var r in Rows) { if (r is Section sc) { cur = sc; secCount[sc] = 0; secItems[sc] = new(); } else if (cur != null) { secCount[cur]++; secItems[cur].Add((TaskItem)r); } }
        foreach (var r in Rows)
        {
            RectangleF rect;
            if (r is Section s) { int h = SecH + (string.IsNullOrEmpty(s.Sub) ? 0 : 18); rect = new RectangleF(0, y, Width - BarW, h); y += h; }
            else { var t = (TaskItem)r; int h = RowH + (t.Expanded ? ExpandedHeight(t) : 0); rect = new RectangleF(0, y, Width - BarW, h); y += h + Gap; }
            layout.Add((rect, r));
            if (r is TaskItem || HasSectionCheck((Section)r)) nav.Add((KeyOf(r), r, rect));
        }
        contentH = y + 10;
        scroll = Math.Clamp(scroll, 0, Math.Max(0, contentH - Height));
    }

    protected override void OnResize(EventArgs e) { DoLayout(); base.OnResize(e); }
    protected override void OnMouseWheel(MouseEventArgs e) { scroll = Math.Clamp(scroll - e.Delta / 2, 0, Math.Max(0, contentH - Height)); Invalidate(); }

    RectangleF Shift(RectangleF r) => new(r.X, r.Y - scroll, r.Width, r.Height);

    // ---- Rollbalken: sichtbare Spur und Griff, ziehbar; Klick in die Spur blättert eine Seite
    bool BarVisible => contentH > Height;
    RectangleF Thumb()
    {
        float h = Math.Max(30, Height * (float)Height / contentH);
        return new RectangleF(Width - 10, (Height - h) * scroll / Math.Max(1, contentH - Height), 8, h);
    }
    void ScrollToThumb(int mouseY)
    {
        float free = Height - Thumb().Height;
        scroll = Math.Clamp((int)((mouseY - dragOff) / Math.Max(1, free) * (contentH - Height)), 0, Math.Max(0, contentH - Height));
        Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e) { dragBar = false; base.OnMouseUp(e); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.Location;
        if (dragBar) { ScrollToThumb(p.Y); return; }
        bool onBar = BarVisible && p.X >= Width - BarW;
        if (onBar != barHover) { barHover = onBar; Invalidate(); }
        var mh = memberHits.FirstOrDefault(x => x.R.Contains(p)); var lh = linkHits.FirstOrDefault(x => x.R.Contains(p));
        var row = layout.FirstOrDefault(x => x.Row is TaskItem && Shift(x.R).Contains(p)).Row;
        var sh = secHits.FirstOrDefault(x => x.R.Contains(p)); var ch = chipHits.FirstOrDefault(x => x.R.Contains(p));
        string key = sh.S != null ? "sec:" + sh.S.Key : ch.T != null ? "chip:" + ch.T.Key + "|" + ch.Fix : null;
        if (row != hoverRow || mh.M != hoverMember || lh.Link != hoverLink || key != hoverKey) { hoverRow = row; hoverMember = mh.M; hoverLink = lh.Link; hoverKey = key; Invalidate(); }
        Cursor = row != null || key != null ? Cursors.Hand : Cursors.Default;
    }
    protected override void OnMouseLeave(EventArgs e) { barHover = false; hoverRow = null; hoverMember = null; hoverLink = null; hoverKey = null; Invalidate(); }

    /// Zustand des »alle auswählen«-Hakens: -1 = nichts wählbar, 0 = keine, 1 = teilweise, 2 = alle.
    int SecState(Section s)
    {
        if (!secItems.TryGetValue(s, out var items)) return -1;
        var c = items.Where(t => t.Checkable).ToList();
        if (c.Count == 0) return -1;
        int on = c.Count(t => t.Checked && t.Active.Any());
        return on == 0 ? 0 : on == c.Count ? 2 : 1;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        var p = e.Location;
        showFocus = false;
        if (BarVisible && p.X >= Width - BarW)
        {
            var th = Thumb();
            if (th.Contains(p)) { dragBar = true; dragOff = p.Y - (int)th.Y; }
            else { scroll = Math.Clamp(scroll + (p.Y < th.Y ? -Height : Height), 0, Math.Max(0, contentH - Height)); Invalidate(); }
            return;
        }
        var under = layout.FirstOrDefault(x => Shift(x.R).Contains(p)).Row;
        if (under != null && nav.FindIndex(x => x.Row == under) is var ni and >= 0) focusKey = nav[ni].Key;   // Tastatur macht dort weiter, wo geklickt wurde
        var sh = secHits.FirstOrDefault(x => x.R.Contains(p));
        if (sh.S != null)
        {
            ToggleSection(sh.S);
            Invalidate(); return;
        }
        var ch = chipHits.FirstOrDefault(x => x.R.Contains(p));
        if (ch.T != null)
        {
            if (!Locked && ch.T.Members.Count == 1)
            {
                var m = ch.T.Members[0];
                if (ch.Fix == m.Pick) ch.T.Choice.Remove(m.Id); else ch.T.Choice[m.Id] = ch.Fix;
                CheckedChanged?.Invoke();
            }
            Invalidate(); return;
        }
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
        if (p.X < r.X + IcoX - 2 && p.Y < r.Y + RowH)
        {
            ToggleChecked(t);
            Invalidate(); return;
        }
        if (p.Y < r.Y + RowH) ToggleExpanded(t);
    }

    // ---- Aktionen einer Zeile: Maus und Tastatur rufen dieselben Methoden
    void ToggleSection(Section s)
    {
        if (Locked || !secItems.TryGetValue(s, out var items)) return;
        bool all = SecState(s) == 2;
        foreach (var it in items.Where(x => x.Checkable)) { it.Checked = !all; if (it.Checked && !it.Active.Any()) it.Off.Clear(); }
        CheckedChanged?.Invoke();
    }
    void ToggleChecked(TaskItem t)
    {
        if (!t.Checkable || Locked) return;
        t.Checked = !t.Checked; if (t.Checked && !t.Active.Any()) t.Off.Clear();
        CheckedChanged?.Invoke();
    }
    void ToggleExpanded(TaskItem t) { t.Expanded = !t.Expanded; Relayout(); }

    // ---- Tastatur: auf/ab, Bild auf/ab, Pos1/Ende wählen die Zeile; Leertaste hakt an, Enter klappt auf
    static string KeyOf(object row) => row is Section s ? "s:" + s.Key : "t:" + ((TaskItem)row).Key;
    bool HasSectionCheck(Section s) => s.Key.StartsWith("cat:") && SecState(s) >= 0;

    /// Index der Zeile, die nach der Taste fokussiert wird (-1 = es gibt keine Zeile). `tops` = Oberkanten der Zeilen von oben nach unten,
    /// `sicht` = Höhe des sichtbaren Bereichs; Bild auf/ab springt eine Sicht weit, mindestens aber eine Zeile.
    public static int Ziel(IReadOnlyList<float> tops, int aktuell, Keys taste, float sicht)
    {
        int n = tops.Count;
        if (n == 0) return -1;
        if (aktuell < 0 || aktuell >= n) return taste == Keys.End ? n - 1 : 0;
        int z = taste switch
        {
            Keys.Down => aktuell + 1,
            Keys.Up => aktuell - 1,
            Keys.Home => 0,
            Keys.End => n - 1,
            Keys.PageDown => Math.Max(aktuell + 1, Enumerable.Range(0, n).Last(i => tops[i] <= tops[aktuell] + sicht)),
            Keys.PageUp => Math.Min(aktuell - 1, Enumerable.Range(0, n).First(i => tops[i] >= tops[aktuell] - sicht)),
            _ => aktuell,
        };
        return Math.Clamp(z, 0, n - 1);
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.Modifiers) == 0 && keyData is Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End or Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Modifiers != Keys.None) return;
        int cur = nav.FindIndex(x => x.Key == focusKey);
        if (e.KeyCode is Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End)
        {
            int z = Ziel(nav.Select(x => x.R.Y).ToList(), cur, e.KeyCode, Math.Max(1, Height - RowH));
            if (z >= 0) { focusKey = nav[z].Key; ZeigeFokus(); }
        }
        else if (e.KeyCode is Keys.Space or Keys.Enter && cur >= 0)
        {
            var row = nav[cur].Row;
            if (row is Section s) ToggleSection(s);
            else if (e.KeyCode == Keys.Space) ToggleChecked((TaskItem)row);
            else ToggleExpanded((TaskItem)row);
            ZeigeFokus();
        }
        else return;
        e.Handled = e.SuppressKeyPress = true;
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        if (nav.Count > 0 && nav.FindIndex(x => x.Key == focusKey) < 0) focusKey = nav[0].Key;
        showFocus = MouseButtons == MouseButtons.None;
        ZeigeFokus();
    }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    /// Scrollt die fokussierte Zeile in den Sichtbereich (ist sie höher als der Bereich, bleibt ihr Anfang sichtbar).
    void ZeigeFokus()
    {
        showFocus = true;
        int i = nav.FindIndex(x => x.Key == focusKey);
        if (i >= 0)
        {
            var r = nav[i].R;
            if (r.Y - 4 < scroll) scroll = (int)r.Y - 4;
            else if (r.Bottom + 4 > scroll + Height) scroll = Math.Min((int)r.Y - 4, (int)r.Bottom + 4 - Height);
            scroll = Math.Clamp(scroll, 0, Math.Max(0, contentH - Height));
        }
        Invalidate();
    }

    /// Fokusrahmen nur, solange die Liste den Fokus hat und zuletzt die Tastatur benutzt wurde.
    bool HasFocusRing(object row) => Focused && showFocus && KeyOf(row) == focusKey;
    static void FocusRing(Graphics g, RectangleF r)
    {
        using var fp = Theme.Round(RectangleF.Inflate(r, -1, -1), 10);
        using var pen = new Pen(Theme.Cyan, 2f); g.DrawPath(pen, fp);
    }

    void Check(Graphics g, RectangleF cb, bool on, bool hov, float rad = 6, bool partial = false)
    {
        using var cp = Theme.Round(cb, rad);
        if (partial && !on)
        {
            using (var pp = new Pen(Theme.Cyan, 1.6f)) g.DrawPath(pp, cp);
            var inner = RectangleF.Inflate(cb, -cb.Width * 0.27f, -cb.Height * 0.27f);
            using var ip = Theme.Round(inner, Math.Max(1.5f, rad * 0.5f));
            using var gb = new LinearGradientBrush(inner, Theme.Cyan, Theme.Magenta, 45f); g.FillPath(gb, ip);
        }
        else if (on)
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
        memberHits.Clear(); linkHits.Clear(); secHits.Clear(); chipHits.Clear();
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
                // Anzahl mit Abstand und in der Neonfarbe der Kategorie (Grau war auf dem Hintergrund kaum lesbar)
                int cx = (int)r.X + 12 + TextRenderer.MeasureText(s.Title, SecF).Width + 10;
                Txt.Draw(g, cnt.ToString(), SecF, new Point(cx, (int)r.Y + 21), s.Accent);
                long sbytes = s.Key.StartsWith("cat:") && secItems.TryGetValue(s, out var sit) ? sit.Sum(t => t.ActiveBytes) : 0;
                if (sbytes > 0) Txt.Draw(g, "·  " + Theme.Fmt(sbytes), SecF, new Point(cx + TextRenderer.MeasureText(cnt.ToString(), SecF).Width + 4, (int)r.Y + 21), Theme.Cyan);
                int st = s.Key.StartsWith("cat:") ? SecState(s) : -1;
                if (st >= 0)
                {
                    bool sh = hoverKey == "sec:" + s.Key;
                    var scb = new RectangleF(r.Right - 39, r.Y + 18, 18, 18);
                    const string lbl = "alle auswählen";
                    int lw = TextRenderer.MeasureText(lbl, SubF).Width;
                    Txt.Draw(g, lbl, SubF, new Rectangle((int)scb.X - lw - 6, (int)scb.Y, lw + 2, 18), sh ? Theme.Cyan : Theme.Mute, TextFormatFlags.VerticalCenter);
                    Check(g, scb, st == 2, sh, 5, st == 1);
                    secHits.Add((new RectangleF(scb.X - lw - 10, scb.Y - 4, lw + 34, 26), s));
                }
                if (!string.IsNullOrEmpty(s.Sub)) Txt.Draw(g, s.Sub, SubF, new Rectangle((int)r.X + 12, (int)r.Y + 40, (int)r.Width - 20, 18), Theme.Mute, TextFormatFlags.EndEllipsis);
                if (HasFocusRing(row)) FocusRing(g, r);
                continue;
            }
            var t = (TaskItem)row;
            bool hov = row == hoverRow, kept = t.Kind == "kept";
            using (var p = Theme.Round(r, 10))
            {
                using var fb = new SolidBrush(t.Expanded ? Theme.Surface2 : hov ? Theme.Hover : Theme.Surface); g.FillPath(fb, p);
                if (t.Expanded) { using var bp = new Pen(Theme.A(Theme.Cyan, 140), 1.2f); g.DrawPath(bp, p); }
            }
            if (HasFocusRing(row)) FocusRing(g, r);
            var cb = new RectangleF(r.X + 16, r.Y + RowH / 2 - 11, 22, 22);
            if (t.Checkable) Check(g, cb, t.Checked && t.Active.Any(), hov);
            else
            {
                var (glyph, gc) = t.Kind switch { "manual" => ("", Theme.Amber), "pending" => ("\uE72C", Theme.Violet), "report" => ("", Theme.Lime), "kept" => ("", Theme.Dim), _ => ("", Theme.Dim) };
                Txt.Draw(g, glyph, IcoF, Rectangle.Round(cb), gc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            // echtes Programm-/Ordnersymbol (im Hintergrund geladen), sonst Symbol der Kategorie
            {
                var ir = new RectangleF(r.X + IcoX, r.Y + RowH / 2f - IcoS2 / 2f, IcoS2, IcoS2);
                var (cg, cc) = Look(t.Cat);
                using (var tp = Theme.Round(ir, 8)) { using var tb = new SolidBrush(Theme.A(cc, kept ? 14 : 26)); g.FillPath(tb, tp); using var tpen = new Pen(Theme.A(cc, kept ? 40 : 70)); g.DrawPath(tpen, tp); }
                var bmp = FileIcons.Get(t.IconPath);
                if (bmp != null)
                {
                    var im = g.InterpolationMode; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    var dr = RectangleF.Inflate(ir, -3, -3);
                    if (kept) { using var ia = new System.Drawing.Imaging.ImageAttributes(); ia.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.45f }); g.DrawImage(bmp, Rectangle.Round(dr), 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia); }
                    else g.DrawImage(bmp, dr);
                    g.InterpolationMode = im;
                }
                else Txt.Draw(g, cg, IcoF, Rectangle.Round(ir), kept ? Theme.Dim : cc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            int right = 18, tx = TextW0;
            long bytes = t.ActiveBytes;
            string size = bytes > 0 ? Theme.Fmt(bytes) : "";
            int sw = size.Length > 0 ? TextRenderer.MeasureText(size, SizeF).Width + 8 : 0;
            int stw = t.Status.Length > 0 ? TextRenderer.MeasureText(t.Status, StF).Width + 12
                : t.NeedsAdmin ? 112 : KindTag(t.Kind) is { Length: > 0 } kt ? TextRenderer.MeasureText(kt, StF).Width + 12 : 0;
            int w2 = (int)r.Width - tx - right - Math.Max(sw, stw) - 22;
            Txt.Draw(g, t.Title, TitF, new Rectangle((int)r.X + tx, (int)r.Y + 10, w2, 22), kept ? Theme.Dim : Theme.Text, TextFormatFlags.EndEllipsis);
            int on = t.Active.Count();
            var sub = t.Members.Count > 1 ? $"{(on < t.Members.Count(m => m.Ready) ? $"{on} von {t.Members.Count}" : t.Members.Count.ToString())} Punkte · {FirstLine(t.Why)}" : SubRepeated(t) ? "" : SubCore(t);
            // gewählte andere Aktion (z. B. »Verschieben« statt »Deinstallieren«) im Untertitel sichtbar machen
            if (t.Members.Count == 1 && t.PickOf(t.Members[0]) != t.Members[0].Pick && t.Members[0].Fixes.FirstOrDefault(x => x.Id == t.PickOf(t.Members[0])) is { } alt)
                sub = "Gewählt: " + alt.Label + (sub.Length > 0 ? "  ·  " + sub : "");
            Txt.Draw(g, sub, WhyF, new Rectangle((int)r.X + tx, (int)r.Y + 33, w2, 18), kept ? Theme.Dim : Theme.Mute, TextFormatFlags.EndEllipsis);
            if (size.Length > 0) Txt.Draw(g, size, SizeF, new Rectangle((int)r.Right - right - 22 - sw, (int)r.Y + 10, sw, 22), kept ? Theme.Dim : Theme.Cyan, TextFormatFlags.Right);
            if (t.Status.Length > 0) Txt.Draw(g, t.Status, StF, new Rectangle((int)r.Right - right - 22 - stw, (int)r.Y + 33, stw, 18), t.StatusColor, TextFormatFlags.Right);
            else if (t.NeedsAdmin) Txt.Draw(g, "Admin nötig", StF, new Rectangle((int)r.Right - right - 122, (int)r.Y + 33, 100, 18), Theme.Dim, TextFormatFlags.Right);
            else if (KindTag(t.Kind) is { Length: > 0 } tag) Txt.Draw(g, tag, StF, new Rectangle((int)r.Right - right - 172, (int)r.Y + 33, 150, 18), Theme.Dim, TextFormatFlags.Right);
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
            if (t.Options is { Count: >= 2 } opts)
            {
                // Auswahl der Aktion, z. B. »Deinstallieren (empfohlen)« / »Nach D:\Spiele verschieben«
                Txt.Draw(g, "WAS SOLL PASSIEREN?", HeadF, new Point(x, y + 4), Theme.Cyan); y += 18;
                var m0 = t.Members[0]; string cur = t.PickOf(m0);
                int ox = x;
                foreach (var o in opts)
                {
                    string label = o.Label + (o.Id == m0.Pick ? "  (empfohlen)" : "");
                    int w = TextRenderer.MeasureText(label, LinkF).Width + 34;
                    if (ox > x && ox + w > x + tw) break;   // passt nicht mehr in die Zeile
                    var cr = new RectangleF(ox - 4, y + 4, w, 26);
                    bool sel = o.Id == cur, chov = hoverKey == "chip:" + t.Key + "|" + o.Id;
                    using (var cp = Theme.Round(cr, 13))
                    {
                        using var cbr = new SolidBrush(sel ? Theme.A(Theme.Cyan, 40) : chov ? Theme.Hover : Theme.Surface); g.FillPath(cbr, cp);
                        using var cpen = new Pen(sel ? Theme.Cyan : chov ? Theme.A(Theme.Cyan, 150) : Theme.Line, sel ? 1.4f : 1f); g.DrawPath(cpen, cp);
                    }
                    var dot = new RectangleF(ox + 6, y + 12, 10, 10);
                    if (sel) { using var db = new LinearGradientBrush(dot, Theme.Cyan, Theme.Magenta, 45f); g.FillEllipse(db, dot); }
                    else { using var dp = new Pen(Theme.Mute, 1.2f); g.DrawEllipse(dp, dot); }
                    Txt.Draw(g, label, LinkF, new Rectangle(ox + 22, (int)cr.Y, w - 24, 26), sel ? Theme.Cyan : Theme.Text, TextFormatFlags.VerticalCenter);
                    chipHits.Add((cr, t, o.Id));
                    ox += w + 8;
                }
                y += 36;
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
        if (BarVisible)
        {
            using (var tp = Theme.Round(new RectangleF(Width - 10, 2, 8, Height - 4), 4)) { using var tb = new SolidBrush(Theme.A(Theme.Line, 130)); g.FillPath(tb, tp); }
            using var sp = Theme.Round(Thumb(), 4);
            using var sb = new SolidBrush(Theme.A(Theme.Cyan, dragBar || barHover ? 230 : 160)); g.FillPath(sb, sp);
        }
    }

    static string FirstLine(string s) => (s ?? "").Split('\n')[0].Trim();
}

/// Bestätigung vor dem Ausführen: alles aufgelistet, jede Aufgabe und jeder Unterpunkt abwählbar.
class FixConfirm : Form
{
    readonly TaskList list = new() { Dock = DockStyle.Fill, Compact = true };
    readonly NeonButton go = new("Los geht's", true) { Width = 200, Glyph = "" };
    readonly NeonButton no = new("Abbrechen") { Width = 140 };
    readonly List<TaskItem> items;
    readonly string footer;
    readonly Panel head = new() { Dock = DockStyle.Top, Height = 112, BackColor = Theme.Surface };

    public static bool Ask(IWin32Window owner, List<TaskItem> items, string footer)
    {
        // Stand merken, damit »Abbrechen« nichts verändert
        var snap = items.ToDictionary(t => t, t => (t.Checked, Off: t.Off.ToList(), t.Expanded, Choice: t.Choice.ToList()));
        foreach (var t in items) t.Expanded = false;
        using var d = new FixConfirm(items, footer, Mass.Arbeitsbereich(owner));
        bool ok = d.ShowDialog(owner) == DialogResult.OK;
        foreach (var (t, s) in snap)
        {
            t.Expanded = s.Expanded;
            if (ok) continue;
            t.Checked = s.Checked; t.Off.Clear(); foreach (var o in s.Off) t.Off.Add(o);
            t.Choice.Clear(); foreach (var c in s.Choice) t.Choice[c.Key] = c.Value;
        }
        return ok && items.Any(t => t.WillRun);
    }

    FixConfirm(List<TaskItem> items, string footer, Rectangle arbeitsbereich)
    {
        this.items = items; this.footer = footer;
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
        BackColor = Theme.Surface; Font = Theme.Ui(10f); KeyPreview = true;
        Size = Mass.Begrenzen(new Size(900, 740), arbeitsbereich); Padding = new Padding(26, 18, 26, 18);   // Liste rollt selbst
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
            Txt.Draw(g, "Klick auf eine Zeile zeigt die einzelnen Punkte. Ohne Maus: Pfeiltasten wählen, Leertaste hakt an, Enter klappt auf.", sf, new Rectangle(2, 50, (int)Math.Max(200, br.X - 20), 40), Theme.Mute, TextFormatFlags.WordBreak);
            Deco.Divider(g, 0, head.Width, head.Height - 8, Theme.Cyan);
        };
        var foot = new Panel { Dock = DockStyle.Bottom, Height = 110, BackColor = Theme.Surface };
        var note = new Label { Text = footer, ForeColor = Theme.Mute, Font = Theme.Ui(9f), Dock = DockStyle.Fill, Padding = new Padding(0, 10, 0, 0) };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 50, FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Surface };
        no.TabIndex = 0; go.TabIndex = 1; list.TabIndex = 0; foot.TabIndex = 1;   // Reihenfolge wie sichtbar: Liste, Abbrechen, Los geht's
        go.Click += (_, _) => Zustimmen();
        no.Click += (_, _) => Abbrechen();
        bar.Controls.Add(go); bar.Controls.Add(no);
        foot.Controls.Add(note); foot.Controls.Add(bar);
        Controls.Add(list); Controls.Add(foot); Controls.Add(head);
        KeyDown += OnTaste;
        // Beim Öffnen steht der Fokus auf »Abbrechen«: Enter startet nie versehentlich die Änderungen
        Shown += (_, _) => no.Focus();
        Win.Round(this);
        Refresh2();
    }

    void Zustimmen() { if (!go.Enabled) return; DialogResult = DialogResult.OK; Close(); }
    void Abbrechen() { DialogResult = DialogResult.Cancel; Close(); }

    /// Esc bricht ab. Enter/Leertaste lösen nur den Knopf aus, der gerade den Fokus hat; in der Liste gelten sie für die Zeile.
    void OnTaste(object sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { Abbrechen(); e.Handled = true; }
        else if (e.Modifiers == Keys.None && e.KeyCode is Keys.Enter or Keys.Space && ActiveControl is NeonButton b)
        {
            if (b == go) Zustimmen(); else Abbrechen();
            e.Handled = e.SuppressKeyPress = true;
        }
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
