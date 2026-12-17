namespace YoumuCompactor;

/// Was Youmu wann sagt.
public partial class MainForm
{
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
            case "overview": if (findings.Count == 0) youmu.Say("Hi, ich bin Youmu! Klick auf »Vollständiger Scan«, dann prüfe ich alles – inklusive Sensoren, Treiber und BIOS."); else YoumuAfterScan(); break;
            case "scan": youmu.Say("Das war mein letzter Durchlauf – rechts neben jeder Prüfung steht, wie lange sie gedauert hat."); break;
            case "results": youmu.Say(YoumuBiosHint() ?? "Klick auf eine Aufgabe, dann klappt sie auf. Haken weg = bleibt, wie es ist."); break;
            case "sensors": youmu.Say("Hier siehst du live, wie warm dein PC ist. Über 85 °C beim Spielen? Dann Staub raus oder neue Wärmeleitpaste."); break;
            case "undo": youmu.Say("Alles, was ich geändert hab, kannst du hier zurücknehmen. Keine Angst!"); break;
            case "log": youmu.Say("Das ist mein Tagebuch – nur für Neugierige."); break;
        }
    }

    string YoumuContext() => busy ? "Ich arbeite noch … gleich fertig!" : YoumuBiosHint();
}
