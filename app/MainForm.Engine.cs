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
    System.Windows.Forms.Timer watchdog;
    DateTime stepSince = DateTime.Now, lastLine = DateTime.Now;
    int stepLimit = EngineZeile.StandardLimit;

    void StartWatchdog(Process proc)
    {
        stepSince = lastLine = DateTime.Now; stepLimit = EngineZeile.StandardLimit;
        watchdog ??= new System.Windows.Forms.Timer { Interval = 5000 };
        watchdog.Tick -= WatchdogTick; watchdog.Tick += WatchdogTick;
        watchdog.Start();
    }

    void WatchdogTick(object sender, EventArgs e)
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
        FehlerZeigen(FehlerTexte.Haengt(ModeName(engineMode)));
    }

    void RunEngine(string mode, Action<bool> done)
    {
        engineMode = mode; cancelled = false; gotDone = false; stoppAngefordert = false;
        scanView.BtnCancel.Text = "Abbrechen";
        // Marken vom letzten Lauf dürfen den neuen nicht beeinflussen
        foreach (var marke in new[] { "skip.flag", AbbruchRegeln.StoppMarke })
            try { File.Delete(Path.Combine(WorkDir, marke)); } catch (Exception ex) { Protokoll.Fehler("Start: " + marke + " löschen", ex); }
        SetBusy(true);
        txtLog.AppendText($"──── {DateTime.Now:HH:mm:ss}  {ModeName(mode)} ────\r\n");
        // Vor jedem Start abgleichen: die Engine läuft erhöht und darf nur die Skripte dieser App-Fassung ausführen
        if (!ExtractEngine()) { scanView.Finish(); SetBusy(false); FehlerZeigen(FehlerTexte.StartNichtMoeglich()); return; }   // ohne done: der Fehler steht schon auf dem Bildschirm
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

    bool stoppAngefordert;

    /// Abbrechen: Scan sofort beenden; Umsetzen und Rückgängig erst nach dem laufenden Schritt (stop.flag), erst der zweite Klick beendet hart.
    void CancelEngine()
    {
        var weg = AbbruchRegeln.Waehle(engineMode, engine is { HasExited: false }, stoppAngefordert);
        if (weg == AbbruchWeg.Nichts || !AbbruchBestaetigen(weg, engineMode)) return;
        if (!busy || engine is not { HasExited: false }) return; // inzwischen von selbst fertig
        if (weg == AbbruchWeg.NachSchritt) { StoppMarkeSetzen(); return; }
        cancelled = true;
        try { engine.Kill(true); } catch (Exception ex) { Protokoll.Fehler("Abbrechen: Engine beenden", ex); }
        toast.Show($"{ModeName(engineMode)} abgebrochen", Theme.Amber);
    }

    bool AbbruchBestaetigen(AbbruchWeg weg, string modus)
    {
        var f = AbbruchRegeln.Frage(modus, weg);
        return NeonDialog.Ask(this, f.Titel, f.Text, f.Ja, f.Nein, f.Warnung ? Theme.Red : Theme.Amber, Mascot.Mood.Worried);
    }

    void StoppMarkeSetzen()
    {
        try { File.WriteAllText(Path.Combine(WorkDir, AbbruchRegeln.StoppMarke), "stop", new UTF8Encoding(false)); }
        catch (Exception ex) { Protokoll.Fehler("Abbrechen: stop.flag schreiben", ex); FehlerZeigen(FehlerTexte.StoppNichtMoeglich()); return; }
        stoppAngefordert = true;
        scanView.BtnCancel.Text = "Sofort beenden";
        txtLog.AppendText("Stopp angefordert: nach dem laufenden Schritt startet nichts Neues\r\n");
        toast.Show("Stopp angemeldet – nach dem laufenden Schritt ist Schluss", Theme.Amber);
    }

    /// Öffnet einen stehenbleibenden Fehlerdialog; »Protokoll öffnen« wechselt auf die Protokoll-Seite.
    void FehlerZeigen(FehlerText f)
    {
        if (NeonDialog.Ask(this, f.Titel, f.Text, "Protokoll öffnen", "Schließen", Theme.Red, Mascot.Mood.Worried)) ShowPage("log");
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

enum AbbruchWeg
{
    Nichts,             // nichts läuft
    Sofort,             // Scan: sofort beenden, es ist nichts halb fertig
    NachSchritt,        // Umsetzen/Rückgängig, erster Klick: Stopp-Marke, der laufende Schritt endet von selbst
    SofortMitWarnung    // zweiter Klick: harter Abbruch, der Schritt kann halb fertig bleiben
}

record AbbruchFrage(string Titel, string Text, string Ja, string Nein, bool Warnung);
record FehlerText(string Titel, string Text);

/// Entscheidet ohne Fenster, welcher Abbruch-Weg gilt, und liefert die Texte des Abbrechen-Dialogs.
static class AbbruchRegeln
{
    public const string StoppMarke = "stop.flag";   // dieselbe Datei prüft Test-StoppMarke in engine\fixes.ps1

    public static AbbruchWeg Waehle(string modus, bool laeuft, bool stoppAngefordert) =>
        !laeuft ? AbbruchWeg.Nichts
        : modus == "scan" ? AbbruchWeg.Sofort
        : stoppAngefordert ? AbbruchWeg.SofortMitWarnung : AbbruchWeg.NachSchritt;

    /// »Gestoppt – Rest nicht gestartet« stimmt nur, wenn wegen des Stopps wirklich ein Schritt offen blieb (Zustand »open«); kam der Stopp erst nach dem letzten Schritt, nicht.
    public static bool RestNichtGestartet(bool gestoppt, IEnumerable<string> zustaende) => gestoppt && zustaende.Any(z => z == "open");

    public static AbbruchFrage Frage(string modus, AbbruchWeg weg) => weg switch
    {
        AbbruchWeg.SofortMitWarnung => new("Sofort beenden",
            "Achtung: Der laufende Schritt wird hart abgebrochen. Ein Verschieben oder eine Deinstallation kann dabei halb fertig bleiben (Dateien doppelt oder fehlend, Programm halb entfernt).\n\nBesser noch kurz warten: Der Schritt endet von selbst, danach startet nichts Neues.",
            "Sofort beenden", "Weiterlaufen lassen", true),
        AbbruchWeg.NachSchritt => new("Vorgang abbrechen",
            "Der laufende Schritt wird noch zu Ende geführt, damit nichts halb fertig bleibt (zum Beispiel beim Verschieben oder Deinstallieren). Danach startet kein weiterer Schritt. Bereits erledigte Schritte bleiben erhalten.",
            "Vorgang stoppen", "Weiterlaufen lassen", false),
        _ => new("Vorgang abbrechen",
            modus == "scan" ? "Der Scan wird sofort beendet. Die Ergebnisse dieses Scans gehen verloren."
                            : "Der Vorgang wird sofort beendet.",
            "Vorgang stoppen", "Weiterlaufen lassen", false),
    };
}

/// Fehlertexte: was passiert ist + was tun. Die Technik steht nur im Protokoll.
static class FehlerTexte
{
    static FehlerText Bauen(string titel, string was, string tun) => new(titel, was + "\n\nWas tun: " + tun);

    public static FehlerText ScanFehlgeschlagen() => Bauen("Scan fehlgeschlagen",
        "Der Scan wurde nicht fertig oder sein Bericht ließ sich nicht lesen.",
        "Scan erneut starten. Hilft das nicht, im Protokoll nachsehen, was gemeldet wurde.");

    public static FehlerText Haengt(string vorgang) => Bauen("Vorgang beendet",
        $"{vorgang} hat sich länger nicht gemeldet und wurde beendet.",
        "Erneut starten. Bereits erledigte Schritte bleiben erhalten; Näheres steht im Protokoll.");

    public static FehlerText StartNichtMoeglich() => Bauen("Start nicht möglich",
        "Die Prüfdateien im Arbeitsordner stimmen nicht mit dieser App-Version überein, deshalb wurde nichts gestartet.",
        "Programm schließen und neu öffnen. Bleibt es dabei, im Protokoll nachsehen.");

    public static FehlerText AuswahlNichtGespeichert() => Bauen("Auswahl nicht gespeichert",
        "Die gewählten Aufgaben ließen sich nicht in den Arbeitsordner schreiben, es wurde nichts geändert.",
        "Freien Speicherplatz und Schreibrechte des Arbeitsordners prüfen, dann erneut starten.");

    public static FehlerText StoppNichtMoeglich() => Bauen("Stopp nicht möglich",
        "Die Stopp-Marke ließ sich nicht in den Arbeitsordner schreiben, der Vorgang läuft weiter.",
        "Freien Speicherplatz und Schreibrechte prüfen. Zum sofortigen Beenden das Fenster schließen.");

    public static FehlerText OeffnenFehlgeschlagen() => Bauen("Öffnen nicht möglich",
        "Das Ziel ließ sich nicht öffnen.",
        "Es selbst im Explorer oder in den Windows-Einstellungen aufrufen. Näheres steht im Protokoll.");
}
