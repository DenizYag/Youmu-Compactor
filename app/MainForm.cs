using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace YoumuCompactor;

record FixItem(string Id, string Label, bool Admin, string Risk, bool Confirm, string Note, bool Available);
record Finding(string Cat, string Id, string Title, string Sev, string Detail, string Rec, List<FixItem> Fixes, long Bytes)
{
    public string Kind { get; init; } = "info";
    public bool DefOff { get; init; }
    public string Group { get; init; } = "";
    public string STitle { get; init; } = "";
    public string SWhy { get; init; } = "";
    public string Todo { get; init; } = "";
    public string Pick { get; init; } = "";
    public bool Ready { get; init; }
}
record FixResult(bool Ok, string Msg);

public class MainForm : Form
{
    static readonly string WorkDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "YoumuCompactor");
    static readonly string EngineDir = Path.Combine(WorkDir, "engine");
    static readonly string[] SevOrder = { "critical", "high", "medium", "low", "info", "ok" };
    static readonly Dictionary<string, string> RiskName = new() { ["low"] = "gering", ["medium"] = "mittel", ["high"] = "hoch" };

    List<Finding> findings = new();
    readonly Dictionary<string, (string Name, int Score, int Issues)> cats = new();
    readonly Dictionary<string, FixResult> fixResults = new();
    readonly HashSet<string> selected = new();
    int overall = -1;
    Process engine;
    bool busy, cancelled;
    string engineMode;
    Action engineDone;

    readonly TitleBar title;
    readonly NavBar nav = new();
    readonly Mascot youmu = new();
    readonly Panel host = new() { Dock = DockStyle.Fill, BackColor = Theme.Bg };
    readonly OverviewView overview = new() { Dock = DockStyle.Fill };
    readonly ScanView scanView = new() { Dock = DockStyle.Fill };
    readonly Panel resultsPage = new() { Dock = DockStyle.Fill, BackColor = Theme.Bg, Padding = new Padding(28, 22, 28, 20) };
    readonly Panel sensorsPage = new() { Dock = DockStyle.Fill, BackColor = Theme.Bg, Padding = new Padding(28, 22, 28, 20) };
    readonly Panel undoPage = new() { Dock = DockStyle.Fill, BackColor = Theme.Bg, Padding = new Padding(28, 22, 28, 20) };
    readonly Panel logPage = new() { Dock = DockStyle.Fill, BackColor = Theme.Bg, Padding = new Padding(28, 22, 28, 20) };
    readonly Dictionary<string, Control> pages = new();
    readonly Toast toast = new();
    readonly System.Windows.Forms.Timer statusTimer = new() { Interval = 300 };

    readonly NeonButton btnFix = new("Erledigen", true) { Width = 230, Glyph = "\uE73E" };
    readonly ListView lvUndo = new();
    readonly TextBox txtLog = new();
    readonly NeonButton btnUndo = new("Rückgängig machen", true) { Width = 220, Glyph = "\uE7A7" };
    readonly TaskList taskList = new() { Dock = DockStyle.Fill };
    readonly Panel resHead = new() { Dock = DockStyle.Top, Height = 64, BackColor = Theme.Bg };
    List<TaskItem> tasks = new();
    readonly Dictionary<string, (string Title, string Why)> groupText = new();
    string planSub = "";
    static readonly string KeepFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "YoumuCompactor", "keep.json");

    public MainForm()
    {
        Text = "Youmu Compactor";
        FormBorderStyle = FormBorderStyle.None;
        Size = new Size(1440, 920); MinimumSize = new Size(1100, 720);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Ui(9.5f);
        Padding = new Padding(4);
        DoubleBuffered = true;
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch { }
        Win.Round(this);
        title = new TitleBar(this) { Badge = Program.IsAdmin ? "ADMIN" : "EINGESCHRÄNKT" };

        BuildLayout();
        ExtractEngine();
        LoadLastReport();
        SensorHost.EnsureAsync();
        statusTimer.Tick += (_, _) => UpdateLiveStatus();
        LocationChanged += (_, _) => { if (WindowState != FormWindowState.Maximized) { var s = Screen.FromHandle(Handle); MaximizedBounds = new Rectangle(s.WorkingArea.X - s.Bounds.X, s.WorkingArea.Y - s.Bounds.Y, s.WorkingArea.Width, s.WorkingArea.Height); } };
        Resize += (_, _) => { Padding = WindowState == FormWindowState.Maximized ? new Padding(0) : new Padding(4); };
        FormClosing += (_, _) => { try { if (engine is { HasExited: false }) engine.Kill(true); } catch { } SensorHost.Shutdown(); };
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
            var p = PointToClient(new Point(m.LParam.ToInt32() & 0xFFFF, m.LParam.ToInt32() >> 16));
            const int b = 6;
            bool l = p.X < b, r = p.X >= Width - b, t = p.Y < b, bo = p.Y >= Height - b;
            if (t && l) m.Result = 13; else if (t && r) m.Result = 14; else if (bo && l) m.Result = 16; else if (bo && r) m.Result = 17;
            else if (l) m.Result = 10; else if (r) m.Result = 11; else if (t) m.Result = 12; else if (bo) m.Result = 15;
        }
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
        nav.Footer = "";
        nav.Controls.Add(youmu);
        youmu.ContextTip = YoumuContext;

        // Übersicht
        overview.BtnScan.Click += (_, _) => StartScan();
        overview.CategoryClicked += _ => ShowPage("results");
        overview.BtnFix.Click += (_, _) => StartFix();
        overview.BtnTasks.Click += (_, _) => ShowPage("results");
        scanView.BtnCancel.Click += (_, _) => CancelEngine();

        BuildResults();
        BuildSensors();
        BuildUndo();
        txtLog.Dock = DockStyle.Fill; txtLog.Multiline = true; txtLog.ReadOnly = true; txtLog.ScrollBars = ScrollBars.Vertical;
        Theme.StyleText(txtLog); logPage.Controls.Add(txtLog);

        pages["overview"] = overview; pages["scan"] = scanView; pages["results"] = resultsPage;
        pages["sensors"] = sensorsPage; pages["undo"] = undoPage; pages["log"] = logPage;
        foreach (var p in pages.Values) host.Controls.Add(p);
        host.Controls.Add(toast);
        Controls.Add(host); Controls.Add(nav); Controls.Add(title);
        ShowPage("overview");
        if (Environment.GetCommandLineArgs().Contains("--scan")) Shown += (_, _) => StartScan();
        if (Environment.GetCommandLineArgs().Contains("--demo-expand")) Shown += (_, _) => { foreach (var t in tasks.Where(t => t.Members.Count > 1).Take(1).Concat(tasks.Where(t => t.Kind == "manual").Take(1))) t.Expanded = true; taskList.Relayout(); };
        if (Environment.GetCommandLineArgs().Contains("--demo-report")) Shown += (_, _) => { var r = tasks.FirstOrDefault(t => t.Kind == "report"); if (r != null) { r.Expanded = true; taskList.ScrollTo(r); } };
        var dk = Array.IndexOf(Environment.GetCommandLineArgs(), "--demo-key");
        if (dk > 0) Shown += (_, _) => { var pre = Environment.GetCommandLineArgs()[dk + 1]; var hit = tasks.Where(x => x.Key.StartsWith(pre)).ToList(); foreach (var x in hit) x.Expanded = true; if (hit.Count > 0) taskList.ScrollTo(hit[0]); };
        if (Environment.GetCommandLineArgs().Contains("--demo-confirm")) Shown += (_, _) => BeginInvoke(StartFix);
        var ai = Array.IndexOf(Environment.GetCommandLineArgs(), "--page");
        if (ai > 0 && ai + 1 < Environment.GetCommandLineArgs().Length && pages.ContainsKey(Environment.GetCommandLineArgs()[ai + 1])) Shown += (_, _) => ShowPage(Environment.GetCommandLineArgs()[ai + 1]);
    }

    void ShowPage(string key)
    {
        if (!busy && youmu != null) YoumuPage(key);
        foreach (var (k, c) in pages) c.Visible = k == key;
        pages[key].BringToFront(); toast.BringToFront();
        nav.Selected = key; nav.Invalidate();
        if (key == "undo") LoadUndo();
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
        var gap = new Panel { Dock = DockStyle.Top, Height = 10, BackColor = Theme.Bg };
        resultsPage.Controls.Add(taskList); resultsPage.Controls.Add(gap); resultsPage.Controls.Add(resHead);
    }

    /// »Öffnen«-Aktionen direkt ausführen (Einstellungen, Ordner, Webseiten) – ohne Engine.
    void RunQuick(string id)
    {
        var i = id.IndexOf(':'); var kind = i > 0 ? id[..i] : id; var arg = i > 0 ? id[(i + 1)..] : "";
        try
        {
            if (kind is "open" or "start-app") Process.Start(new ProcessStartInfo(arg) { UseShellExecute = true });
            else if (kind == "run") Process.Start(new ProcessStartInfo(arg.Split(' ')[0], arg.Contains(' ') ? arg[(arg.IndexOf(' ') + 1)..] : "") { UseShellExecute = true });
        }
        catch (Exception ex) { toast.Show("Konnte nicht öffnen: " + ex.Message, Theme.Red); }
    }

    void ToggleKeep(TaskItem t)
    {
        if (t == null) return;
        var keep = LoadKeep();
        bool nowKept = t.Kind != "kept";
        foreach (var m in t.Members) { if (nowKept) keep.Add(m.Id); else keep.Remove(m.Id); }
        try { File.WriteAllText(KeepFile, JsonSerializer.Serialize(keep.OrderBy(x => x)), new UTF8Encoding(false)); } catch { }
        BuildTasks();
        toast.Show(nowKept ? "Bleibt, wie es ist – wird nicht mehr vorgeschlagen" : "Wird wieder vorgeschlagen", nowKept ? Theme.Mute : Theme.Cyan);
    }

    static HashSet<string> LoadKeep()
    {
        try { return File.Exists(KeepFile) ? JsonSerializer.Deserialize<HashSet<string>>(File.ReadAllText(KeepFile, Encoding.UTF8)) ?? new() : new(); }
        catch { return new(); }
    }

    void BuildSensors()
    {
        sensorsPage.Controls.Add(new SensorPanel(WorkDir));
    }

    void BuildUndo()
    {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 56, BackColor = Theme.Bg, WrapContents = false };
        bar.Controls.Add(btnUndo);
        Theme.Style(lvUndo, 34);
        lvUndo.CheckBoxes = true; lvUndo.Dock = DockStyle.Fill;
        lvUndo.Columns.Add("Zeitpunkt", 170); lvUndo.Columns.Add("Änderung", 520); lvUndo.Columns.Add("Ort", 440); lvUndo.Columns.Add("Status", 140);
        lvUndo.Resize += (_, _) => lvUndo.Columns[2].Width = Math.Max(200, lvUndo.ClientSize.Width - 170 - 520 - 140 - 2);
        undoPage.Controls.Add(lvUndo); undoPage.Controls.Add(bar);
        btnUndo.Click += (_, _) => StartUndo();
    }

    // ---------------------------------------------------------------- Engine
    void ExtractEngine()
    {
        Directory.CreateDirectory(EngineDir);
        Directory.CreateDirectory(Path.Combine(WorkDir, "reports"));
        var asm = Assembly.GetExecutingAssembly();
        foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith("engine\\")))
        {
            using var s = asm.GetManifestResourceStream(name)!;
            using var f = File.Create(Path.Combine(EngineDir, name.Substring(7)));
            s.CopyTo(f);
        }
    }

    void RunEngine(string mode, Action done)
    {
        engineMode = mode; cancelled = false;
        SetBusy(true);
        txtLog.AppendText($"──── {DateTime.Now:HH:mm:ss}  {ModeName(mode)} ────\r\n");
        var psi = new ProcessStartInfo("powershell.exe",
            $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{Path.Combine(EngineDir, "engine.ps1")}\" -Mode {mode} -Dir \"{WorkDir}\"")
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        engine = new Process { StartInfo = psi, EnableRaisingEvents = true };
        engine.OutputDataReceived += (_, e) => { if (e.Data != null) BeginInvoke(() => HandleLine(e.Data)); };
        engine.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) BeginInvoke(() => txtLog.AppendText("  ! " + e.Data + "\r\n")); };
        bool finished = false;
        void Complete() { if (finished) return; finished = true; scanView.Finish(); SetBusy(false); if (!cancelled) done(); }
        engineDone = () => { Complete(); var e = engine; Task.Delay(3000).ContinueWith(_ => { try { if (e is { HasExited: false }) e.Kill(true); } catch { } }); };
        engine.Exited += (_, _) => BeginInvoke(Complete);
        engine.Start();
        engine.BeginOutputReadLine(); engine.BeginErrorReadLine();
    }

    static string ModeName(string m) => m == "scan" ? "Scan" : m == "undo" ? "Rückgängig" : "Umsetzen";

    void CancelEngine()
    {
        if (engine is not { HasExited: false }) return;
        if (!NeonDialog.Ask(this, "Abbrechen?", "Der laufende Vorgang wird gestoppt. Bereits erledigte Schritte bleiben erhalten.", "Abbrechen", "Weiter", Theme.Red)) return;
        cancelled = true;
        try { engine.Kill(true); } catch { }
        toast.Show($"{ModeName(engineMode)} abgebrochen", Theme.Amber);
    }

    void HandleLine(string line)
    {
        var p = line.Split('|');
        switch (p[0])
        {
            case "@T": if (engineMode == "scan") scanView.Begin(p[1].Split(';')); break;
            case "@S": if (int.TryParse(p[1], out var s) && s >= 0) scanView.StepStart(s); break;
            case "@E": if (p.Length >= 4 && int.TryParse(p[1], out var i) && double.TryParse(p[2], out var ms)) scanView.StepEnd(i, ms, p[3] == "ok"); break;
            case "@P": break;
            case "@D": engineDone?.Invoke(); break;
            case "@L": txtLog.AppendText(line.Substring(3) + "\r\n"); break;
            default: if (line.Trim().Length > 0) txtLog.AppendText("  " + line + "\r\n"); break;
        }
    }

    // ---------------------------------------------------------------- Youmu (Sprechblasen)
    string YoumuBiosHint()
    {
        var b = findings.FirstOrDefault(f => f.Id == "bios-overview");
        if (b == null) return null;
        var bad = (b.Detail ?? "").Split('\n').Select(l => l.Split('|')).Where(p => p.Length >= 3 && p[2] is "optimierbar" or "schlecht").Select(p => p[0]).ToList();
        return bad.Count == 0 ? null : $"Im BIOS geht noch was: {string.Join(", ", bad.Take(3))}. Unter Aufgaben → »Dein System« steht genau, was du tun musst.";
    }

    void YoumuAfterScan()
    {
        int n = tasks.Count(t => t.WillRun), manual = tasks.Count(t => t.Kind == "manual");
        if (n == 0 && manual == 0) { youmu.Say("Alles sauber! Ich hab nichts gefunden, was mich stört.", Mascot.Mood.Happy); return; }
        var s = n > 0 ? $"Ich hab {n} Sachen gefunden, die ich für dich erledigen kann. Klick einfach auf »Probleme beheben«!" : "";
        if (manual > 0) s += (s.Length > 0 ? " " : "") + $"{manual} Dinge musst du selbst machen – ich erklär dir, wie.";
        youmu.Say(s, overall >= 80 ? Mascot.Mood.Happy : Mascot.Mood.Normal);
    }

    void YoumuPage(string key)
    {
        switch (key)
        {
            case "overview": if (findings.Count == 0) youmu.Say("Hi, ich bin Youmu! Klick auf »Scannen«, dann räume ich deinen PC mit dir auf."); break;
            case "results": youmu.Say(YoumuBiosHint() ?? "Klick auf eine Aufgabe, dann klappt sie auf. Haken weg = bleibt, wie es ist."); break;
            case "sensors": youmu.Say("Hier siehst du live, wie warm dein PC ist. Über 85 °C beim Spielen? Dann Staub raus oder neue Wärmeleitpaste."); break;
            case "undo": youmu.Say("Alles, was ich geändert hab, kannst du hier zurücknehmen. Keine Angst!"); break;
            case "log": youmu.Say("Das ist mein Tagebuch – nur für Neugierige."); break;
        }
    }

    string YoumuContext() => busy ? "Ich arbeite noch … gleich fertig!" : YoumuBiosHint();

    void SetBusy(bool b)
    {
        busy = b;
        overview.BtnScan.Enabled = !b; btnUndo.Enabled = !b; taskList.Locked = b;
        overview.BtnScan.Text = b ? "LÄUFT …" : "NEU SCANNEN";
        if (b) statusTimer.Start(); else { statusTimer.Stop(); title.Status = null; title.Progress = -1; nav.Badges.Remove("scan"); nav.Invalidate(); title.Invalidate(); }
        UpdateFixButton();
    }

    void UpdateLiveStatus()
    {
        var (pct, remain) = scanView.Estimate();
        bool steps = scanView.Steps.Count > 0 && scanView.Running;
        title.Status = steps ? $"{ModeName(engineMode).ToUpperInvariant()}  {(int)(pct * 100)}%  ·  ~{Theme.Dur(remain)}" : $"{ModeName(engineMode).ToUpperInvariant()} …";
        title.Progress = steps ? pct : -1;
        nav.Badges["scan"] = steps ? $"{(int)(pct * 100)}%" : "…";
        title.Invalidate(); nav.Invalidate();
    }

    void StartScan()
    {
        if (busy) return;
        selected.Clear(); fixResults.Clear();
        scanView.Mode = "scan"; scanView.Steps.Clear(); scanView.Invalidate();
        ShowPage("scan");
        youmu.Say("Ich schau mir jetzt alles an – Hardware, Laufwerke, Windows, BIOS. Lass den PC ruhig an, das dauert ein paar Minuten.", Mascot.Mood.Busy);
        RunEngine("scan", () =>
        {
            if (LoadReport()) { ShowPage("overview"); toast.Show($"Scan fertig  ·  Note {overall}", Theme.ScoreColor(overall)); YoumuAfterScan(); }
            else { toast.Show("Scan fehlgeschlagen – siehe Protokoll", Theme.Red); ShowPage("log"); }
        });
    }

    void StartFix()
    {
        var chosen = tasks.Where(t => t.WillRun).ToList();
        if (busy || chosen.Count == 0) return;
        var sb = new StringBuilder();
        if (chosen.Any(t => t.Kind == "plan")) sb.Append("Verschieben dauert je nach Größe einige Minuten – betroffene Spiele solange nicht starten. ");
        if (chosen.Any(t => t.Active.Any(m => m.Pick.StartsWith("uninstall:")))) sb.Append("Deinstallationen laufen still, wo möglich. ");
        sb.Append(Program.IsAdmin ? "Vorher wird ein Wiederherstellungspunkt erstellt; alles Wichtige lässt sich unter »Rückgängig« zurücksetzen." : "Ohne Adminrechte werden nur die Punkte erledigt, die keine brauchen.");
        if (!FixConfirm.Ask(this, chosen, sb.ToString())) { UpdateFixButton(); return; }
        chosen = chosen.Where(t => t.WillRun).ToList();
        UpdateFixButton();
        var steps = chosen.SelectMany(t => t.Active.Select(m => (Id: m.Pick, Label: $"{t.Title}>{(t.Members.Count > 1 ? m.STitle : "Ausführen")}"))).GroupBy(x => x.Id).Select(g => g.First()).ToList();
        File.WriteAllText(Path.Combine(WorkDir, "ids.json"), JsonSerializer.Serialize(steps.Select(x => x.Id)), new UTF8Encoding(false));
        try { File.Delete(Path.Combine(WorkDir, "fixresults.json")); } catch { }
        scanView.Mode = "fix";
        scanView.Begin(steps.Select(x => x.Label).ToArray());
        ShowPage("scan");
        youmu.Say($"Los geht's! Ich erledige {chosen.Count} Aufgaben. Spiele bitte solange zu lassen.", Mascot.Mood.Busy);
        RunEngine("fix", () =>
        {
            LoadFixResults();
            int ok = fixResults.Values.Count(r => r.Ok), bad = fixResults.Count - ok;
            youmu.Say(bad == 0 ? $"Fertig! {ok} Dinge erledigt. Dein PC ist jetzt ein ganzes Stück aufgeräumter." : $"{ok} erledigt, bei {bad} hat es gehakt. Klick die Aufgabe an – da steht, woran es lag.", bad == 0 ? Mascot.Mood.Happy : Mascot.Mood.Worried);
            RefreshTaskStatus(); BuildTasks();
            var msg = $"{ok} erledigt" + (bad > 0 ? $", {bad} mit Fehler (steht bei der Aufgabe)" : "") + ".\n\nJetzt neu scannen, um den neuen Stand zu sehen?";
            if (NeonDialog.Ask(this, "Fertig", msg, "Neu scannen", "Später", bad > 0 ? Theme.Amber : Theme.Lime)) StartScan();
            else ShowPage("results");
        });
    }

    // ---------------------------------------------------------------- Bericht laden
    void LoadLastReport()
    {
        Shown += (_, _) => { if (findings.Count > 0) YoumuAfterScan(); else YoumuPage("overview"); };
        if (File.Exists(Path.Combine(WorkDir, "report.json"))) LoadReport();
        else { overview.Headline = "BEREIT"; overview.When = "Noch kein Scan"; }
    }

    bool LoadReport()
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(WorkDir, "report.json"), Encoding.UTF8));
            var r = doc.RootElement;
            findings = r.GetProperty("findings").EnumerateArray().Select(f =>
            {
                var fixes = Arr(f, "fixes").Select(x => new FixItem(Str(x, "id"), Str(x, "label"), Bool(x, "admin"), Str(x, "risk"), Bool(x, "confirm"), Str(x, "note"), Bool(x, "available"))).ToList();
                var sev = Str(f, "sev"); var kind = Str(f, "kind");
                var pick = Str(f, "pick");
                if (kind.Length == 0) // älterer Bericht ohne Klartext-Schicht
                {
                    var p = fixes.FirstOrDefault(x => !x.Id.StartsWith("open:") && !x.Id.StartsWith("run:") && !x.Id.StartsWith("start-app:"));
                    pick = p?.Id ?? "";
                    kind = sev is "ok" or "info" ? "info" : p != null ? "ask" : "manual";
                }
                return new Finding(Str(f, "cat"), Str(f, "id"), Str(f, "title"), sev, Str(f, "detail"), Str(f, "rec"), fixes,
                    f.TryGetProperty("bytes", out var b) && b.ValueKind == JsonValueKind.Number ? b.GetInt64() : 0)
                {
                    Kind = kind, Group = Str(f, "group"), STitle = Str(f, "stitle") is { Length: > 0 } st ? st : Str(f, "title"),
                    SWhy = Str(f, "swhy") is { Length: > 0 } sw ? sw : Str(f, "rec"), Todo = Str(f, "todo"), Pick = pick, DefOff = f.TryGetProperty("defoff", out var dof) && dof.ValueKind == JsonValueKind.True,
                    Ready = f.TryGetProperty("ready", out var rd) ? rd.ValueKind == JsonValueKind.True : fixes.Any(x => x.Id == pick && x.Available)
                };
            }).ToList();
            var sc = r.GetProperty("scores");
            overall = sc.GetProperty("overall").GetInt32();
            cats.Clear();
            foreach (var c in sc.GetProperty("categories").EnumerateObject())
            {
                var cn = c.Value.GetProperty("counts");
                int issues = new[] { "critical", "high", "medium", "low" }.Sum(k => cn.GetProperty(k).GetInt32());
                cats[c.Name] = (Str(c.Value, "name"), c.Value.GetProperty("score").GetInt32(), issues);
            }
            var sys = r.GetProperty("system");
            var time = DateTime.TryParse(Str(r, "time"), out var t) ? t : DateTime.Now;
            int dur = r.TryGetProperty("duration", out var d) ? d.GetInt32() : 0;

            overview.Score = overall;
            overview.Headline = overall >= 85 ? "TOP ZUSTAND" : overall >= 65 ? "VERBESSERBAR" : "HANDLUNGSBEDARF";
            overview.When = $"Scan {time:dd.MM.yyyy · HH:mm}  ·  {Theme.Dur(dur)}";
            int n(string s) => findings.Count(f => f.Sev == s);
            overview.Counts = new[] { n("critical"), n("high"), n("medium"), n("low") };
            overview.Freeable = findings.FirstOrDefault(f => f.Id == "clean-total")?.Bytes ?? 0;
            overview.Cats = cats.Select(c => (c.Key, c.Value.Name, c.Value.Score, c.Value.Issues)).ToList();
            overview.SysInfo = new List<(string, string)>
            {
                ("", Str(sys, "computer")), ("", Str(sys, "os")), ("", Str(sys, "cpu")), ("", Str(sys, "ram")), ("", Str(sys, "gpu")), ("", "läuft seit " + Str(sys, "uptime"))
            }.Where(x => x.Item2.Trim().Length > 0 && x.Item2 != "läuft seit ").ToList();
            LoadHistory();
            overview.Invalidate();

            planSub = findings.FirstOrDefault(f => f.Id == "plan")?.Detail.Replace("\n", "     ") ?? "";
            groupText.Clear();
            if (r.TryGetProperty("groups", out var gr) && gr.ValueKind == JsonValueKind.Object)
                foreach (var gp in gr.EnumerateObject()) { var a = gp.Value.EnumerateArray().Select(x => x.GetString() ?? "").ToArray(); if (a.Length >= 2) groupText[gp.Name] = (a[0], a[1]); }
            fixResults.Clear(); tasks.Clear();
            BuildTasks();
            return true;
        }
        catch (Exception ex)
        {
            txtLog.AppendText("Bericht nicht lesbar: " + ex.Message + "\r\n");
            return false;
        }
    }

    void LoadFixResults()
    {
        fixResults.Clear();
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(WorkDir, "fixresults.json"), Encoding.UTF8));
            if (doc.RootElement.TryGetProperty("results", out var res) && res.ValueKind == JsonValueKind.Object)
                foreach (var p in res.EnumerateObject()) fixResults[p.Name] = new FixResult(Bool(p.Value, "ok"), Str(p.Value, "msg"));
        }
        catch (Exception ex) { txtLog.AppendText("Ergebnisse nicht lesbar: " + ex.Message + "\r\n"); }
    }

    void LoadHistory()
    {
        try
        {
            overview.History = Directory.GetFiles(Path.Combine(WorkDir, "reports"), "scan-*.json").OrderByDescending(x => x).Take(10).Reverse()
                .Select(fn => { using var doc = JsonDocument.Parse(File.ReadAllText(fn, Encoding.UTF8)); return doc.RootElement.GetProperty("scores").GetProperty("overall").GetInt32(); }).ToList();
        }
        catch { overview.History = new(); }
    }

    static string Str(JsonElement e, string p) => e.TryGetProperty(p, out var v) ? v.ValueKind switch
    {
        JsonValueKind.String => v.GetString() ?? "",
        JsonValueKind.Null or JsonValueKind.Undefined => "",
        JsonValueKind.Array => string.Join("\n", v.EnumerateArray().Select(x => x.ToString())),
        _ => v.ToString()
    } : "";
    static bool Bool(JsonElement e, string p) => e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.True;
    static IEnumerable<JsonElement> Arr(JsonElement e, string p) => e.TryGetProperty(p, out var v) ? v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().ToList() : v.ValueKind == JsonValueKind.Object ? new List<JsonElement> { v } : new List<JsonElement>() : new List<JsonElement>();

    // ---------------------------------------------------------------- Aufgaben
    static readonly string[] KindOrder = { "auto", "plan", "ask", "manual", "report", "kept" };

    void BuildTasks()
    {
        var keep = LoadKeep();
        var prev = tasks.ToDictionary(t => t.Key, t => t);
        var list = new List<TaskItem>();
        var byGroup = new Dictionary<string, TaskItem>();
        foreach (var f in findings)
        {
            var kind = keep.Contains(f.Id) ? "kept" : f.Kind == "kept" ? "auto" : f.Kind;
            if (kind is "info" or "plansum" or "") continue;
            if (f.Group.Length > 0 && kind != "kept")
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
            var t = new TaskItem { Key = f.Id, Title = f.STitle.Length > 0 ? f.STitle : f.Title, Why = f.SWhy.Length > 0 ? f.SWhy : f.Rec, Todo = f.Todo, Kind = kind, Bytes = f.Bytes };
            t.Members.Add(f); list.Add(t);
        }
        // Bündel mit nur einem Punkt: dessen eigenen Titel zeigen
        foreach (var t in list.Where(t => t.Key.StartsWith("grp:") && t.Members.Count == 1)) { t.Title = t.Members[0].STitle; }
        foreach (var t in list)
        {
            if (prev.TryGetValue(t.Key, out var o)) { t.Checked = o.Checked && t.Checkable; t.Expanded = o.Expanded; foreach (var x in o.Off) t.Off.Add(x); }
            else { t.Checked = t.Checkable && t.Kind is "auto" or "plan"; foreach (var m in t.Members.Where(m => m.DefOff)) t.Off.Add(m.Id); if (t.Checked && !t.Active.Any()) t.Checked = false; }
        }
        tasks = list.OrderBy(t => Array.IndexOf(KindOrder, t.Kind)).ThenByDescending(t => t.Kind == "ask" ? t.Bytes : 0).ThenByDescending(t => t.Members.Count).ToList();
        RefreshTaskStatus();

        var rows = new List<object>();
        void Sec(string kind, string title, string sub, Color c)
        {
            var items = tasks.Where(t => t.Kind == kind).ToList();
            if (items.Count == 0) return;
            rows.Add(new TaskList.Section(title, sub, c)); rows.AddRange(items);
        }
        Sec("auto", "ERLEDIGE ICH FÜR DICH", "", Theme.Cyan);
        Sec("plan", "SPEICHER NEU ORDNEN", planSub, Theme.Violet);
        Sec("ask", "DEINE ENTSCHEIDUNG", "Nur anhaken, was du wirklich willst.", Theme.Magenta);
        Sec("manual", "SELBST ERLEDIGEN", "Das kann das Programm nicht für dich machen – hier steht, wie es geht.", Theme.Amber);
        Sec("report", "DEIN SYSTEM", "Ausgelesene Werte zum Nachschauen – aufklappen.", Theme.Lime);
        Sec("kept", "BEHALTEN", "Wird nicht mehr vorgeschlagen.", Theme.Dim);
        taskList.SetRows(rows);
        resHead.Invalidate();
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
            int bad = res.Count(r => !r.Ok);
            t.Status = bad == 0 ? "✓ erledigt" : bad == res.Count ? "✕ Fehler" : $"✕ {bad} Fehler";
            t.StatusColor = bad == 0 ? Theme.Lime : Theme.Red;
            t.StatusMsg = string.Join("\n", res.Select(r => (r.Ok ? "✓  " : "✕  ") + r.Msg).Take(12));
            if (bad == 0) t.Checked = false;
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
        overview.FixCount = auto;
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
                    bool undone = Bool(e, "undone");
                    var t = DateTime.TryParse(Str(e, "time"), out var dt) ? dt.ToString("dd.MM.yyyy  HH:mm") : "";
                    var where = Str(e, "kind") == "service" ? "Dienst " + Str(e, "name") : Str(e, "path").Replace("Microsoft.PowerShell.Core\\Registry::", "") + " › " + Str(e, "name");
                    var it = new ListViewItem(t) { Tag = undone ? null : Str(e, "uid"), UseItemStyleForSubItems = false, ForeColor = undone ? Theme.Dim : Theme.Mute, Font = lvUndo.Font };
                    it.SubItems.Add(Str(e, "label"), undone ? Theme.Dim : Theme.Text, Theme.Surface, lvUndo.Font);
                    it.SubItems.Add(where, Theme.Dim, Theme.Surface, lvUndo.Font);
                    it.SubItems.Add(undone ? "zurückgesetzt" : "aktiv", undone ? Theme.Dim : Theme.Lime, Theme.Surface, lvUndo.Font);
                    lvUndo.Items.Add(it);
                }
            }
        }
        catch (Exception ex) { txtLog.AppendText("Rückgängig-Liste nicht lesbar: " + ex.Message + "\r\n"); }
        lvUndo.EndUpdate();
    }

    void StartUndo()
    {
        if (busy) return;
        var ids = lvUndo.CheckedItems.Cast<ListViewItem>().Select(i => i.Tag as string).Where(s => !string.IsNullOrEmpty(s)).ToArray();
        if (ids.Length == 0) { toast.Show("Erst Änderungen anhaken", Theme.Mute); return; }
        if (!NeonDialog.Ask(this, "Rückgängig machen", $"{ids.Length} Änderung(en) auf den vorherigen Stand zurücksetzen?", "Zurücksetzen")) return;
        File.WriteAllText(Path.Combine(WorkDir, "undo-ids.json"), JsonSerializer.Serialize(ids), new UTF8Encoding(false));
        RunEngine("undo", () =>
        {
            LoadFixResults();
            int ok = fixResults.Values.Count(r => r.Ok);
            LoadUndo();
            toast.Show($"{ok} von {ids.Length} zurückgesetzt", ok == ids.Length ? Theme.Lime : Theme.Amber);
        });
    }
}
