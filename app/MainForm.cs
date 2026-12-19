using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace YoumuCompactor;

public partial class MainForm : Form
{
    static readonly string WorkDir = AppPaths.WorkDir;
    static readonly string EngineDir = Path.Combine(WorkDir, "engine");

    List<Finding> findings = new();
    readonly Dictionary<string, (string Name, int Score, int Issues)> cats = new();
    readonly Dictionary<string, FixResult> fixResults = new();
    int overall = -1;
    Process engine;
    bool busy, cancelled;
    string engineMode;
    Action engineDone;
    bool gotDone;

    readonly TitleBar title;
    LeafStorm storm;
    readonly NavBar nav = new();
    readonly Mascot youmu = new();
    readonly Panel host = new() { Dock = DockStyle.Fill, BackColor = Theme.Bg };
    readonly OverviewView overview = new() { Dock = DockStyle.Fill };
    readonly ScanView scanView = new() { Dock = DockStyle.Fill };
    readonly BackdropPanel resultsPage = new() { Style = 1, Dock = DockStyle.Fill, Padding = new Padding(28, 22, 28, 20) };
    readonly BackdropPanel sensorsPage = new() { Style = 3, Dock = DockStyle.Fill, Padding = new Padding(28, 22, 28, 20) };
    readonly BackdropPanel undoPage = new() { Style = 4, Dock = DockStyle.Fill, Padding = new Padding(28, 22, 28, 20) };
    readonly BackdropPanel logPage = new() { Style = 5, Dock = DockStyle.Fill, Padding = new Padding(28, 22, 28, 20) };
    readonly Dictionary<string, Control> pages = new();
    readonly Toast toast = new();
    readonly System.Windows.Forms.Timer statusTimer = new() { Interval = 300 };

    readonly NeonButton btnFix = new("Erledigen", true) { Width = 230, Glyph = "\uE73E" };
    readonly ListView lvUndo = new();
    readonly TextBox txtLog = new();
    readonly EmptyState logEmpty = new() { Title = "NOCH KEINE EINTRÄGE", Body = "Noch keine Einträge. Starte einen Scan, dann steht hier, was passiert.", Mood = Mascot.Mood.Happy };
    readonly NeonButton btnUndo = new("Rückgängig machen", true) { Width = 220, Glyph = "\uE7A7" };
    readonly EmptyState undoEmpty = new() { Title = "NOCH NICHTS ZURÜCKZUNEHMEN", Body = "Noch nichts geändert. Was ich ändere, landet hier – ein Klick und es ist zurück.", Mood = Mascot.Mood.Happy, Visible = false };
    string page = "overview";
    readonly TaskList taskList = new() { Dock = DockStyle.Fill };
    readonly BackdropPanel resHead = new() { Dock = DockStyle.Top, Height = 64 };
    List<TaskItem> tasks = new();
    readonly Dictionary<string, (string Title, string Why)> groupText = new();
    string planSub = "";
    static readonly string KeepFile = AppPaths.In("keep.json");

    public MainForm()
    {
        Text = "Youmu Compactor";
        FormBorderStyle = FormBorderStyle.None;
        var (start, minimum) = StartGroesse(Screen.FromPoint(Cursor.Position).WorkingArea);
        Size = start; MinimumSize = minimum;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Ui(9.5f);
        Padding = new Padding(4);
        DoubleBuffered = true;
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch (Exception ex) { Protokoll.Fehler("Start: Fenstersymbol", ex); }
        Win.Round(this);
        title = new TitleBar(this) { Badge = Program.IsAdmin ? "ADMIN" : "EINGESCHRÄNKT" };

        BuildLayout();
        ExtractEngine();
        LoadLastReport();
        SensorHost.EnsureAsync();
        statusTimer.Tick += (_, _) => UpdateLiveStatus();
        LocationChanged += (_, _) => { if (WindowState != FormWindowState.Maximized) { var s = Screen.FromHandle(Handle); MaximizedBounds = new Rectangle(s.WorkingArea.X - s.Bounds.X, s.WorkingArea.Y - s.Bounds.Y, s.WorkingArea.Width, s.WorkingArea.Height); } };
        Resize += (_, _) => { Padding = WindowState == FormWindowState.Maximized ? new Padding(0) : new Padding(4); };
        FormClosing += (_, _) => { try { if (engine is { HasExited: false }) engine.Kill(true); } catch (Exception ex) { Protokoll.Fehler("Schließen: Engine beenden", ex); } SensorHost.Shutdown(); };
    }

    /// Wunschgröße 1440 x 920 (mindestens 1100 x 720), nie größer als der Arbeitsbereich des Bildschirms (ohne Taskleiste).
    internal static (Size Start, Size Minimum) StartGroesse(Rectangle arbeitsbereich) =>
        (new Size(Math.Min(1440, arbeitsbereich.Width), Math.Min(920, arbeitsbereich.Height)),
         new Size(Math.Min(1100, arbeitsbereich.Width), Math.Min(720, arbeitsbereich.Height)));

    /// Die Versionsnummer der App; einzige Quelle ist die Version im Projekt (wie Datei- und Produktversion der exe).
    internal static string VersionNr => typeof(MainForm).Assembly.GetName().Version!.ToString(3);

    /// Schreibt die eingebettete Anleitung als Datei (Standard: Ordner für temporäre Dateien des Nutzers) und gibt den Pfad zurück.
    internal static string AnleitungSchreiben(string ordner = null)
    {
        ordner ??= Path.Combine(Path.GetTempPath(), "YoumuCompactor");
        using var quelle = typeof(MainForm).Assembly.GetManifestResourceStream("Anleitung.html") ?? throw new FileNotFoundException("Anleitung.html ist nicht eingebettet");
        Directory.CreateDirectory(ordner);
        var datei = Path.Combine(ordner, "Anleitung.html");
        using (var ziel = File.Create(datei)) quelle.CopyTo(ziel);
        return datei;
    }

