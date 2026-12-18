// Rückgängig, Wiederherstellungspunkt und Stopp-Marke (Paket 07). Die Engine wird nie ausgeführt:
// geprüft wird der Text der Skripte (und per Parser, dass sie noch lesbar sind).
using System.Text.RegularExpressions;
using Xunit;

namespace YoumuCompactor.Tests;

public class RueckgaengigTests
{
    static readonly string Fixes = File.ReadAllText(Repo.Engine("fixes.ps1"));
    static readonly string Settings = File.ReadAllText(Repo.Engine("settings.ps1"));
    const string Hinweis = "Get-NichtZurueck";

    /// Text einer Funktion: von »function Name« bis zur nächsten Funktion in Spalte 0.
    static string Funktion(string quelle, string name)
    {
        var m = Regex.Match(quelle, @"(?ms)^function " + Regex.Escape(name) + @"\b.*?(?=^function |\z)");
        Assert.True(m.Success, "Funktion fehlt: " + name);
        return m.Value;
    }

    /// Zweig »'id' { … }« der Auswahl in Invoke-Fix (Einrückung 8) bis zum nächsten Zweig.
    static string Zweig(string id)
    {
        var m = Regex.Match(Funktion(Fixes, "Invoke-Fix"), @"(?ms)^        '" + Regex.Escape(id) + @"' \{.*?(?=^        '[a-z0-9-]+' \{|^        default )");
        Assert.True(m.Success, "Zweig fehlt in Invoke-Fix: " + id);
        return m.Value;
    }

    // ---- Liste »Fix -> Rückgängig-Art oder Hinweis« (jede Id aus Befund 2.2 kommt vor)
    public static IEnumerable<object[]> RegistryFixes => new[] { "faststart-off", "gamemode-on", "gamedvr-off", "hags-on", "mouseaccel-off", "uac-on" }.Select(x => new object[] { x });
    public static IEnumerable<object[]> NichtZurueckholbar => new[]
    {
        "trim-on", "hibernate-off", "pagefile-auto", "smb1-off", "firewall-on", "guest-off", "cpu-max-100", "net-reset", "move-folder",
        "recycle-empty", "steam-dl-clean", "remove-oldcopy", "uninstall", "uninstall-game", "appx-remove",
    }.Select(x => new object[] { x });

    [Theory, MemberData(nameof(RegistryFixes))]
    public void Registry_Fix_schreibt_ueber_Set_RegTracked(string id)
    {
        var z = Zweig(id);
        Assert.True(z.Contains("Set-RegTracked"), id + ": kein Set-RegTracked, also kein Rückgängig-Eintrag");
        Assert.True(!z.Contains("Set-ItemProperty"), id + ": schreibt noch am Rückgängig vorbei");
    }

    [Fact]
    public void Windows_Update_Fix_merkt_den_alten_Starttyp()
    {
        var z = Zweig("wu-on");
        Assert.True(z.Contains("Add-Undo") && z.Contains("kind = 'service'") && z.Contains("StartType"), "wu-on: kein Dienst-Eintrag mit altem Starttyp");
    }

    [Fact]
    public void Energieplan_merkt_den_alten_Plan_und_Rueckgaengig_kennt_ihn()
    {
        var z = Zweig("powerplan");
        Assert.True(z.Contains("getactivescheme") && z.Contains("kind = 'powerplan'"), "powerplan: alter Plan wird nicht gemerkt");
        Assert.True(z.IndexOf("getactivescheme") < z.IndexOf("/setactive"), "powerplan: der alte Plan muss vor dem Umschalten gelesen werden");
        var undo = Funktion(Settings, "Invoke-Undo");
        Assert.True(Regex.IsMatch(undo, @"'powerplan' \{[\s\S]*?powercfg /setactive \$e\.name"), "Invoke-Undo: kein Zweig powerplan");
        Assert.True(undo.Contains("-notmatch '^[0-9a-fA-F]{8}"), "Invoke-Undo: Kennung des Energieplans wird nicht geprüft");
    }

    [Theory, MemberData(nameof(NichtZurueckholbar))]
    public void Nicht_zurueckholbare_Aktion_sagt_es_im_Ergebnis(string id) =>
        Assert.True(Zweig(id).Contains(Hinweis), id + ": kein Hinweis »Nicht über Rückgängig zurückholbar«");

    [Fact]
    public void Aufraeumen_und_Hinweistext()
    {
        Assert.True(Funktion(Fixes, "Invoke-Clean").Contains(Hinweis), "clean: kein Hinweis");
        var h = Funktion(Fixes, Hinweis);
        Assert.True(h.Contains("Nicht über Rückgängig zurückholbar."), "Hinweistext fehlt");
        Assert.True(h.Contains("EndsWith"), "Der Hinweis darf bei doppeltem Aufruf nicht doppelt stehen");
    }

