using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using PcOpt;

namespace YoumuCompactor;

/// Live-Sensoren + CPU-Belastungstest mit Bewertung der Kühlung.
public class SensorPanel : UserControl
{
    readonly string workDir;
    readonly ListView lv = new();
    readonly Gauges gauges = new();
    readonly NeonButton btnStress = new("Belastungstest  60 s", true) { Width = 220, Glyph = "\uE945" };
    readonly NeonButton btnInstall = new("Core Temp installieren") { Width = 230, Glyph = "\uE896", Visible = false };
    readonly Label lblSource = new();
    readonly Chart chart = new();
    readonly Verdict verdict = new();
    readonly System.Windows.Forms.Timer timer = new() { Interval = 1000 };
    readonly Dictionary<string, (double Min, double Max)> minMax = new();
    readonly Dictionary<string, ListViewItem> rows = new();

    long lastIdle, lastKernel, lastUser;
    double cpuLoad;
    List<(string Label, string Unit, double Value, string Kind)> gpu = new();
    DateTime lastGpu = DateTime.MinValue;
    bool gpuBusy;

    CancellationTokenSource stressCts;
    readonly List<(double T, double Temp, double Clock, double Load)> samples = new();
    DateTime stressStart;
    double idleTemp = double.NaN;
    const int StressSeconds = 60;

    public SensorPanel(string workDir)
    {
        this.workDir = workDir;
        BackColor = Theme.Bg; ForeColor = Theme.Text; Dock = DockStyle.Fill; DoubleBuffered = true;

        var top = new BackdropFlow { Dock = DockStyle.Top, Height = 50, WrapContents = false };
        lblSource.AutoSize = true; lblSource.ForeColor = Theme.Mute; lblSource.Font = Theme.Ui(9f); lblSource.Margin = new Padding(10, 12, 0, 0); lblSource.BackColor = Color.Transparent;
        top.Controls.AddRange(new Control[] { btnStress, btnInstall, lblSource });
        btnStress.Click += (_, _) => ToggleStress();
        btnInstall.Click += (_, _) => InstallCoreTemp();

        gauges.Dock = DockStyle.Top; gauges.Height = 126;

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, BackColor = Theme.Bg, SplitterWidth = 16 };
        split.Panel1.BackColor = Theme.Bg; split.Panel2.BackColor = Theme.Bg;
        split.Paint += (_, e) => Deco.Backdrop(e.Graphics, split);
        Theme.Style(lv, 30);
        lv.Columns.Add("Sensor", 200); lv.Columns.Add("Aktuell", 104); lv.Columns.Add("Min", 100); lv.Columns.Add("Max", 100); lv.Columns.Add("Quelle", 96);
        Theme.FillFirstColumn(lv);
        lv.Dock = DockStyle.Fill;
        split.Panel1.Controls.Add(lv);
        verdict.Dock = DockStyle.Top; verdict.Height = 150;
        chart.Dock = DockStyle.Fill;
        var gap = new BackdropPanel { Dock = DockStyle.Top, Height = 14 };
        split.Panel2.Controls.Add(chart); split.Panel2.Controls.Add(gap); split.Panel2.Controls.Add(verdict);

