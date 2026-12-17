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
        var s = $"Note {overall} – {Grade(overall)}";
        if (n > 0) s += $" {n} Sachen kann ich erledigen.";
        if (manual > 0) s += $" {manual} musst du selbst machen.";
        if (n == 0 && manual == 0) s += " Nichts zu tun.";
        youmu.Say(s, overall >= 80 ? Mascot.Mood.Happy : overall < 55 ? Mascot.Mood.Worried : Mascot.Mood.Normal);
    }

    void YoumuPage(string key)
    {
        if (busy && key != "log") return; // während Scan/Fix zeigt Youmu den Fortschritt
        int n = tasks.Count(t => t.WillRun);
        switch (key)
        {
            case "overview": if (findings.Count == 0) youmu.Say("Hi! Starte einen Scan, dann bewerte ich deinen PC."); else YoumuAfterScan(); break;
            case "scan": youmu.Say(scanView.Steps.Count == 0 ? "Gerade läuft kein Scan." : "Das war mein letzter Durchlauf."); break;
            case "results": youmu.Say(YoumuBiosHint() ?? (n > 0 ? $"{n} Aufgaben bereit. Haken weg = bleibt." : "Keine offenen Aufgaben.")); break;
            case "sensors": youmu.Say("Live-Werte. Über 85 °C wird's heiß."); break;
            case "undo": youmu.Say("Hier nehme ich Änderungen zurück."); break;
            case "log": youmu.Say("Mein Protokoll – für Neugierige."); break;
        }
    }

    /// Fortschritt während Scan/Fix (vom Status-Timer).
    void YoumuLive()
    {
        if (!busy || scanView.Steps.Count == 0) return;
        youmu.Say(scanView.Status(), Mascot.Mood.Busy);
    }

    string YoumuContext() => busy ? scanView.Status() : YoumuBiosHint();
}