    void AnleitungOeffnen()
    {
        try { Process.Start(new ProcessStartInfo(AnleitungSchreiben()) { UseShellExecute = true }); }
        catch (Exception ex)
        {
            Protokoll.Fehler("Anleitung öffnen", ex);
            FehlerZeigen(new FehlerText("Anleitung nicht geöffnet", "Die Anleitung ließ sich nicht im Browser öffnen.\n\nWas tun: Prüfen, ob ein Standardbrowser eingestellt ist, und es erneut versuchen. Näheres steht im Protokoll."));
        }
    }

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.Style |= 0x20000 | 0x80000; return cp; } // Minimieren über Taskleiste
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == 0x84 && WindowState == FormWindowState.Normal) // WM_NCHITTEST: Ränder zum Größe-Ändern
        {
            var p = PointToClient(new Point((short)(m.LParam.ToInt64() & 0xFFFF), (short)((m.LParam.ToInt64() >> 16) & 0xFFFF))); // vorzeichenbehaftet: Monitore links/oberhalb
            const int b = 6;
            bool l = p.X < b, r = p.X >= Width - b, t = p.Y < b, bo = p.Y >= Height - b;
            if (t && l) m.Result = 13; else if (t && r) m.Result = 14; else if (bo && l) m.Result = 16; else if (bo && r) m.Result = 17;
            else if (l) m.Result = 10; else if (r) m.Result = 11; else if (t) m.Result = 12; else if (bo) m.Result = 15;
        }
    }

    // Neu starten mit Adminrechten (UAC-Abfrage); abgelehnt = App läuft eingeschränkt weiter
    void RestartAsAdmin()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--elevated") { UseShellExecute = true, Verb = "runas" });
            Close();
        }
        catch { toast.Show("Neustart abgebrochen – die App läuft ohne Adminrechte weiter", Theme.Amber); }
    }

    // ---------------------------------------------------------------- Aufbau
    void BuildLayout()
    {
        nav.Items.AddRange(new NavBar.Item[]
        {
            new("overview", "", "Übersicht"), new("scan", "", "Scan"), new("results", "", "Aufgaben"),
            new("sensors", "", "Sensoren"), new("undo", "", "Rückgängig"), new("log", "", "Protokoll")
        });
        nav.Navigate += ShowPage;
        nav.Controls.Add(youmu);
        youmu.ContextTip = YoumuContext;

        // Übersicht
        overview.BtnScan.Click += (_, _) => StartScan();
        overview.BtnAdmin.Click += (_, _) => RestartAsAdmin();
        overview.CategoryClicked += cat =>
        {
            ShowPage("results");
            var hit = tasks.FirstOrDefault(t => t.Kind != "kept" && t.Members.Any(m => m.Cat == cat));
            if (hit != null) { hit.Expanded = true; taskList.Relayout(); taskList.ScrollTo(hit); }
            else toast.Show("In diesem Bereich ist nichts zu tun", Theme.Lime);
        };
        overview.BtnFix.Click += (_, _) => StartFix();
        overview.BtnTasks.Click += (_, _) => ShowPage("results");
        scanView.BtnCancel.Click += (_, _) => CancelEngine();
        scanView.BtnSkip.Click += (_, _) => SkipStep();

        BuildResults();
        BuildSensors();
        BuildUndo();
        txtLog.Dock = DockStyle.Fill; txtLog.Multiline = true; txtLog.ReadOnly = true; txtLog.ScrollBars = ScrollBars.Vertical;
        Theme.StyleText(txtLog); logPage.Controls.Add(txtLog); logPage.Controls.Add(logEmpty); logEmpty.BringToFront();
        txtLog.TextChanged += (_, _) => { logEmpty.Visible = txtLog.TextLength == 0; if (logEmpty.Visible) logEmpty.BringToFront(); UpdateMascot(); };

        pages["overview"] = overview; pages["scan"] = scanView; pages["results"] = resultsPage;
        pages["sensors"] = sensorsPage; pages["undo"] = undoPage; pages["log"] = logPage;
        foreach (var p in pages.Values) host.Controls.Add(p);
        host.Controls.Add(toast);
        host.Resize += (_, _) => { if (toast.Visible) toast.Location = new Point(host.Width - toast.Width - 28, host.Height - toast.Height - 24); };
        // Reihenfolge = Andock-Reihenfolge: die Versionsleiste liegt nur unter dem Inhalt, nicht unter der Seitenleiste
        Controls.Add(host); Controls.Add(VersionsLeiste()); Controls.Add(nav); Controls.Add(title);
        ShowPage("overview");
        // fliegende Herbstblätter über dem Fenster (abschaltbar über das Blatt in der Titelleiste)
        title.AnleitungOeffnen = AnleitungOeffnen;
        title.LeafOn = LeafStorm.On;
        title.LeafToggle = () => { LeafStorm.On = title.LeafOn; storm ??= new LeafStorm(this); storm.Sync(); };
        Shown += (_, _) => { if (LeafStorm.On) { storm = new LeafStorm(this); storm.Sync(); } };
        if (Environment.GetCommandLineArgs().Contains("--scan")) Shown += (_, _) => StartScan();
#if DEBUG
        DemoSchalter();
#endif
        var ai = Array.IndexOf(Environment.GetCommandLineArgs(), "--page");
        if (ai > 0 && ai + 1 < Environment.GetCommandLineArgs().Length && pages.ContainsKey(Environment.GetCommandLineArgs()[ai + 1])) Shown += (_, _) => ShowPage(Environment.GetCommandLineArgs()[ai + 1]);
    }

    /// Unten rechts: »Version: x.y.z«, gut lesbar (Mute statt Dim).
    static Control VersionsLeiste() => new Label
    {
        Text = "Version: " + VersionNr, Dock = DockStyle.Bottom, Height = 24, TextAlign = ContentAlignment.MiddleRight,
        Padding = new Padding(0, 0, 18, 0), Font = Theme.Ui(9f), ForeColor = Theme.Mute, BackColor = Theme.Bg,
    };