        var gap0 = new BackdropPanel { Dock = DockStyle.Top, Height = 12 };
        Controls.Add(split); Controls.Add(gap0); Controls.Add(gauges); Controls.Add(top);
        Load += (_, _) => { split.SplitterDistance = (int)(Width * 0.52); LoadLastStress(); };
        timer.Tick += (_, _) => Tick();
        timer.Start();
        GetSystemTimes(out lastIdle, out lastKernel, out lastUser);
    }

    protected override void OnPaintBackground(PaintEventArgs e) => Deco.Backdrop(e.Graphics, this);

    async void InstallCoreTemp()
    {
        // Core Temp ist Fremdsoftware mit eigener Lizenz; ohne ausdrückliche Zustimmung wird nichts installiert.
        if (!NeonDialog.Ask(FindForm()!, "Core Temp installieren?",
            "Für die CPU-Temperatur wird das Programm »Core Temp« von Alcpu installiert (Quelle: winget, Paket ALCPU.CoreTemp).\n\nFür Core Temp gelten die Lizenzbedingungen des Herstellers. Mit »Installieren« stimmst du ihnen zu; nachlesen kannst du sie auf alcpu.com/CoreTemp.",
            "Installieren", "Abbrechen")) return;
        btnInstall.Enabled = false; btnInstall.Text = "Installiere …";
        string fehler = null;
        try
        {
            var psi = new ProcessStartInfo("winget", "install --id ALCPU.CoreTemp -e --silent --accept-package-agreements --accept-source-agreements") { UseShellExecute = false, CreateNoWindow = true };
            using var p = Process.Start(psi)!;
            await p.WaitForExitAsync();
            if (p.ExitCode == 0) SensorHost.EnsureAsync();
            else fehler = $"winget meldet Fehlercode {p.ExitCode}.";
        }
        catch (Exception ex) { Protokoll.Fehler("SensorPanel.InstallCoreTemp", ex); fehler = "winget konnte nicht gestartet werden."; }
        btnInstall.Text = "Core Temp installieren"; btnInstall.Enabled = true;
        if (fehler != null)
            NeonDialog.Ask(FindForm()!, "Installation fehlgeschlagen", fehler + "\n\nCore Temp wurde nicht installiert. Prüfe die Internetverbindung und probiere es erneut, oder installiere Core Temp von Hand von alcpu.com/CoreTemp.", "OK", "Schließen", Theme.Red);
    }

    // ---------------------------------------------------------------- Messen
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [StructLayout(LayoutKind.Sequential)]
    struct MEMSTAT { public uint Len, Load; public ulong TotPhys, AvailPhys, TotPage, AvailPage, TotVirt, AvailVirt, AvailExt; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMSTAT m);

    void Tick()
    {
        GetSystemTimes(out var i, out var k, out var u);
        long di = i - lastIdle, dk = k - lastKernel, du = u - lastUser;
        if (dk + du > 0) cpuLoad = Math.Clamp(100.0 * (dk + du - di) / (dk + du), 0, 100);
        lastIdle = i; lastKernel = k; lastUser = u;
        if (!Visible && stressCts == null) return;

        List<SensorValue> sv;
        try { sv = Sensors.Read(); } catch (Exception ex) { Protokoll.Fehler("SensorPanel.Tick", ex); sv = new(); }
        var src = sv.Select(s => s.Source).Distinct().ToList();
        var t = Sensors.Find(sv, "cputemp");
        lblSource.Text = t != null ? "Quelle: " + string.Join(", ", src) + " · nvidia-smi · Windows"
            : SensorHost.State switch
            {
                "needadmin" => "CPU-Temperatur braucht Adminrechte",
                "missing" => "Für die CPU-Temperatur fehlt Core Temp",
                "" => "Temperaturquelle wird gestartet …",
                "failed" => "Core Temp lief nicht an – CPU-Temperatur nicht verfügbar. App neu starten oder Core Temp prüfen",
                _ => "CPU-Temperatur nicht verfügbar"
            };
        lblSource.ForeColor = t != null ? Theme.Mute : Theme.Amber;
        btnInstall.Visible = t == null && SensorHost.State == "missing";

        if (!gpuBusy && (DateTime.Now - lastGpu).TotalSeconds > 2) { gpuBusy = true; lastGpu = DateTime.Now; _ = Task.Run(QueryGpu); }
        var m = new MEMSTAT { Len = (uint)Marshal.SizeOf<MEMSTAT>() }; GlobalMemoryStatusEx(ref m);
        var c = Sensors.Find(sv, "cpuclock");
        var gt = gpu.FirstOrDefault(x => x.Kind == "temp");
        var gl = gpu.FirstOrDefault(x => x.Label == "GPU-Auslastung");

        gauges.Set(0, "CPU", t != null ? $"{t.Value:0}°" : "—", t != null ? Temp(t.Value, 70, 85) : Theme.Dim, $"{cpuLoad:0} % Last" + (c != null ? $" · {c.Value / 1000:0.00} GHz" : ""), t != null ? t.Value / 100 : cpuLoad / 100);
        gauges.Set(1, "GPU", gt.Label != null ? $"{gt.Value:0}°" : "—", gt.Label != null ? Temp(gt.Value, 75, 85) : Theme.Dim, gl.Label != null ? $"{gl.Value:0} % Last" : "", gt.Label != null ? gt.Value / 100 : 0);
        gauges.Set(2, "RAM", $"{m.Load} %", m.Load >= 90 ? Theme.Red : m.Load >= 80 ? Theme.Amber : Theme.Cyan, $"{(m.TotPhys - m.AvailPhys) / 1073741824.0:0.0} / {m.TotPhys / 1073741824.0:0} GB", m.Load / 100.0);
        var dt = sv.Where(s => s.Kind == "disktemp").OrderByDescending(s => s.Value).FirstOrDefault();
        var vu = gpu.FirstOrDefault(x => x.Label == "Grafikspeicher belegt"); var vt = gpu.FirstOrDefault(x => x.Kind == "total");
        if (dt != null) gauges.Set(3, "SSD", $"{dt.Value:0}°", Temp(dt.Value, 55, 65), Short(dt.Group, 22), dt.Value / 100);
        else if (vt.Label != null && vt.Value > 0) gauges.Set(3, "VRAM", $"{vu.Value / vt.Value * 100:0} %", Theme.Violet, $"{vu.Value / 1024:0.0} / {vt.Value / 1024:0} GB", vu.Value / vt.Value);
        gauges.Invalidate();

        lv.BeginUpdate();
        Set("cpu-load", "CPU-Auslastung", cpuLoad, "%", "Windows");
        if (t != null) Set("cpu-temp", "CPU-Temperatur", t.Value, "°C", t.Source, Temp(t.Value, 70, 85));
        if (c != null) Set("cpu-clock", "CPU-Takt", c.Value, "MHz", c.Source);
        var p = Sensors.Find(sv, "cpupower"); if (p != null) Set("cpu-power", "CPU-Leistung", p.Value, "W", p.Source);
        foreach (var o in sv.Where(s => s.Source == "Core Temp" && s.Label.StartsWith("Kern")))
            Set("ct-" + o.Label, "CPU " + o.Label, o.Value, "°C", o.Source, Temp(o.Value, 70, 85));
        foreach (var g in gpu.Where(x => x.Kind != "total").ToList()) Set("gpu-" + g.Label, g.Label, g.Value, g.Unit, "nvidia-smi", g.Kind == "temp" ? Temp(g.Value, 75, 85) : null);
        var gh = Sensors.Find(sv, "gpuhotspot"); if (gh != null) Set("gpu-hot", "GPU-Hotspot", gh.Value, "°C", gh.Source, Temp(gh.Value, 85, 95));
        Set("ram", "Arbeitsspeicher belegt", m.Load, "%", "Windows", m.Load >= 90 ? Theme.Red : m.Load >= 80 ? Theme.Amber : null);
        foreach (var d in sv.Where(s => s.Kind == "disktemp")) Set("disk-" + d.Group + d.Label, Short(d.Group, 34), d.Value, "°C", d.Source, Temp(d.Value, 55, 65));
        foreach (var f in sv.Where(s => s.Type == "fan" && s.Value > 0)) Set("fan-" + f.Group + f.Label, "Lüfter " + f.Label, f.Value, "U/min", f.Source);
        lv.EndUpdate();

        if (stressCts != null) StressSample(t, c);
    }

    static string Short(string s, int n) => s.Length > n ? s[..n] + "…" : s;
    static Color Temp(double v, double warn, double bad) => v >= bad ? Theme.Red : v >= warn ? Theme.Amber : Theme.Lime;

    void Set(string key, string label, double value, string unit, string src, Color? col = null)
    {
        if (double.IsNaN(value)) return;
        if (!minMax.TryGetValue(key, out var mm)) mm = (value, value);
        mm = (Math.Min(mm.Min, value), Math.Max(mm.Max, value)); minMax[key] = mm;
        string F(double v) => (unit is "MHz" or "U/min" or "MB" ? v.ToString("0") : v.ToString("0.0")) + " " + unit;
        if (!rows.TryGetValue(key, out var it))
        {
            it = new ListViewItem(label) { UseItemStyleForSubItems = false, ForeColor = Theme.Text, Font = lv.Font };
            for (int i = 0; i < 4; i++) it.SubItems.Add("", Theme.Mute, Theme.Surface, lv.Font);
            rows[key] = it; lv.Items.Add(it);
        }
        it.SubItems[1].Text = F(value); it.SubItems[1].ForeColor = col ?? Theme.Text;
        it.SubItems[2].Text = F(mm.Min); it.SubItems[3].Text = F(mm.Max); it.SubItems[4].Text = src;
    }

    void QueryGpu()
    {
        var res = new List<(string, string, double, string)>();
        try
        {
            var smi = File.Exists(@"C:\Windows\System32\nvidia-smi.exe") ? @"C:\Windows\System32\nvidia-smi.exe" : "nvidia-smi.exe";
            var psi = new ProcessStartInfo(smi, "--query-gpu=temperature.gpu,utilization.gpu,clocks.gr,power.draw,fan.speed,memory.used,memory.total --format=csv,noheader,nounits")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using var pr = Process.Start(psi)!;
            var line = pr.StandardOutput.ReadLine() ?? ""; pr.WaitForExit(3000);
            var v = line.Split(',').Select(x => double.TryParse(x.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : double.NaN).ToArray();
            if (v.Length >= 6)
            {
                res.Add(("GPU-Temperatur", "°C", v[0], "temp")); res.Add(("GPU-Auslastung", "%", v[1], ""));
                res.Add(("GPU-Takt", "MHz", v[2], "")); res.Add(("GPU-Leistung", "W", v[3], ""));
                res.Add(("GPU-Lüfter", "%", v[4], "")); res.Add(("Grafikspeicher belegt", "MB", v[5], ""));
                if (v.Length >= 7) res.Add(("Grafikspeicher gesamt", "MB", v[6], "total"));
            }
        }
        catch (Exception ex) { Protokoll.Fehler("SensorPanel.QueryGpu", ex); }
        gpu = res; gpuBusy = false;
    }

    // ---------------------------------------------------------------- Belastungstest
    void ToggleStress()
    {
        if (stressCts != null) { StopStress(true); return; }
        var t = Sensors.Find(Sensors.Read(), "cputemp");
        var body = "Alle CPU-Kerne laufen 60 Sekunden unter Volllast. Lüfter werden lauter. Jederzeit abbrechbar.";
        if (t == null) body += "\n\nKeine CPU-Temperatur verfügbar – es werden nur Takt und Last gemessen.";
        if (!NeonDialog.Ask(FindForm()!, "Belastungstest", body, "Starten")) return;

        idleTemp = t?.Value ?? double.NaN;
        samples.Clear(); chart.Samples = samples; chart.Invalidate();
        stressCts = new CancellationTokenSource();
        var tok = stressCts.Token;
        stressStart = DateTime.Now;
        for (int i = 0; i < Environment.ProcessorCount; i++)
        {
            new Thread(() =>
            {
                double x = 1.0001;
                while (!tok.IsCancellationRequested) for (int j = 0; j < 200000; j++) x = Math.Sqrt(x * 1.0000001 + j) * 0.999999 + Math.Sin(x);
                GC.KeepAlive(x);
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
        }
        btnStress.Text = "Abbrechen"; btnStress.Glyph = "\uE711"; btnStress.Accent = Theme.Red;
        verdict.Set("LÄUFT", Theme.Cyan, "", "");
    }

    void StressSample(SensorValue t, SensorValue c)
    {
        double sec = (DateTime.Now - stressStart).TotalSeconds;
        samples.Add((sec, t?.Value ?? double.NaN, c?.Value ?? double.NaN, cpuLoad));
        chart.Invalidate();
        verdict.Set($"{Math.Max(0, StressSeconds - (int)sec)} s", Theme.Cyan, $"Last {cpuLoad:0} %" + (t != null ? $"  ·  {t.Value:0.0} °C" : "") + (c != null ? $"  ·  {c.Value:0} MHz" : ""), "", Math.Min(1, sec / StressSeconds));
        if (sec >= StressSeconds) StopStress(false);
    }

    void StopStress(bool cancelled)
    {
        stressCts?.Cancel(); stressCts = null;
        btnStress.Text = "Belastungstest  60 s"; btnStress.Glyph = "\uE945"; btnStress.Accent = Theme.Cyan;
        if (cancelled || samples.Count < 20) { verdict.Set("ABGEBROCHEN", Theme.Mute, "", ""); return; }
        Evaluate();
    }

    void Evaluate()
    {
        var temps = samples.Where(s => !double.IsNaN(s.Temp)).ToList();
        var clocks = samples.Where(s => !double.IsNaN(s.Clock) && s.Clock > 0).ToList();
        string rating, advice; var sb = new StringBuilder();
        if (temps.Count > 0)
        {
            double max = temps.Max(s => s.Temp);
            sb.Append($"{idleTemp:0} → {max:0} °C");
            rating = max < 70 ? "sehr gut" : max < 80 ? "gut" : max < 90 ? "akzeptabel" : "schlecht";
            advice = rating switch
            {
                "sehr gut" => "Viel Reserve.",
                "gut" => "Kühlung arbeitet einwandfrei.",
                "akzeptabel" => "Wenig Reserve: Staub entfernen, Lüfterkurve anpassen.",
                _ => "Zu heiß: Kühler-Montage, Wärmeleitpaste, Gehäuselüfter prüfen. Undervolting hilft."
            };
        }
        else { rating = "unbekannt"; advice = "Ohne Temperaturquelle keine Bewertung."; }
        if (clocks.Count > 20)
        {
            double first = clocks.Take(8).Average(s => s.Clock), last = clocks.Skip(clocks.Count - 15).Average(s => s.Clock);
            sb.Append($"  ·  {first:0} → {last:0} MHz");
            if (last < first * 0.9) { advice += " Takt fällt ab (Drosselung)."; if (rating is "sehr gut" or "gut") rating = "akzeptabel"; }
        }
        var col = rating switch { "sehr gut" or "gut" => Theme.Lime, "akzeptabel" => Theme.Amber, "schlecht" => Theme.Red, _ => Theme.Mute };
        verdict.Set(rating.ToUpperInvariant(), col, sb.ToString(), advice);
        try
        {
            var json = JsonSerializer.Serialize(new { time = DateTime.Now.ToString("s"), rating, summary = sb.ToString(), advice, maxTemp = temps.Count > 0 ? temps.Max(s => s.Temp) : (double?)null });
            File.WriteAllText(Path.Combine(workDir, "stress-last.json"), json, new UTF8Encoding(false));
        }
        catch (Exception ex) { Protokoll.Fehler("SensorPanel.SpeichereStress", ex); }
    }

    void LoadLastStress()
    {
        try
        {
            var f = Path.Combine(workDir, "stress-last.json");
            if (!File.Exists(f)) { verdict.Set("KEIN TEST", Theme.Dim, "", ""); return; }
            using var d = JsonDocument.Parse(File.ReadAllText(f));
            var r = d.RootElement; var rating = r.GetProperty("rating").GetString()!;
            var col = rating switch { "sehr gut" or "gut" => Theme.Lime, "akzeptabel" => Theme.Amber, "schlecht" => Theme.Red, _ => Theme.Mute };
            verdict.Set(rating.ToUpperInvariant(), col, r.GetProperty("summary").GetString(), $"{DateTime.Parse(r.GetProperty("time").GetString()!):dd.MM.yyyy HH:mm}  ·  {r.GetProperty("advice").GetString()}");
        }
        catch (Exception ex) { Protokoll.Fehler("SensorPanel.LoadLastStress", ex); }
    }

    protected override void Dispose(bool disposing) { stressCts?.Cancel(); timer.Dispose(); base.Dispose(disposing); }

    // ---------------------------------------------------------------- Kacheln
    class Gauges : Control
    {
        readonly (string Name, string Value, Color Col, string Sub, double Frac)[] v = new (string, string, Color, string, double)[4];
        public Gauges() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); }
        public void Set(int i, string n, string val, Color c, string sub, double frac) => v[i] = (n, val, c, sub, Math.Clamp(frac, 0, 1));
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Deco.Backdrop(g, this); Theme.Hq(g);
            float w = (Width - 14 * 3) / 4f;
            using var nf = Theme.Ui(8f, FontStyle.Bold);
            using var vf = Theme.Display(26f);
            using var sf = Theme.Ui(8.5f);
            for (int i = 0; i < 4; i++)
            {
                var (n, val, c, sub, frac) = v[i];
                if (n == null) continue;
                var r = new RectangleF(i * (w + 14), 0, w, Height - 2);
                Theme.Glass(g, r, 12, c == Theme.Dim ? Theme.Mute : c);
                Txt.Draw(g, n, nf, new Point((int)r.X + 16, (int)r.Y + 14), Theme.Mute);
                Theme.GlowText(g, val, vf, c, new PointF(r.X + 16, r.Y + 36), 6);
                Txt.Draw(g, sub, sf, new Rectangle((int)r.X + 16, (int)r.Y + 80, (int)r.Width - 24, 18), Theme.Mute, TextFormatFlags.EndEllipsis);
                Theme.Bar(g, new RectangleF(r.X + 16, r.Bottom - 16, r.Width - 32, 4), frac, Theme.Mix(c, Theme.Cyan, 0.3), c, false);
            }
        }
    }

    class Verdict : Control
    {
        string head = "", line1 = "", line2 = ""; Color col = Theme.Dim; double prog = -1;
        public Verdict() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); }
        public void Set(string h, Color c, string l1, string l2, double p = -1) { head = h; col = c; line1 = l1; line2 = l2; prog = p; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Deco.Backdrop(g, this); Theme.Hq(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 2, Height - 2);
            Theme.Glass(g, r, 12, col == Theme.Dim ? Theme.Mute : col);
            // Youmu schaut beim Belastungstest mit (Avatar-Ring in der Farbe des Ergebnisses)
            bool av = Width > 360;
            if (av) { YoumuArt.Avatar(g, new RectangleF(Width - 92, 18, 68, 68), col == Theme.Dim ? Theme.Cyan : col); Deco.Sparkle(g, new PointF(Width - 98, 24), 3f, Theme.Magenta, 190); }
            int tw = Width - 36 - (av ? 100 : 0);
            using var lf = Theme.Ui(8f, FontStyle.Bold);
            Txt.Draw(g, "KÜHLUNG UNTER VOLLLAST", lf, new Point(18, 14), Theme.Mute);
            using var hf = Theme.Display(24f);
            Theme.GlowText(g, head, hf, col, new PointF(18, 36), 7);
            using var tf = Theme.Ui(9.5f);
            Txt.Draw(g, line1, tf, new Rectangle(18, 82, tw, 20), Theme.Text, TextFormatFlags.EndEllipsis);
            Txt.Draw(g, line2, tf, new Rectangle(18, 104, tw, 40), Theme.Mute, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
            if (prog >= 0) Theme.Bar(g, new RectangleF(18, Height - 20, Width - 38, 5), prog, Theme.Cyan, Theme.Magenta);
        }
    }

    class Chart : Control
    {
        public List<(double T, double Temp, double Clock, double Load)> Samples = new();
        public Chart() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Deco.Backdrop(g, this); Theme.Hq(g);
            var card = new RectangleF(0.5f, 0.5f, Width - 2, Height - 2);
            Theme.Glass(g, card, 12, Theme.Mute);
            using var f = Theme.Ui(8f);
            using var lf = Theme.Ui(8f, FontStyle.Bold);
            Txt.Draw(g, "TEMPERATUR", lf, new Point(18, 14), Theme.Magenta);
            Txt.Draw(g, "LAST", lf, new Point(110, 14), Theme.Cyan);
            var r = new Rectangle(52, 44, Width - 100, Height - 80);
            if (r.Width < 60 || r.Height < 60) return;
            using var grid = new Pen(Theme.A(Theme.Line, 180)) { DashStyle = DashStyle.Dot };
            for (int i = 0; i <= 4; i++)
            {
                int y = r.Bottom - r.Height * i / 4; g.DrawLine(grid, r.Left, y, r.Right, y);
                Txt.Draw(g, $"{30 + 17.5 * i:0}°", f, new Point(14, y - 8), Theme.Dim);
                Txt.Draw(g, $"{25 * i}%", f, new Point(r.Right + 8, y - 8), Theme.Dim);
            }
            Txt.Draw(g, "0 s", f, new Point(r.Left, r.Bottom + 6), Theme.Dim);
            Txt.Draw(g, $"{StressSeconds} s", f, new Point(r.Right - 26, r.Bottom + 6), Theme.Dim);
            if (Samples.Count < 2) return;
            PointF P(double t, double v, double lo, double hi) => new((float)(r.Left + r.Width * Math.Min(1, t / StressSeconds)), (float)(r.Bottom - r.Height * Math.Clamp((v - lo) / (hi - lo), 0, 1)));
            var lp = Samples.Select(s => P(s.T, s.Load, 0, 100)).ToArray();
            for (int i = 3; i >= 1; i--) { using var gp = new Pen(Theme.A(Theme.Cyan, 22), 2 + i * 3) { LineJoin = LineJoin.Round }; g.DrawLines(gp, lp); }
            using (var pl = new Pen(Theme.Cyan, 2) { LineJoin = LineJoin.Round }) g.DrawLines(pl, lp);
            var tp = Samples.Where(s => !double.IsNaN(s.Temp)).Select(s => P(s.T, s.Temp, 30, 100)).ToArray();
            if (tp.Length > 1)
            {
                for (int i = 3; i >= 1; i--) { using var gp = new Pen(Theme.A(Theme.Magenta, 26), 2.5f + i * 3) { LineJoin = LineJoin.Round }; g.DrawLines(gp, tp); }
                using var pt = new Pen(Theme.Magenta, 2.5f) { LineJoin = LineJoin.Round }; g.DrawLines(pt, tp);
            }
        }
    }
}
