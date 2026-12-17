using System.Diagnostics;
using System.Reflection;
using System.Text;

namespace YoumuCompactor;

/// Engine (PowerShell) entpacken, starten, Protokoll lesen.
public partial class MainForm
{
    // ---------------------------------------------------------------- Engine
    /// Engine-Dateien entpacken – nur geänderte Dateien schreiben (schnellerer Start, keine Sperr-Konflikte).
    void ExtractEngine()
    {
        try
        {
            Directory.CreateDirectory(EngineDir);
            Directory.CreateDirectory(Path.Combine(WorkDir, "reports"));
            var asm = Assembly.GetExecutingAssembly();
            foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith("engine\\")))
            {
                try
                {
                    using var s = asm.GetManifestResourceStream(name)!;
                    using var m = new MemoryStream(); s.CopyTo(m);
                    var bytes = m.ToArray();
                    var target = Path.Combine(EngineDir, name.Substring(7));
                    if (File.Exists(target) && new FileInfo(target).Length == bytes.Length && File.ReadAllBytes(target).AsSpan().SequenceEqual(bytes)) continue;
                    File.WriteAllBytes(target, bytes);
                }
                catch (Exception ex) { txtLog.AppendText($"Engine-Datei {name} nicht geschrieben: {ex.Message}\r\n"); }
            }
        }
        catch (Exception ex) { txtLog.AppendText("Engine-Ordner nicht anlegbar: " + ex.Message + "\r\n"); }
    }

    void Post(Action a)
    {
        try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); }
        catch (ObjectDisposedException) { }
        catch (InvalidOperationException) { }
    }

    // ---------------------------------------------------------------- Watchdog
    // Die Engine bricht hängende Schritte selbst ab (Zeitlimit je Schritt). Fällt sie trotzdem aus
    // (z. B. hängt PowerShell komplett), beendet die App sie hier: Schritt läuft deutlich über sein Limit
    // oder es kommt sehr lange gar keine Zeile mehr.
    System.Windows.Forms.Timer? watchdog;
    DateTime stepSince = DateTime.Now, lastLine = DateTime.Now;
    int stepLimit = 600;

    void StartWatchdog(Process proc)
    {
        stepSince = lastLine = DateTime.Now; stepLimit = 600;
        watchdog ??= new System.Windows.Forms.Timer { Interval = 5000 };
        watchdog.Tick -= WatchdogTick; watchdog.Tick += WatchdogTick;
        watchdog.Start();
    }

    void WatchdogTick(object? sender, EventArgs e)
    {
        if (engine is not { HasExited: false } || !busy) { watchdog?.Stop(); return; }
        var now = DateTime.Now;
        bool stepOver = stepLimit > 0 && (now - stepSince).TotalSeconds > stepLimit + 120;
        bool silent = stepLimit > 0 && (now - lastLine).TotalMinutes > 15;
        if (!stepOver && !silent) return;
        watchdog?.Stop();
        txtLog.AppendText($"Watchdog: {ModeName(engineMode)} reagiert seit {(int)(now - stepSince).TotalSeconds} s nicht – wird beendet.\r\n");
        cancelled = true;
        try { engine.Kill(true); } catch { }
        toast.Show($"{ModeName(engineMode)} hing und wurde beendet. Bitte erneut starten.", Theme.Red);
    }

    void RunEngine(string mode, Action<bool> done)
    {
        engineMode = mode; cancelled = false; gotDone = false;
        SetBusy(true);
        txtLog.AppendText($"──── {DateTime.Now:HH:mm:ss}  {ModeName(mode)} ────\r\n");
        var psi = new ProcessStartInfo("powershell.exe",
            $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{Path.Combine(EngineDir, "engine.ps1")}\" -Mode {mode} -Dir \"{WorkDir}\"")
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        try { engine?.Dispose(); } catch { }
        var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        engine = proc;
        proc.OutputDataReceived += (_, e) => { if (e.Data != null) Post(() => HandleLine(e.Data)); };
        proc.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) Post(() => txtLog.AppendText("  ! " + e.Data + "\r\n")); };
        bool finished = false;
        // Erfolg nur, wenn die Engine ihr Ende (@D) gemeldet hat – sonst würde ein alter Bericht als neu gelten
        void Complete() { if (finished) return; finished = true; scanView.Finish(); SetBusy(false); if (!cancelled) done(gotDone); }
        engineDone = () => { gotDone = true; Complete(); Task.Delay(3000).ContinueWith(_ => { try { if (!proc.HasExited) proc.Kill(true); } catch { } }); };
        proc.Exited += (_, _) => Post(Complete);
        try
        {
            proc.Start();
            proc.BeginOutputReadLine(); proc.BeginErrorReadLine();
            StartWatchdog(proc);
        }
        catch (Exception ex)
        {
            txtLog.AppendText("PowerShell ließ sich nicht starten: " + ex.Message + "\r\n");
            Complete();
        }
    }

    static string ModeName(string m) => m == "scan" ? "Scan" : m == "undo" ? "Rückgängig" : "Umsetzen";

    void CancelEngine()
    {
        if (engine is not { HasExited: false }) return;
        if (!NeonDialog.Ask(this, "Abbrechen?", "Der laufende Vorgang wird gestoppt. Bereits erledigte Schritte bleiben erhalten.", "Abbrechen", "Weiter", Theme.Red)) return;
        if (!busy || engine is not { HasExited: false }) return; // inzwischen von selbst fertig
        cancelled = true;
        try { engine.Kill(true); } catch { }
        toast.Show($"{ModeName(engineMode)} abgebrochen", Theme.Amber);
    }

    void HandleLine(string line)
    {
        var p = line.Split('|');
        lastLine = DateTime.Now;
        switch (p[0])
        {
            case "@T": if (engineMode == "scan" && p.Length > 1) scanView.Begin(p[1].Split(';')); break;
            case "@S":
                stepSince = DateTime.Now; stepLimit = p.Length > 2 && int.TryParse(p[2], out var lim) ? lim : 600;
                if (p.Length > 1 && int.TryParse(p[1], out var s) && s >= 0) scanView.StepStart(s);
                break;
            case "@E": if (p.Length >= 4 && int.TryParse(p[1], out var i) && double.TryParse(p[2], out var ms)) { scanView.StepEnd(i, ms, p[3] == "ok"); stepSince = DateTime.Now; } break;
            case "@D": engineDone?.Invoke(); break;
            case "@L": txtLog.AppendText((line.Length > 3 ? line[3..] : "") + "\r\n"); break;
            default: if (line.Trim().Length > 0) txtLog.AppendText("  " + line + "\r\n"); break;
        }
    }
}
