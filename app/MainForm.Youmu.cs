namespace YoumuCompactor;

/// Was Youmu wann sagt.
public partial class MainForm
{
    // ---------------------------------------------------------------- Youmu (kurze Statusmeldungen)
    string YoumuBiosHint()
    {
        var b = findings.FirstOrDefault(f => f.Id == "bios-overview");
        if (b == null) return null;
        var bad = (b.Detail ?? "").Split('\n').Select(l => l.Split('|')).Where(p => p.Length >= 3 && p[2] is "optimierbar" or "schlecht").Select(p => p[0]).ToList();
        return bad.Count == 0 ? null : $"BIOS: {string.Join(", ", bad.Take(2))} geht besser – steht unter »Dein System«.";
    }

    static string Grade(int s) => s >= 90 ? "top!" : s >= 75 ? "gut." : s >= 55 ? "geht so." : "da geht noch was.";

    /// Kleine Bewertung nach dem Scan bzw. auf der Übersicht.
    void YoumuAfterScan()
    {
        int n = tasks.Count(t => t.WillRun), manual = tasks.Count(t => t.Kind == "manual");
        long free = tasks.Where(t => t.WillRun).Sum(t => t.Bytes);
        var s = $"Note {overall} – {Grade(overall)}";
        if (n > 0) s += $" {n} Sachen kann ich erledigen.";
        if (free >= 1L << 30) s += $" Wow, {Theme.Fmt(free)} kann ich freimachen!";
        if (manual > 0) s += $" {manual} musst du selbst machen.";
        if (n == 0 && manual == 0) s += " Nichts zu tun.";
        // staunen bei großen Funden (viel Platz oder viele Aufgaben), sonst nach Note
        bool big = free >= 5L << 30 || n >= 15;
        youmu.Say(s, overall < 55 ? Mascot.Mood.Worried : big ? Mascot.Mood.Surprised : overall >= 80 ? Mascot.Mood.Happy : Mascot.Mood.Normal);
    }

    void YoumuPage(string key)
    {
        if (busy && key != "log") return; // während Scan/Fix zeigt Youmu den Fortschritt
        int n = tasks.Count(t => t.WillRun);
        switch (key)
        {
            case "overview": if (findings.Count == 0) youmu.Say("Hi! Starte einen Scan, dann bewerte ich deinen PC."); else YoumuAfterScan(); break;
            case "scan": youmu.Say(scanView.Steps.Count == 0 ? "Gerade läuft kein Scan." : "Das war mein letzter Durchlauf."); break;
            case "results":
                var bios = YoumuBiosHint();
                if (bios != null) youmu.Say(bios, Mascot.Mood.Sly);
                else youmu.Say(n > 0 ? $"{n} Aufgaben bereit. Haken weg = bleibt." : "Keine offenen Aufgaben.", n >= 15 ? Mascot.Mood.Surprised : n == 0 ? Mascot.Mood.Happy : Mascot.Mood.Normal);
                break;
            case "sensors": youmu.Say("Live-Werte. Über 85 °C wird's heiß."); break;
            case "undo": youmu.Say("Hier nehme ich Änderungen zurück."); break;
            case "log": youmu.Say("Mein Protokoll – für Neugierige."); break;
        }
    }

    // ---------------------------------------------------------------- Plaudern während Scan/Fix
    // Oben rechts (Scan-Kopf) steht der Status des aktuellen Schritts. Die Blase in der Seitenleiste zeigt bewusst
    // etwas anderes: abwechselnd Restzeit, Stimmung, Tipps – alle ~8 s ein neuer Satz, nie der Statussatz.
    DateTime chatAt = DateTime.MinValue, chatRun;
    int chatN;

    /// Vom Status-Timer (alle 300 ms).
    void YoumuLive()
    {
        if (!busy || scanView.Steps.Count == 0) return;
        if (scanView.Start != chatRun) { chatRun = scanView.Start; chatAt = DateTime.Now; return; } // Startsatz erst stehen lassen
        if ((DateTime.Now - chatAt).TotalSeconds < 8) return;
        chatAt = DateTime.Now;
        var (text, mood) = YoumuChatter(chatN++);
        youmu.Say(text, mood);
    }

    (string Text, Mascot.Mood Mood) YoumuChatter(int n)
    {
        var (pct, remain) = scanView.Estimate();
        var steps = scanView.Steps;
        int done = steps.Count(s => s.State >= 2), left = steps.Count - done, err = steps.Count(s => s.State == 3);
        bool scan = scanView.Mode == "scan";
        var cur = scanView.Current;
        switch (n % 4)
        {
            case 0:
                if (remain < 5) return ("Gleich hab ich's!", Mascot.Mood.Happy);
                string[] flavor = { "Zeit für einen Tee.", "ich beeil mich.", "lehn dich ruhig zurück.", "ich bleib dran." };
                return ($"Noch etwa {Theme.Dur(remain)} – {flavor[n / 4 % flavor.Length]}", Mascot.Mood.Busy);
            case 1:
                if (pct < 0.25) return (scan ? "Ich fange gründlich an – lieber genau als schnell." : "Ich räume Schritt für Schritt auf.", Mascot.Mood.Busy);
                if (pct < 0.5) return ($"Läuft gut: {done} von {steps.Count} sind durch.", Mascot.Mood.Normal);
                if (pct < 0.75) return ("Schon über die Hälfte geschafft!", Mascot.Mood.Happy);
                return (left <= 1 ? "Nur noch ein Schritt!" : $"Fast fertig – nur noch {left} Schritte.", Mascot.Mood.Happy);
            case 2:
                var tips = Mascot.Tips;
                return ("Tipp: " + tips[n / 4 % tips.Length], Mascot.Mood.Sly);
            default:
                if (cur != null && ScanView.Slow(cur)) return ("Das hier dauert etwas – jeder Schritt hat ein Zeitlimit, hängen bleibe ich nicht.", Mascot.Mood.Worried);
                if (err > 0) return (err == 1 ? "Ein Schritt hat nicht geklappt – ich mache trotzdem weiter." : $"{err} Schritte hatten Probleme – der Rest läuft weiter.", Mascot.Mood.Worried);
                if (scan && steps.Count >= 30 && pct > 0.3 && n / 4 % 3 == 0) return ($"Oh, {steps.Count} Prüfungen – ich schau mir wirklich alles an!", Mascot.Mood.Surprised);
                return (scan ? "Du kannst nebenbei weiterarbeiten, ich störe nicht." : "Alles, was ich ändere, lässt sich unter »Rückgängig« zurückholen.", Mascot.Mood.Busy);
        }
    }

    string YoumuContext() => busy ? YoumuChatter(chatN++).Text : YoumuBiosHint();
}
