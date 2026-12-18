using System.Diagnostics;
using System.Reflection;
using System.Text;

namespace YoumuCompactor;

/// Engine (PowerShell) entpacken, starten, Protokoll lesen.
public partial class MainForm
{
    // ---------------------------------------------------------------- Engine
    /// Engine-Dateien entpacken – nur geänderte Dateien schreiben (schnellerer Start, keine Sperr-Konflikte).
    /// Läuft vor jedem Start der Engine; false = mindestens eine Datei ist nicht auf dem Stand der App, dann darf die Engine nicht starten.
    bool ExtractEngine()
    {
        bool ok = true;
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
                catch (Exception ex) { ok = false; Protokoll.Fehler("Engine entpacken: " + name, ex); txtLog.AppendText($"Engine-Datei {name} nicht geschrieben: {ex.Message}\r\n"); }
            }
        }
        catch (Exception ex) { ok = false; Protokoll.Fehler("Engine-Ordner anlegen", ex); txtLog.AppendText("Engine-Ordner nicht anlegbar: " + ex.Message + "\r\n"); }
        return ok;
    }

    void Post(Action a)
    {
        try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); }
        catch (ObjectDisposedException) { }
        catch (InvalidOperationException) { }
    }

    // ---------------------------------------------------------------- Watchdog
    // Die Engine bricht hängende Schritte selbst ab (Zeitlimit je Schritt, Leerlauf-Erkennung 3–5 min) und
    // meldet Zwischenstände (@P). Die App greift nur ein, wenn die Engine selbst ausgefallen ist:
    //  - der Schritt läuft länger als sein Limit + 300 s UND es kam seit über 5 min keine Zeile (auch kein @P), oder
    //  - es kam seit über 20 min gar keine Zeile.
    // Schritte ohne Limit (stepLimit = 0, z. B. Umzüge) überwacht der Wächter nicht.
    System.Windows.Forms.Timer? watchdog;
    DateTime stepSince = DateTime.Now, lastLine = DateTime.Now;
    int stepLimit = EngineZeile.StandardLimit;

    void StartWatchdog(Process proc)
    {
        stepSince = lastLine = DateTime.Now; stepLimit = EngineZeile.StandardLimit;
        watchdog ??= new System.Windows.Forms.Timer { Interval = 5000 };
        watchdog.Tick -= WatchdogTick; watchdog.Tick += WatchdogTick;
        watchdog.Start();
    }

    void WatchdogTick(object? sender, EventArgs e)
    {
        if (engine is not { HasExited: false } || !busy) { watchdog?.Stop(); return; }
        var now = DateTime.Now;
        double quiet = (now - lastLine).TotalMinutes;
        bool stepOver = stepLimit > 0 && (now - stepSince).TotalSeconds > stepLimit + 300 && quiet > 5;
        bool silent = stepLimit > 0 && quiet > 20;
        if (!stepOver && !silent) return;
        watchdog?.Stop();
        txtLog.AppendText($"Watchdog: {ModeName(engineMode)} meldet sich seit {(int)(quiet * 60)} s nicht mehr – wird beendet.\r\n");
        cancelled = true;
        try { engine.Kill(true); } catch (Exception ex) { Protokoll.Fehler("Watchdog: Engine beenden", ex); }
        Taskbar.Set(Handle, Taskbar.State.Error, scanView.Estimate().Pct);
        toast.Show($"{ModeName(engineMode)} hing und wurde beendet. Bitte erneut starten.", Theme.Red);
    }

    void RunEngine(string mode, Action<bool> done)
    {
        engineMode = mode; cancelled = false; gotDone = false;
        try { File.Delete(Path.Combine(WorkDir, "skip.flag")); } catch (Exception ex) { Protokoll.Fehler("Start: skip.flag löschen", ex); }
        SetBusy(true);
        txtLog.AppendText($"──── {DateTime.Now:HH:mm:ss}  {ModeName(mode)} ────\r\n");
        // Vor jedem Start abgleichen: die Engine läuft erhöht und darf nur die Skripte dieser App-Fassung ausführen
        if (!ExtractEngine()) { scanView.Finish(); SetBusy(false); toast.Show("Engine nicht aktuell – nicht gestartet, siehe Protokoll", Theme.Red); done(false); return; }
        var psi = new ProcessStartInfo("powershell.exe",
            $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{Path.Combine(EngineDir, "engine.ps1")}\" -Mode {mode} -Dir \"{WorkDir}\"")
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        try { engine?.Dispose(); } catch (Exception ex) { Protokoll.Fehler("Start: alte Engine freigeben", ex); }
        var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        engine = proc;
        proc.OutputDataReceived += (_, e) => { if (e.Data != null) Post(() => HandleLine(e.Data)); };
        proc.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) Post(() => txtLog.AppendText("  ! " + e.Data + "\r\n")); };
        bool finished = false;
        // Erfolg nur, wenn die Engine ihr Ende (@D) gemeldet hat – sonst würde ein alter Bericht als neu gelten
        void Complete() { if (finished) return; finished = true; scanView.Finish(); SetBusy(false); if (!cancelled) done(gotDone); }
        engineDone = () => { gotDone = true; Complete(); Task.Delay(3000).ContinueWith(_ => { try { if (!proc.HasExited) proc.Kill(true); } catch (Exception ex) { Protokoll.Fehler("Engine nach Ende beenden", ex); } }); };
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
        try { engine.Kill(true); } catch (Exception ex) { Protokoll.Fehler("Abbrechen: Engine beenden", ex); }
        toast.Show($"{ModeName(engineMode)} abgebrochen", Theme.Amber);
    }

    /// »Überspringen«: schreibt skip.flag mit dem Index des laufenden Schritts; die Engine bricht ihn ab und meldet @E …|skip.
    void SkipStep()
    {
        if (!busy || engine is not { HasExited: false }) return;
        int i = scanView.RequestSkip();
        if (i < 0) return;
        try { File.WriteAllText(Path.Combine(WorkDir, "skip.flag"), i.ToString(), new UTF8Encoding(false)); txtLog.AppendText($"Überspringen angefordert: Schritt {i + 1}\r\n"); }
        catch (Exception ex) { toast.Show("Überspringen nicht möglich: " + ex.Message, Theme.Red); }
    }

    void HandleLine(string line)
    {
        var z = EngineZeile.Lesen(line);
        lastLine = DateTime.Now;
        switch (z.Art)
        {
            case ZeilenArt.Schritte: if (engineMode == "scan") scanView.Begin(z.Schritte); break;
            case ZeilenArt.SchrittStart:
                stepSince = DateTime.Now; stepLimit = z.Limit;
                if (z.Index >= 0) scanView.StepStart(z.Index, z.Sekunden);
                break;
            case ZeilenArt.SchrittEnde:
                scanView.StepEnd(z.Index, z.Sekunden, z.Zustand, z.Text);
                stepSince = DateTime.Now;
                break;
            case ZeilenArt.Zwischenstand: scanView.StepNote(z.Index, z.Text); break;
            case ZeilenArt.Fertig: engineDone?.Invoke(); break;
            case ZeilenArt.Meldung: txtLog.AppendText(z.Text + "\r\n"); break;
            case ZeilenArt.Text: txtLog.AppendText("  " + z.Text + "\r\n"); break;
        }
    }
}