#if DEBUG
    // ---------------------------------------------------------------- Demo-Schalter (nur Debug-Bau; Release kennt sie nicht)
    /// Wert hinter einem Schalter oder null, wenn er fehlt.
    static string DemoWert(string schalter)
    {
        var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, schalter);
        return i > 0 && i + 1 < a.Length ? a[i + 1] : null;
    }

    void DemoSchalter()
    {
        var a = Environment.GetCommandLineArgs();
        // Beispielbericht von einem Pfad lesen (nur lesen, nichts ausführen); zuerst, damit die Aufgaben für die anderen Schalter da sind
        var pfad = DemoWert("--demo-bericht");
        if (pfad != null)
        {
            // Grenzprüfung: nur eine vorhandene .json bis 5 MB
            if (pfad.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && File.Exists(pfad) && new FileInfo(pfad).Length <= 5 << 20)
                Shown += (_, _) => { if (LoadReport(pfad)) { ShowPage(page); YoumuAfterScan(); } };
            else Protokoll.Fehler("Demo: Bericht ungültig", new ArgumentException("Pfad muss eine vorhandene .json bis 5 MB sein"));
        }
        if (a.Contains("--demo-expand")) Shown += (_, _) => { foreach (var t in tasks.Where(t => t.Members.Count > 1).Take(1).Concat(tasks.Where(t => t.Kind == "manual").Take(1))) t.Expanded = true; taskList.Relayout(); };
        if (a.Contains("--demo-report")) Shown += (_, _) => { var r = tasks.FirstOrDefault(t => t.Kind == "report"); if (r != null) { r.Expanded = true; taskList.ScrollTo(r); } };
        if (a.Contains("--demo-confirm")) Shown += (_, _) => BeginInvoke(StartFix);
        if (a.Contains("--demo-fehler")) Shown += (_, _) => BeginInvoke(() => FehlerZeigen(FehlerTexte.ScanFehlgeschlagen()));
        if (a.Contains("--demo-abbruch")) Shown += (_, _) => BeginInvoke(() => AbbruchBestaetigen(AbbruchWeg.NachSchritt, "fix"));
        if (a.Contains("--demo-abbruch-hart")) Shown += (_, _) => BeginInvoke(() => AbbruchBestaetigen(AbbruchWeg.SofortMitWarnung, "fix"));
        if (a.Contains("--demo-dialog")) Shown += (_, _) => BeginInvoke(() => NeonDialog.Ask(this, "Fertig", "19 erledigt.\n\nJetzt neu scannen, um den neuen Stand zu sehen?", "Neu scannen", "Später", Theme.Lime, Mascot.Mood.Happy));
        var taste = DemoWert("--demo-key");
        if (taste != null && taste.Length is > 0 and <= 40) Shown += (_, _) => { var hit = tasks.Where(x => x.Key.StartsWith(taste)).ToList(); foreach (var x in hit) x.Expanded = true; if (hit.Count > 0) taskList.ScrollTo(hit[0]); };
    }
