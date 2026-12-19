using System.Diagnostics;

namespace YoumuCompactor;

/// Programme, die fürs Aufräumen geschlossen sein müssen (Browser, Discord, Spotify). Die App fragt vorher und schließt sie nur nach Zustimmung.
/// Steam und Teams stehen absichtlich nicht hier (laufende Spiele, Downloads, Anrufe); die Engine überspringt sie, solange sie laufen.
static class LaufendeProgramme
{
    public record Programm(string Praefix, string Name, string Prozess);

    public static readonly Programm[] Bekannt =
    {
        new("clean:br-chrome-", "Chrome", "chrome"), new("clean:br-edge-", "Edge", "msedge"), new("clean:br-brave-", "Brave", "brave"),
        new("clean:br-vivaldi-", "Vivaldi", "vivaldi"), new("clean:br-opera-", "Opera", "opera"), new("clean:br-operagx-", "Opera GX", "opera"),
        new("clean:br-firefox-", "Firefox", "firefox"), new("clean:app-discord", "Discord", "Discord"), new("clean:app-spotify", "Spotify", "Spotify"),
    };

    /// Welche Programme die gewählten Aufträge geschlossen brauchen (je Prozess einmal).
    public static List<Programm> Noetig(IEnumerable<string> fixIds)
    {
        var ids = fixIds.ToList();
        return Bekannt.Where(p => ids.Any(i => i.StartsWith(p.Praefix, StringComparison.Ordinal))).DistinctBy(p => p.Prozess).ToList();
    }

    public static List<Programm> Laufend(IEnumerable<string> fixIds) => Noetig(fixIds).Where(p => Mit(p.Prozess, l => l.Count > 0)).ToList();

    /// Nur Prozesse der eigenen Windows-Anmeldung, nie die eines anderen angemeldeten Benutzers.
    static T Mit<T>(string prozess, Func<List<Process>, T> tu)
    {
        var alle = Process.GetProcessesByName(prozess);
        try
        {
            using var ich = Process.GetCurrentProcess();
            return tu(alle.Where(p => { try { return p.SessionId == ich.SessionId && !p.HasExited; } catch { return false; } }).ToList());
        }
        finally { foreach (var p in alle) p.Dispose(); }
    }

    /// Schließt die Fenster wie ein Klick auf das X. Erst wenn kein Fenster mehr offen ist, werden übrige Hintergrundprozesse beendet.
    /// Bleibt ein Fenster offen (z. B. Rückfrage zu einem Download), bleibt das Programm laufen. Rückgabe: true = geschlossen.
    public static bool Schliessen(string prozess, int maxMs = 15000, int hintergrundMs = 5000)
    {
        var uhr = Stopwatch.StartNew(); long ohneFenster = -1; var gebeten = new HashSet<IntPtr>();
        while (true)
        {
            bool weg = Mit(prozess, l =>
            {
                if (l.Count == 0) return true;
                bool fenster = false;
                foreach (var p in l)
                    try
                    {
                        if (p.MainWindowHandle == IntPtr.Zero) continue;
                        fenster = true;
                        if (gebeten.Add(p.MainWindowHandle)) p.CloseMainWindow();
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }   // inzwischen beendet
                if (fenster) ohneFenster = -1;
                else if (ohneFenster < 0) ohneFenster = uhr.ElapsedMilliseconds;
                else if (uhr.ElapsedMilliseconds - ohneFenster >= hintergrundMs)
                    foreach (var p in l)
                        try { p.Kill(); p.WaitForExit(2000); }
                        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
                return false;
            });
            if (weg) return true;
            if (uhr.ElapsedMilliseconds > maxMs) return Mit(prozess, l => l.Count == 0);
            Thread.Sleep(250);
        }
    }
}