    [Fact]
    public void Jede_Rueckgaengig_Art_wird_von_Invoke_Undo_verstanden()
    {
        var arten = new HashSet<string>();
        foreach (var datei in new[] { "fixes.ps1", "settings.ps1", "debloat.ps1" })
            foreach (Match m in Regex.Matches(File.ReadAllText(Repo.Engine(datei)), @"Add-Undo @\{ kind = '([a-z]+)'")) arten.Add(m.Groups[1].Value);
        var undo = Funktion(Settings, "Invoke-Undo");
        Assert.True(arten.Count >= 6, "zu wenige Arten gefunden: " + string.Join(", ", arten));
        foreach (var a in arten) Assert.True(undo.Contains($"'{a}' {{"), "Invoke-Undo kennt die Art nicht: " + a);
    }

    // ---- Wiederherstellungspunkt
    [Fact]
    public void Wiederherstellungspunkt_gilt_fuer_alles_ausser_reinen_Aufraeum_Auftraegen()
    {
        var f = Funktion(Fixes, "Invoke-Fixes");
        Assert.True(f.Contains("-notmatch '^(clean:|open:|run:|defender-|dns-flush|restore-)'"), "Auswahl der Aufträge mit Wiederherstellungspunkt stimmt nicht");
        Assert.True(f.Contains("Save-VorherPunkt"), "Invoke-Fixes ruft den Punkt nicht an");
    }

    [Fact]
    public void Fehlschlag_des_Wiederherstellungspunkts_ist_ein_sichtbares_Ergebnis()
    {
        var p = Funktion(Fixes, "Save-VorherPunkt");
        Assert.True(Regex.IsMatch(p, @"FixResults\['restore-point'\] = \[ordered\]@\{ ok = \$false"), "keine Ergebniszeile restore-point mit ok = $false");
        Assert.True(p.Contains("Checkpoint-Computer") && p.Contains("catch {") && p.Contains("IsAdmin"), "Punkt, Fehlerfall oder Rechteprüfung fehlt");
    }

    // ---- Undo-GameMove: erst kopieren und prüfen, dann umhängen, erst danach das Ziel löschen
    [Fact]
    public void Undo_GameMove_haengt_erst_um_wenn_die_Kopie_geprueft_ist()
    {
        var u = Funktion(Fixes, "Undo-GameMove");
        int kopie = u.IndexOf("robocopy $Target $kopie"), pruefung = u.IndexOf("$b.Files -lt $a.Files"), link = u.IndexOf("rmdir"),
            umbenennen = u.IndexOf("Rename-Item"), loeschen = u.LastIndexOf("Remove-OrdnerBaum $Target");
        Assert.True(kopie > 0 && pruefung > kopie && link > pruefung && umbenennen > link && loeschen > umbenennen,
            $"Reihenfolge falsch (Kopie {kopie}, Prüfung {pruefung}, Verknüpfung {link}, Umbenennen {umbenennen}, Löschen {loeschen})");
        Assert.True(u.Contains(".zurueck") && u.Contains("New-Item -ItemType Junction"), "Kopie nach .zurueck oder Wiederherstellen der Verknüpfung fehlt");
        Assert.True(Regex.IsMatch(u, @"(?s)\$rc -ge 8.*?Remove-OrdnerBaum \$kopie.*?throw"), "Teilkopie wird bei Fehler nicht entfernt");
    }

    // ---- Stopp-Marke
    [Fact]
    public void Stopp_Marke_wird_vor_jedem_Schritt_geprueft()
    {
        var m = Funktion(Fixes, "Test-StoppMarke");
        Assert.True(m.Contains("'stop.flag'") && m.Contains("$Sync.Root") && m.Contains("Delete"), "Test-StoppMarke liest stop.flag nicht aus dem Arbeitsordner oder räumt nicht auf");
        var f = Funktion(Fixes, "Invoke-Fixes");
        int pruefen = f.IndexOf("Test-StoppMarke"), start = f.IndexOf("Send-EngineLine \"@S|"), arbeiter = f.IndexOf("Invoke-StepWorker $worker");
        Assert.True(pruefen > 0 && pruefen < start && start < arbeiter, "Die Marke muss vor dem Start des Schritts geprüft werden");
        Assert.True(f.Contains("if ($stopp) { $st = 'skip'"), "Übrige Schritte werden nicht als abgebrochen gemeldet");
    }

    // ---- Hygiene und Syntax der geänderten Dateien
    [Theory]
    [InlineData("fixes.ps1")]
    [InlineData("settings.ps1")]
    public void Kein_leeres_catch(string datei) =>
        Assert.False(Regex.IsMatch(File.ReadAllText(Repo.Engine(datei)), @"catch\s*\{\s*\}"), datei + ": leeres catch ohne Protokollzeile");

    [Fact]
    public void Geaenderte_Skripte_haben_keinen_Syntaxfehler()
    {
        var fehler = PsParser.Pruefen(new[] { Repo.Engine("fixes.ps1"), Repo.Engine("settings.ps1") });
        foreach (var kv in fehler) Assert.True(kv.Value.Length == 0, $"{Path.GetFileName(kv.Key)}: {string.Join(" | ", kv.Value)}");
    }
}