#endif

    void ShowPage(string key)
    {
        if (!busy && youmu != null) YoumuPage(key);
        foreach (var (k, c) in pages) c.Visible = k == key;
        pages[key].BringToFront(); toast.BringToFront();
        nav.Selected = key; nav.Invalidate();
        page = key;
        if (key == "undo") LoadUndo();
        UpdateMascot();
    }

    /// Zeigt eine Seite selbst Youmu groß (leerer Zustand), tritt die kleine Figur in der Seitenleiste zurück.
    void UpdateMascot()
    {
        bool big = page switch
        {
            "overview" => overall < 0,
            "scan" => scanView.Steps.Count == 0 && !busy,
            "results" => tasks.Count == 0,
            "undo" => undoEmpty.Visible,
            "log" => logEmpty.Visible,
            _ => false
        };
        youmu.Visible = !big;
    }

    void BuildResults()
    {
        btnFix.Font = Theme.Ui(10.5f, FontStyle.Bold);
        btnFix.Click += (_, _) => StartFix();
        resHead.Controls.Add(btnFix);
        resHead.Resize += (_, _) => btnFix.SetBounds(resHead.Width - btnFix.Width, 4, btnFix.Width, 50);
        resHead.Paint += (_, e) =>
        {
            var g = e.Graphics; Theme.Hq(g);
            using var hf = Theme.Display(17f);
            Theme.GlowText(g, "AUFGABEN", hf, Theme.Cyan, new PointF(0, 6), 5);
            int a = tasks.Count(t => t.Kind is "auto" or "plan"), q = tasks.Count(t => t.Kind == "ask"), m = tasks.Count(t => t.Kind == "manual");
            using var sf = Theme.Ui(9.5f);
            Txt.Draw(g, tasks.Count == 0 ? "Noch kein Scan" : $"{a} erledige ich für dich   ·   {q} deine Entscheidung   ·   {m} selbst erledigen", sf, new Point(2, 40), Theme.Mute);
        };
        taskList.CheckedChanged += UpdateFixButton;
        taskList.KeepClicked += ToggleKeep;
        taskList.OpenClicked += t => { if (t.OpenFix is { } of) RunQuick(of.Id); };
        var gap = new BackdropPanel { Dock = DockStyle.Top, Height = 10 };
        resultsPage.Controls.Add(taskList); resultsPage.Controls.Add(gap); resultsPage.Controls.Add(resHead);
    }

    /// »Öffnen«-Aktionen direkt ausführen (Einstellungen, Ordner, Webseiten) – ohne Engine.
    void RunQuick(string id)
    {
        var i = id.IndexOf(':'); var kind = i > 0 ? id[..i] : id; var arg = i > 0 ? id[(i + 1)..] : "";
        if (kind == "run" && arg == "fw-reboot")
        {
            if (!NeonDialog.Ask(this, "Ins BIOS neu starten?", "Der PC startet sofort neu und öffnet direkt das BIOS/UEFI-Setup.\n\nVorher alles speichern und offene Programme schließen. Im BIOS die Einstellung aus der Aufgabe ändern, dann »Save & Exit«.", "Jetzt neu starten", "Abbrechen", Theme.Amber, Mascot.Mood.Worried)) return;
            try
            {
                using var p = Process.Start(new ProcessStartInfo("shutdown.exe", "/r /fw /t 3") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true });
                p.WaitForExit(5000);
                if (p.ExitCode != 0) toast.Show(Program.IsAdmin ? "Windows unterstützt den direkten BIOS-Start hier nicht – beim Neustart Entf/F2 drücken" : "Braucht Adminrechte – App als Admin starten", Theme.Amber);
            }
            catch (Exception ex) { toast.Show("Neustart nicht möglich: " + ex.Message, Theme.Red); }
            return;
        }
        try
        {
            if (kind is "open" or "start-app") Process.Start(new ProcessStartInfo(arg) { UseShellExecute = true });
            else if (kind == "run") Process.Start(new ProcessStartInfo(arg.Split(' ')[0], arg.Contains(' ') ? arg[(arg.IndexOf(' ') + 1)..] : "") { UseShellExecute = true });
        }
        catch (Exception ex) { Protokoll.Fehler("Öffnen: " + kind, ex); FehlerZeigen(FehlerTexte.OeffnenFehlgeschlagen()); }
    }

    void ToggleKeep(TaskItem t)
    {
        if (t == null) return;
        var keep = LoadKeep();
        bool nowKept = t.Kind != "kept";
        foreach (var m in t.Members) { if (nowKept) keep.Add(m.Id); else keep.Remove(m.Id); }
        try { File.WriteAllText(KeepFile, JsonSerializer.Serialize(keep.OrderBy(x => x)), new UTF8Encoding(false)); } catch (Exception ex) { Protokoll.Fehler("Merkliste schreiben", ex); }
        BuildTasks();
        toast.Show(nowKept ? "Bleibt, wie es ist – wird nicht mehr vorgeschlagen" : "Wird wieder vorgeschlagen", nowKept ? Theme.Mute : Theme.Cyan);
    }

    static HashSet<string> LoadKeep()
    {
        try { return File.Exists(KeepFile) ? JsonSerializer.Deserialize<HashSet<string>>(File.ReadAllText(KeepFile, Encoding.UTF8)) ?? new() : new(); }
        catch (Exception ex) { Protokoll.Fehler("Merkliste lesen", ex); return new(); }
    }

    void BuildSensors()
    {
        sensorsPage.Controls.Add(new SensorPanel(WorkDir));
    }

    void BuildUndo()
    {
        var bar = new BackdropPanel { Dock = DockStyle.Top, Height = 56 };
        btnUndo.Location = new Point(0, 0);
        bar.Controls.Add(btnUndo);
        Theme.Style(lvUndo, 34);
        lvUndo.CheckBoxes = true; lvUndo.Dock = DockStyle.Fill;
        lvUndo.Columns.Add("Zeitpunkt", 170); lvUndo.Columns.Add("Änderung", 520); lvUndo.Columns.Add("Ort", 440); lvUndo.Columns.Add("Status", 140);
        lvUndo.Resize += (_, _) => lvUndo.Columns[2].Width = Math.Max(200, lvUndo.ClientSize.Width - 170 - 520 - 140 - 2);
        undoPage.Controls.Add(undoEmpty); undoPage.Controls.Add(lvUndo); undoPage.Controls.Add(bar);
        btnUndo.Click += (_, _) => StartUndo();
    }

    void SetBusy(bool b)
    {
        busy = b;
        overview.BtnScan.Enabled = !b; btnUndo.Enabled = !b; taskList.Locked = b;
        overview.BtnScan.Text = b ? "LÄUFT …" : "VOLLSTÄNDIGER SCAN";
        if (b) statusTimer.Start(); else { statusTimer.Stop(); if (IsHandleCreated) Taskbar.Set(Handle, Taskbar.State.None); title.Status = null; title.Progress = -1; nav.Badges.Remove("scan"); nav.Invalidate(); title.Invalidate(); }
        UpdateFixButton();
        UpdateMascot();
    }

    void UpdateLiveStatus()
    {
        var (pct, remain) = scanView.Estimate();
        bool steps = scanView.Steps.Count > 0 && scanView.Running;
        title.Status = steps ? $"{ModeName(engineMode).ToUpperInvariant()}  {(int)(pct * 100)}%  ·  ~{Theme.Dur(remain)}" : $"{ModeName(engineMode).ToUpperInvariant()} …";
        title.Progress = steps ? pct : -1;
        nav.Badges["scan"] = steps ? $"{(int)(pct * 100)}%" : "…";
        // Taskleiste: grün = läuft, gelb = hängt gerade länger oder es gab Fehler (läuft aber weiter)
        if (steps)
        {
            var cur = scanView.Current;
            bool warn = (cur != null && (ScanView.Slow(cur) || cur.SkipReq)) || scanView.Steps.Any(s => s.Bad);
            Taskbar.Set(Handle, warn ? Taskbar.State.Paused : Taskbar.State.Normal, pct);
        }
        else Taskbar.Set(Handle, Taskbar.State.Indeterminate);
        YoumuProgress();
        title.Invalidate(); nav.Invalidate();
    }

    void StartScan()
    {
        if (busy) return;
        fixResults.Clear();
        scanView.Mode = "scan"; scanView.Steps.Clear(); scanView.Invalidate();
        ShowPage("scan");
        youmu.Say("Scan startet … ich sag Bescheid.", Mascot.Mood.Busy);
        RunEngine("scan", ok =>
        {
            if (ok && LoadReport()) { ShowPage("overview"); toast.Show($"Scan fertig  ·  Note {overall}", Theme.ScoreColor(overall)); YoumuAfterScan(); }
            else { youmu.Say("Scan abgebrochen – Grund steht im Protokoll.", Mascot.Mood.Worried); FehlerZeigen(FehlerTexte.ScanFehlgeschlagen()); }
        });
    }

    async void StartFix()
    {
        var chosen = tasks.Where(t => t.WillRun).ToList();
        if (busy || chosen.Count == 0) return;
        var sb = new StringBuilder();
        if (chosen.Any(t => t.Kind == "plan" || t.Active.Any(m => t.PickOf(m).StartsWith("move-")))) sb.Append("Verschieben dauert je nach Größe einige Minuten – betroffene Spiele solange nicht starten. ");
        if (chosen.Any(t => t.Active.Any(m => t.PickOf(m).StartsWith("uninstall:")))) sb.Append("Deinstallationen laufen still, wo möglich. ");
        sb.Append(Program.IsAdmin ? "Vorher wird ein Wiederherstellungspunkt erstellt; alles Wichtige lässt sich unter »Rückgängig« zurücksetzen." : "Ohne Adminrechte werden nur die Punkte erledigt, die keine brauchen.");
        var preview = chosen.SelectMany(t => t.Active.Select(m => (Id: t.PickOf(m), m.Bytes))).GroupBy(x => x.Id)
            .Select(g => (g.Key, g.Sum(x => x.Bytes), g.Key.StartsWith("winget-all") ? UpdateCount() : 1));
        sb.Insert(0, $"Dauert voraussichtlich etwa {Theme.Dur(ScanView.ForecastSec(preview))} (Updates, Windows Update und Systemprüfungen brauchen am längsten). ");
        if (!FixConfirm.Ask(this, chosen, sb.ToString())) { UpdateFixButton(); return; }
        chosen = chosen.Where(t => t.WillRun).ToList();
        UpdateFixButton();
        if (!await ProgrammeSchliessen(chosen.SelectMany(t => t.FixIds).ToList())) return;
        var steps = chosen.SelectMany(t => t.Active.Select(m => (Id: t.PickOf(m), Label: $"{t.Title}>{(t.Members.Count > 1 ? m.STitle : "Ausführen")}", m.Bytes)))
            .GroupBy(x => x.Id).Select(g => (g.First().Id, g.First().Label, Bytes: g.Sum(x => x.Bytes), Count: g.Key.StartsWith("winget-all") ? UpdateCount() : 1)).ToList();
        try { File.WriteAllText(Path.Combine(WorkDir, "ids.json"), JsonSerializer.Serialize(steps.Select(x => x.Id)), new UTF8Encoding(false)); }
        catch (Exception ex) { Protokoll.Fehler("Umsetzen: Auswahl speichern", ex); FehlerZeigen(FehlerTexte.AuswahlNichtGespeichert()); return; }
        try { File.Delete(Path.Combine(WorkDir, "fixresults.json")); } catch (Exception ex) { Protokoll.Fehler("Umsetzen: alte Ergebnisse löschen", ex); }
        scanView.Mode = "fix";
        scanView.BeginFix(steps);
        ShowPage("scan");
        youmu.Say($"Erledige {chosen.Count} Aufgaben – rund {Theme.Dur(scanView.Estimate().RemainSec)}.", Mascot.Mood.Busy);
        RunEngine("fix", complete =>
        {
            bool gestoppt = stoppAngefordert;   // Nutzer hat »Vorgang stoppen« gewählt: Rest wurde nicht gestartet
            LoadFixResults();
            var outs = Outcomes(steps.Select(x => x.Id).ToList());
            int ok = outs.Count(o => o.State is "ok" or "reboot"), bad = outs.Count(o => o.State is "err" or "timeout"), aus = outs.Count(o => o.State == "skip");
            if (!complete) bad = Math.Max(1, bad);
            bool restOffen = AbbruchRegeln.RestNichtGestartet(gestoppt, outs.Select(o => o.State));
            complete &= !restOffen;
            youmu.Say(restOffen ? $"Gestoppt – {ok} erledigt, der Rest wurde nicht gestartet." : bad == 0 && aus > 0 ? $"{ok} erledigt, {aus} übersprungen (Gründe im Bericht)." : bad == 0 ? $"Fertig – {ok} erledigt!" : $"{ok} erledigt, {bad} mit Fehler (Gründe im Bericht).", bad == 0 ? Mascot.Mood.Happy : Mascot.Mood.Worried);
            RefreshTaskStatus(); BuildTasks();
            var file = WriteFixReport(outs, complete);
            if (ReportDialog.Show(this, outs, complete, file)) StartScan();
            else ShowPage("results");
        });
    }

    /// Läuft ein Browser o. Ä., dessen Daten gelöscht werden sollen: fragen und auf Wunsch schließen. Sonst überspringt die Engine diese Punkte.
    /// false = Fenster wurde inzwischen geschlossen, nicht weitermachen.
    async Task<bool> ProgrammeSchliessen(List<string> fixIds)
    {
        var laufend = LaufendeProgramme.Laufend(fixIds);
        if (laufend.Count == 0) return true;
        var namen = string.Join(", ", laufend.Select(p => p.Name));
        if (!NeonDialog.Ask(this, laufend.Count == 1 ? $"{namen} läuft noch" : "Programme laufen noch",
            $"{namen}: Cache und Daten lassen sich nur löschen, wenn das Programm geschlossen ist.\n\nSoll ich jetzt schließen? Sichere vorher offene Eingaben und Downloads; offene Tabs können verloren gehen.\n\nBei »Überspringen« bleiben diese Daten liegen, alles andere wird erledigt.",
            "Schließen", "Überspringen", Theme.Amber)) return true;
        var offen = new List<string>();
        Enabled = false; UseWaitCursor = true;
        youmu.Say($"Schließe {namen} …", Mascot.Mood.Busy);
        try { offen = await Task.Run(() => laufend.AsParallel().Where(p => !LaufendeProgramme.Schliessen(p.Prozess)).Select(p => p.Name).ToList()); }
        catch (Exception ex) { Protokoll.Fehler("Programme schließen", ex); }
        finally { if (!IsDisposed) { UseWaitCursor = false; Enabled = true; } }
        if (IsDisposed) return false;
        if (offen.Count > 0)
            NeonDialog.Ask(this, "Noch offen", $"{string.Join(", ", offen)} ließ sich nicht schließen, vielleicht wartet dort eine Rückfrage.\n\nSchließe es jetzt selbst und klicke auf »Weiter«. Läuft es dann noch, werden diese Punkte übersprungen.", "Weiter", "Überspringen", Theme.Amber);
        return true;
    }

    // ---------------------------------------------------------------- Bericht laden
    void LoadLastReport()
    {
        Shown += (_, _) => { if (findings.Count > 0) YoumuAfterScan(); else YoumuPage("overview"); };
        if (File.Exists(Path.Combine(WorkDir, "report.json"))) LoadReport();
        else { overview.Headline = "BEREIT"; overview.When = "Noch kein Scan"; }
    }

    bool LoadReport(string pfad = null)
    {
        try
        {
            var d = Bericht.Lesen(File.ReadAllText(pfad ?? Path.Combine(WorkDir, "report.json"), Encoding.UTF8));
            findings = d.Funde; overall = d.Note;
            cats.Clear(); foreach (var kv in d.Kategorien) cats[kv.Key] = kv.Value;

            overview.Score = overall;
            overview.Headline = overall >= 85 ? "TOP ZUSTAND" : overall >= 65 ? "VERBESSERBAR" : "HANDLUNGSBEDARF";
            overview.When = $"Scan {d.Zeit:dd.MM.yyyy · HH:mm}  ·  {Theme.Dur(d.Dauer)}";
            overview.Cats = cats.Select(c => (c.Key, c.Value.Name, c.Value.Score, c.Value.Issues)).ToList();
            overview.SysInfo = d.System;
            LoadHistory();
            overview.Invalidate();

            planSub = d.PlanText;
            groupText.Clear(); foreach (var g in d.Gruppen) groupText[g.Key] = g.Value;
            fixResults.Clear(); tasks.Clear();
            BuildTasks();
            return true;
        }
        catch (Exception ex)
        {
            Protokoll.Fehler("Bericht lesen", ex);
            txtLog.AppendText("Bericht nicht lesbar: " + ex.Message + "\r\n");
            if (overall < 0) { overview.Headline = "BEREIT"; overview.When = "Noch kein gültiger Scan"; }
            return false;
        }
    }

    void LoadFixResults()
    {
        fixResults.Clear();
        try
        {
            foreach (var (id, res) in Bericht.LiesErgebnisse(File.ReadAllText(Path.Combine(WorkDir, "fixresults.json"), Encoding.UTF8))) fixResults[id] = res;
        }
        catch (Exception ex) { Protokoll.Fehler("Ergebnisse lesen", ex); txtLog.AppendText("Ergebnisse nicht lesbar: " + ex.Message + "\r\n"); }
    }

    void LoadHistory()
    {
        try { overview.History = Bericht.Verlauf(Path.Combine(WorkDir, "reports"), Protokoll.Fehler); }
        catch (Exception ex) { Protokoll.Fehler("Verlauf lesen", ex); overview.History = new(); }
    }

    // ---------------------------------------------------------------- Aufgaben
    static readonly string[] KindOrder = { "auto", "plan", "ask", "manual", "pending", "report", "kept" };

    void BuildTasks()
    {
        var keep = LoadKeep();
        var prev = tasks.ToDictionary(t => t.Key, t => t);
        var list = new List<TaskItem>();
        var byGroup = new Dictionary<string, TaskItem>();
        foreach (var f in findings)
        {
            var kind = keep.Contains(f.Id) ? "kept" : f.Pending ? "pending" : f.Kind == "kept" ? "auto" : f.Kind;
            if (kind is "info" or "plansum" or "") continue;
            if (f.Group.Length > 0 && kind is not ("kept" or "pending"))
            {
                var gk = "grp:" + f.Group;
                if (!byGroup.TryGetValue(gk, out var gt))
                {
                    var (gTitle, gWhy) = groupText.TryGetValue(f.Group, out var gx) ? gx : (f.STitle, f.SWhy);
                    gt = new TaskItem { Key = gk, Title = gTitle, Why = gWhy, Kind = kind };
                    byGroup[gk] = gt; list.Add(gt);
                }
                gt.Members.Add(f); gt.Bytes += f.Bytes;
                continue;
            }
            var t = new TaskItem { Key = f.Id, Title = f.STitle.Length > 0 ? f.STitle : f.Title, Why = f.SWhy.Length > 0 ? f.SWhy : f.Rec, Todo = f.Todo, Kind = kind, Bytes = f.Bytes, Sub = f.Sub };
            t.Members.Add(f); list.Add(t);
        }
        // Bündel mit nur einem Punkt: dessen eigenen Titel zeigen
        foreach (var t in list.Where(t => t.Key.StartsWith("grp:") && t.Members.Count == 1))
            t.Title = t.Key.StartsWith("grp:br-") ? $"{t.Title.Replace(" aufräumen", "")}: {t.Members[0].STitle}" : t.Members[0].STitle; // Browser-Name nicht verlieren
        // Punkte in einer Aufgabe nach frei werdendem Platz sortieren (größte zuerst, ohne Größe in alter Reihenfolge)
        foreach (var t in list.Where(t => t.Members.Count > 1))
        {
            var sorted = t.Members.OrderByDescending(m => m.Bytes).ToList();
            t.Members.Clear(); t.Members.AddRange(sorted);
        }
        foreach (var t in list)
        {
            if (prev.TryGetValue(t.Key, out var o)) { t.Checked = o.Checked && t.Checkable; t.Expanded = o.Expanded; foreach (var x in o.Off) t.Off.Add(x); foreach (var c in o.Choice) t.Choice[c.Key] = c.Value; }
            else { t.Checked = t.Checkable && t.Kind is "auto" or "plan"; foreach (var m in t.Members.Where(m => m.DefOff)) t.Off.Add(m.Id); if (t.Checked && !t.Active.Any()) t.Checked = false; }
        }
        // innerhalb jeder Kategorie: Aufgaben mit Platzgewinn nach Größe, danach der Rest nach Art
        tasks = list.OrderByDescending(t => t.Kind is "report" or "kept" or "pending" ? 0 : t.Bytes).ThenBy(t => Array.IndexOf(KindOrder, t.Kind)).ThenByDescending(t => t.Members.Count).ToList();
        RefreshTaskStatus();

        // nach Kategorien gruppiert (Reihenfolge nach Wichtigkeit), je Kategorie »alle auswählen«
        var rows = TaskList.Grouped(tasks, k => cats.TryGetValue(k, out var cv) ? cv.Name : "", planSub);
        taskList.EmptyTitle = overall < 0 ? "NOCH KEIN SCAN" : "ALLES ERLEDIGT";
        taskList.EmptyBody = overall < 0
            ? "Sobald ich deinen PC gescannt hab, stehen hier alle Aufgaben – sortiert nach Bereichen wie Sicherheit, Datenmüll und Speicher."
            : "Ich hab nichts mehr gefunden, das ich für dich tun kann. Schau ab und zu wieder vorbei – ein Scan im Monat reicht.";
        taskList.EmptyMood = overall < 0 ? Mascot.Mood.Normal : Mascot.Mood.Happy;
        taskList.SetRows(rows);
        resHead.Invalidate();
        UpdateMascot();
        // Übersicht in Worten
        long junk = findings.Where(f => f.Group == "clean" || f.Id is "dl-installers" or "dupes").Sum(f => f.Bytes);
        var plan = findings.Where(f => f.Kind == "plan").ToList();
        int upd = findings.FirstOrDefault(f => f.Id == "updates") is { } u && int.TryParse(new string(u.Title.TakeWhile(char.IsDigit).ToArray()), out var un) ? un : 0;
        int drv = findings.Count(f => (f.Id is "drv-wu" or "drv-gpu" or "drv-chipset" || f.Id.StartsWith("drv-generic-")) && f.Sev is not ("ok" or "info")) + findings.Count(f => f.Id == "winupdate" && f.Sev != "ok");
        int ballast = findings.Count(f => f.Group is "debloat" or "appx" or "privacy");
        int unused = findings.Count(f => f.Id.StartsWith("unused-") && f.Kind != "info");
        int hw = findings.Count(f => f.Kind == "manual" && f.Cat is "hardware" or "gaming" or "performance");
        overview.Summary = new()
        {
            ("MÜLL", junk > 0 ? Theme.Fmt(junk) : "0", "löschbar", Theme.Cyan),
            ("UNSORTIERT", plan.Count.ToString(), plan.Count > 0 ? Theme.Fmt(plan.Sum(f => f.Bytes)) + " umräumen" : "alles am richtigen Ort", Theme.Violet),
            ("VERALTET", (upd + drv).ToString(), upd + drv > 0 ? "Programme & Treiber" : "alles aktuell", Theme.Amber),
            ("BALLAST", (ballast + unused).ToString(), "unnötig auf dem PC", Theme.Magenta),
            ("HARDWARE", hw.ToString(), hw > 0 ? "BIOS & Hardware" : "alles optimal", Theme.Lime),
        };
        overview.Invalidate();
        int open = tasks.Count(t => t.Kind is "auto" or "plan" or "ask" or "manual" && t.Status.Length == 0);
        nav.Badges["results"] = open > 0 ? open.ToString() : ""; nav.Invalidate();
        UpdateFixButton();
    }

    void RefreshTaskStatus()
    {
        foreach (var t in tasks)
        {
            var res = t.FixIds.Where(fixResults.ContainsKey).Select(id => fixResults[id]).ToList();
            if (res.Count == 0) { t.Status = ""; t.StatusMsg = ""; continue; }
            int bad = res.Count(r => !r.Ok && !r.Skipped), skip = res.Count(r => r.Skipped), boot = res.Count(r => r.Ok && r.Reboot);
            t.Status = bad > 0 ? (bad == res.Count ? "✕ Fehler" : $"✕ {bad} Fehler")
                : skip == res.Count ? "⏭ übersprungen"
                : boot > 0 ? "⟳ wartet auf Neustart"
                : skip > 0 ? $"✓ erledigt, {skip} übersprungen" : "✓ erledigt";
            t.StatusColor = bad > 0 ? Theme.Red : skip == res.Count ? Theme.Mute : boot > 0 ? Theme.Violet : Theme.Lime;
            t.StatusMsg = string.Join("\n", res.Select(r => (r.Skipped ? "⏭  " : !r.Ok ? "✕  " : r.Reboot ? "⟳  " : "✓  ") + r.Msg
                + (r.From.Length > 0 && r.To.Length > 0 && !r.Msg.Contains(r.To) ? $"  (von {r.From} nach {r.To})" : "")).Take(12));
            if (bad == 0 && skip == 0) t.Checked = false;
        }
        taskList.Invalidate();
    }

    void UpdateFixButton()
    {
        int n = tasks.Count(t => t.WillRun);
        btnFix.Enabled = n > 0 && !busy;
        btnFix.Text = n > 0 ? $"{n} ERLEDIGEN" : "ERLEDIGEN";
        int auto = n;
        taskList.Invalidate();
        overview.BtnFix.Text = auto > 0 ? $"{auto} PROBLEME BEHEBEN" : "ALLES ERLEDIGT";
        overview.BtnFix.Enabled = auto > 0 && !busy;
        overview.Invalidate();
    }

    // ---------------------------------------------------------------- Rückgängig
    void LoadUndo()
    {
        lvUndo.BeginUpdate(); lvUndo.Items.Clear();
        try
        {
            var f = Path.Combine(WorkDir, "undo.json");
            if (File.Exists(f))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(f, Encoding.UTF8));
                var arr = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToList() : new List<JsonElement> { doc.RootElement };
                foreach (var e in arr.AsEnumerable().Reverse())
                {
                    bool undone = Bericht.Bool(e, "undone");
                    var t = DateTime.TryParse(Bericht.Str(e, "time"), out var dt) ? dt.ToString("dd.MM.yyyy  HH:mm") : "";
                    var where = Bericht.Str(e, "kind") == "service" ? "Dienst " + Bericht.Str(e, "name") : Bericht.Str(e, "path").Replace("Microsoft.PowerShell.Core\\Registry::", "") + " › " + Bericht.Str(e, "name");
                    var it = new ListViewItem(t) { Tag = undone ? null : Bericht.Str(e, "uid"), UseItemStyleForSubItems = false, ForeColor = undone ? Theme.Dim : Theme.Mute, Font = lvUndo.Font };
                    it.SubItems.Add(Bericht.Str(e, "label"), undone ? Theme.Dim : Theme.Text, Theme.Surface, lvUndo.Font);
                    it.SubItems.Add(where, Theme.Dim, Theme.Surface, lvUndo.Font);
                    it.SubItems.Add(undone ? "zurückgesetzt" : "aktiv", undone ? Theme.Dim : Theme.Lime, Theme.Surface, lvUndo.Font);
                    lvUndo.Items.Add(it);
                }
            }
        }
        catch (Exception ex) { txtLog.AppendText("Rückgängig-Liste nicht lesbar: " + ex.Message + "\r\n"); }
        // Änderungen aus einer älteren Version: sichtbar, aber ohne Kennung und damit nie ausführbar
        foreach (var (zeit, text) in Bericht.AlteAenderungen(AppPaths.AlteUndoDatei).AsEnumerable().Reverse())
        {
            var it = new ListViewItem(DateTime.TryParse(zeit, out var dt) ? dt.ToString("dd.MM.yyyy  HH:mm") : "") { UseItemStyleForSubItems = false, ForeColor = Theme.Dim, Font = lvUndo.Font };
            it.SubItems.Add(text, Theme.Dim, Theme.Surface, lvUndo.Font);
            it.SubItems.Add("Mit der älteren Version gemacht, nur dort zurücksetzbar", Theme.Dim, Theme.Surface, lvUndo.Font);
            it.SubItems.Add("alte Version", Theme.Amber, Theme.Surface, lvUndo.Font);
            lvUndo.Items.Add(it);
        }
        lvUndo.EndUpdate();
        undoEmpty.Visible = lvUndo.Items.Count == 0;
        btnUndo.Visible = !undoEmpty.Visible;
        if (undoEmpty.Visible) undoEmpty.BringToFront();
        UpdateMascot();
    }

    void StartUndo()
    {
        if (busy) return;
        var ids = lvUndo.CheckedItems.Cast<ListViewItem>().Select(i => i.Tag as string).Where(s => !string.IsNullOrEmpty(s)).ToArray();
        if (ids.Length == 0) { toast.Show(lvUndo.CheckedItems.Count > 0 ? "Hier nicht (mehr) zurücksetzbar" : "Erst Änderungen anhaken", Theme.Mute); return; }
        if (!NeonDialog.Ask(this, "Rückgängig machen", $"{ids.Length} Änderung(en) auf den vorherigen Stand zurücksetzen?", "Zurücksetzen")) return;
        try
        {
            File.WriteAllText(Path.Combine(WorkDir, "undo-ids.json"), JsonSerializer.Serialize(ids), new UTF8Encoding(false));
            File.Delete(Path.Combine(WorkDir, "fixresults.json")); // sonst zählen Ergebnisse vom letzten Umsetzen mit
        }
        catch (Exception ex) { Protokoll.Fehler("Rückgängig: Auswahl speichern", ex); FehlerZeigen(FehlerTexte.AuswahlNichtGespeichert()); return; }
        RunEngine("undo", _ =>
        {
            LoadFixResults();
            int ok = fixResults.Values.Count(r => r.Ok);
            LoadUndo();
            toast.Show($"{ok} von {ids.Length} zurückgesetzt", ok == ids.Length ? Theme.Lime : Theme.Amber);
            // Gründe und liegen gebliebene Reste zeigen, nicht nur ins Protokoll schreiben
            var hinweise = fixResults.Values.Where(r => !r.Skipped).Select(r => r.Ok ? r.Hinweis : r.Msg).Where(x => x.Length > 0).ToList();
            if (hinweise.Count > 0) FehlerZeigen(new FehlerText("Bitte ansehen", string.Join("\n\n", hinweise.Take(4)) + (hinweise.Count > 4 ? $"\n\n… und {hinweise.Count - 4} weitere im Protokoll." : "")));
        });
    }

    // ---------------------------------------------------------------- Bericht nach dem Umsetzen
    /// Zahl der Programm-Updates (für die Dauer von »alle aktualisieren«).
    int UpdateCount() => findings.FirstOrDefault(f => f.Id == "updates") is { } u && int.TryParse(new string(u.Title.TakeWhile(char.IsDigit).ToArray()), out var n) && n > 0 ? n : 5;

    /// Ausgang je Schritt: Zustand aus dem Protokoll (@E), Text/Link/Von-Nach aus fixresults.json.
    List<FixOutcome> Outcomes(List<string> ids)
    {
        var res = new List<FixOutcome>();
        fixResults.TryGetValue("restore-point", out var punkt);
        if (ReportDialog.PunktZeile(punkt, ids) is { } warnung) res.Add(warnung);
        for (int i = 0; i < ids.Count; i++)
        {
            var s = i < scanView.Steps.Count ? scanView.Steps[i] : null;
            fixResults.TryGetValue(ids[i], out var r);
            string st = s?.State switch { 2 => "ok", 3 => "err", 4 => "timeout", 5 => "skip", 6 => "reboot", _ => "open" } ?? "open";
            if (r != null)
            {
                if (r.Gestoppt) st = "open";
                else if (r.Skipped) st = "skip";
                else if (!r.Ok && st is "ok" or "open" or "reboot") st = "err";
                else if (r.Ok && st is "ok" or "open") st = r.Reboot ? "reboot" : "ok";
            }
            res.Add(new FixOutcome
            {
                Id = ids[i], Title = s == null ? ids[i] : s.Name == "Ausführen" ? s.Group : $"{s.Group} › {s.Name}", State = st,
                Msg = r?.Msg is { Length: > 0 } m ? m : s?.Reason ?? "", Url = r?.Url ?? "", From = r?.From ?? "", To = r?.To ?? "", Ms = s?.ElapsedMs ?? 0
            });
        }
        return res;
    }

    /// Bericht als Textdatei in WorkDir\reports (Pfad oder "" bei Fehler).
    string WriteFixReport(List<FixOutcome> outs, bool complete)
    {
        try
        {
            var dir = Path.Combine(WorkDir, "reports"); Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, $"umsetzen-{DateTime.Now:yyyy-MM-dd-HHmmss}.txt");
            File.WriteAllText(file, ReportDialog.BerichtText(outs, complete), new UTF8Encoding(true));
            return file;
        }
        catch (Exception ex) { txtLog.AppendText("Bericht nicht gespeichert: " + ex.Message + "\r\n"); return ""; }
    }

    // ---------------------------------------------------------------- Youmu unten links: Zwischenstand alle ~10 s
    DateTime progAt = DateTime.MinValue, progRun;
    int progN;

    void YoumuProgress()
    {
        if (!busy || scanView.Steps.Count == 0) return;
        if (scanView.Start != progRun) { progRun = scanView.Start; progAt = DateTime.Now; progN = 0; return; } // Startsatz erst stehen lassen
        if ((DateTime.Now - progAt).TotalSeconds < 10) return;
        progAt = DateTime.Now;
        var (line, slow) = scanView.ProgressLine();
        // meist der Stand, jede dritte Meldung etwas Plauderei (Restzeit, Tipps)
        if (line.Length == 0 || progN++ % 3 == 2) { var (t, m) = YoumuChatter(chatN++); youmu.Say(t, m); }
        else youmu.Say(line, slow ? Mascot.Mood.Worried : Mascot.Mood.Busy);
    }
}
