// Tests für den geschützten Arbeitsordner (Paket 03): Ordnerwahl, Rechte und einmalige Übernahme.
// Alles läuft in Probeordnern unter ...\Andere\_Temp\youmu-p03; der echte Ordner und echte Systemordner werden nie berührt.
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using Xunit;

namespace YoumuCompactor.Tests;

public sealed class ArbeitsordnerTests : IDisposable
{
    static readonly SecurityIdentifier Ich = WindowsIdentity.GetCurrent().User;
    static readonly SecurityIdentifier Admins = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    static readonly SecurityIdentifier System_ = new(WellKnownSidType.LocalSystemSid, null);
    static readonly SecurityIdentifier AlleBenutzer = new(WellKnownSidType.BuiltinUsersSid, null);
    // Der Probeordner gehört dem Testbenutzer, deshalb gilt er hier als vertrauter Besitzer.
    static readonly SecurityIdentifier[] Vertraut = { Admins, System_, Ich };

    readonly string wurzel = Path.GetFullPath(Path.Combine(Repo.Wurzel, "..", "_Temp", "youmu-p03", "proben", Guid.NewGuid().ToString("N")[..8]));

    public ArbeitsordnerTests() => Directory.CreateDirectory(wurzel);

    /// Geschützte Ordner lassen sich erst löschen, wenn der Besitzer sich selbst wieder Vollzugriff gibt.
    public void Dispose()
    {
        try
        {
            foreach (var d in new[] { wurzel }.Concat(Directory.GetDirectories(wurzel, "*", SearchOption.AllDirectories)))
            {
                var info = new DirectoryInfo(d);
                if (!Verknuepfung(d)) { var sec = info.GetAccessControl(); sec.AddAccessRule(new FileSystemAccessRule(Ich, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow)); info.SetAccessControl(sec); }
            }
        }
        catch (Exception e) { Debug.WriteLine("Aufräumen der Rechte: " + e.GetType().Name); }
        try { Directory.Delete(wurzel, true); } catch (Exception e) { Debug.WriteLine("Aufräumen: " + e.GetType().Name); }
    }

    static bool Verknuepfung(string pfad) => (File.GetAttributes(pfad) & FileAttributes.ReparsePoint) != 0;
    string Pfad(params string[] teile) => Path.Combine(new[] { wurzel }.Concat(teile).ToArray());

    // ---------------------------------------------------------------- Ordnerwahl

    [Fact]
    public void Mit_Adminrechten_liegt_der_Ordner_unter_ProgramData_je_Benutzer()
    {
        var p = AppPaths.Waehle(true, @"C:\L\YoumuCompactor", @"C:\PD\YoumuCompactor", "S-1-5-21-1");
        Assert.Equal(@"C:\PD\YoumuCompactor\S-1-5-21-1", p);
    }

    [Fact]
    public void Ohne_Adminrechte_bleibt_der_Ordner_unter_LocalAppData()
    {
        var p = AppPaths.Waehle(false, @"C:\L\YoumuCompactor", @"C:\PD\YoumuCompactor", "S-1-5-21-1");
        Assert.Equal(@"C:\L\YoumuCompactor", p);
    }

    [Fact]
    public void Verschiedene_Benutzer_bekommen_verschiedene_Ordner()
    {
        Assert.NotEqual(AppPaths.Waehle(true, "a", "b", "S-1"), AppPaths.Waehle(true, "a", "b", "S-2"));
    }

    // ---------------------------------------------------------------- Rechte

    [Fact]
    public void Neuer_Ordner_hat_Rechte_nur_fuer_Admins_zum_Schreiben()
    {
        var ordner = Pfad("neu");
        AppPaths.Sichern(ordner, Ich, Vertraut);
        var sec = new DirectoryInfo(ordner).GetAccessControl();
        Assert.True(AppPaths.RechteStimmen(sec), "Rechte sollten stimmen");
        Assert.True(sec.AreAccessRulesProtected, "Vererbung sollte aus sein");
        var regeln = sec.GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToList();
        Assert.Contains(regeln, r => r.IdentityReference.Equals(Admins) && r.FileSystemRights.HasFlag(FileSystemRights.FullControl));
        Assert.Contains(regeln, r => r.IdentityReference.Equals(System_) && r.FileSystemRights.HasFlag(FileSystemRights.FullControl));
        var ichRegel = Assert.Single(regeln, r => r.IdentityReference.Equals(Ich));
        Assert.False((ichRegel.FileSystemRights & FileSystemRights.WriteData) != 0, "Der Benutzer darf nicht schreiben");
        Assert.True((ichRegel.FileSystemRights & FileSystemRights.ReadData) != 0, "Der Benutzer darf lesen");
    }

    [Fact]
    public void Ohne_Adminrechte_kann_man_in_den_Ordner_nichts_schreiben()
    {
        if (Program.IsAdmin) return; // erhöht darf der Test selbst schreiben
        var ordner = Pfad("lesen");
        AppPaths.Sichern(ordner, Ich, Vertraut);
        Assert.Throws<UnauthorizedAccessException>(() => File.WriteAllText(Path.Combine(ordner, "fremd.ps1"), "x"));
    }

    [Fact]
    public void Zu_grosszuegige_Rechte_werden_beim_naechsten_Start_richtiggestellt()
    {
        var ordner = Pfad("falsch");
        AppPaths.Sichern(ordner, Ich, Vertraut);
        var info = new DirectoryInfo(ordner);
        var sec = info.GetAccessControl();
        sec.AddAccessRule(new FileSystemAccessRule(AlleBenutzer, FileSystemRights.Modify, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        info.SetAccessControl(sec);
        Assert.False(AppPaths.RechteStimmen(info.GetAccessControl()), "Schreibrecht für alle Benutzer muss auffallen");

        AppPaths.Sichern(ordner, Ich, Vertraut);
        Assert.True(AppPaths.RechteStimmen(new DirectoryInfo(ordner).GetAccessControl()), "nach dem Start sollten die Rechte wieder stimmen");
    }

    [Fact]
    public void Geerbte_Rechte_gelten_als_falsch()
    {
        var ordner = Pfad("geerbt");
        Directory.CreateDirectory(ordner);
        Assert.False(AppPaths.RechteStimmen(new DirectoryInfo(ordner).GetAccessControl()));
    }

    [Fact]
    public void Ordner_mit_fremdem_Besitzer_wird_nicht_benutzt()
    {
        var ordner = Pfad("fremd");
        Directory.CreateDirectory(ordner);   // gehört dem Testbenutzer, der hier nicht als vertraut angegeben wird
        var nurAdmins = new[] { Admins, System_ };
        if (new DirectoryInfo(ordner).GetAccessControl().GetOwner(typeof(SecurityIdentifier)).Equals(Admins)) return; // erhöht gehört er den Admins
        Assert.Throws<UnauthorizedAccessException>(() => AppPaths.Sichern(ordner, Ich, nurAdmins));
    }

    [Fact]
    public void Eigenes_Konto_ist_nur_ohne_Rechtetrennung_ein_vertrauter_Besitzer()
    {
        var mit = AppPaths.VertrauteBesitzer(Ich, true);
        var ohne = AppPaths.VertrauteBesitzer(Ich, false);
        Assert.Contains(Ich, mit);
        Assert.DoesNotContain(Ich, ohne);   // sonst könnte ein normales Programm desselben Benutzers den Ordner vorab anlegen
        Assert.Contains(Admins, ohne);
        Assert.Contains(System_, ohne);
    }

    [Fact]
    public void Beim_Anlegen_wird_der_Besitzer_ausdruecklich_auf_Admins_gesetzt()
    {
        var sec = AppPaths.SollRechte(Ich, Admins);
        Assert.Equal(Admins, sec.GetOwner(typeof(SecurityIdentifier)));
        Assert.Null(AppPaths.SollRechte(Ich).GetOwner(typeof(SecurityIdentifier)));   // ohne Angabe bleibt es beim Standard
    }

    // ---------------------------------------------------------------- Übernahme

    string AltOrdnerAnlegen()
    {
        var alt = Pfad("alt");
        Directory.CreateDirectory(Path.Combine(alt, "reports"));
        File.WriteAllText(Path.Combine(alt, "keep.json"), "[\"a\"]");
        File.WriteAllText(Path.Combine(alt, "timings.json"), "{}");
        File.WriteAllText(Path.Combine(alt, "leaves.off"), "");
        File.WriteAllText(Path.Combine(alt, "reports", "scan-20260101.json"), "{\"note\":1}");
        File.WriteAllText(Path.Combine(alt, "undo.json"),
            "[{\"kind\":\"reg\",\"uid\":\"1\"},{\"kind\":\"cmd\",\"uid\":\"2\"},{\"kind\":\"service\",\"uid\":\"3\"},{\"uid\":\"4\"}]");
        File.WriteAllText(Path.Combine(alt, "pending.json"), "{\"boot\":\"x\",\"ids\":[]}");
        File.WriteAllText(Path.Combine(alt, "stress-last.json"), "{}");
        File.WriteAllText(Path.Combine(alt, "report.json"), "{}");   // gehört nicht zur Übernahme
        return alt;
    }

    [Fact]
    public void Uebernahme_kopiert_Verlauf_Merkliste_Zeiten_und_Berichte()
    {
        var alt = AltOrdnerAnlegen(); var neu = Pfad("neu");
        Directory.CreateDirectory(neu);
        AppPaths.Uebernehmen(alt, neu, _ => { });
        Assert.Equal("[\"a\"]", File.ReadAllText(Path.Combine(neu, "keep.json")));
        Assert.True(File.Exists(Path.Combine(neu, "timings.json")));
        Assert.True(File.Exists(Path.Combine(neu, "leaves.off")));
        Assert.True(File.Exists(Path.Combine(neu, "pending.json")));
        Assert.True(File.Exists(Path.Combine(neu, "stress-last.json")));
        Assert.True(File.Exists(Path.Combine(neu, "reports", "scan-20260101.json")));
        Assert.False(File.Exists(Path.Combine(neu, "report.json")), "Der alte Bericht wird nicht mitgenommen");
        Assert.True(File.Exists(Path.Combine(neu, "uebernommen.txt")));
    }

    [Fact]
    public void Uebernahme_laesst_den_alten_Ordner_unveraendert()
    {
        var alt = AltOrdnerAnlegen(); var neu = Pfad("neu");
        Directory.CreateDirectory(neu);
        var vorher = Directory.GetFiles(alt, "*", SearchOption.AllDirectories).OrderBy(x => x).ToDictionary(x => x, File.ReadAllText);
        AppPaths.Uebernehmen(alt, neu, _ => { });
        var nachher = Directory.GetFiles(alt, "*", SearchOption.AllDirectories).OrderBy(x => x).ToDictionary(x => x, File.ReadAllText);
        Assert.Equal(vorher, nachher);
    }

    [Fact]
    public void Rueckgaengig_Liste_wird_nie_uebernommen_nur_gezaehlt_und_gemeldet()
    {
        var alt = AltOrdnerAnlegen(); var neu = Pfad("neu");
        Directory.CreateDirectory(neu);
        var meldungen = new List<string>();
        AppPaths.Uebernehmen(alt, neu, meldungen.Add);
        Assert.False(File.Exists(Path.Combine(neu, "undo.json")), "undo.json aus dem offenen Ordner darf nicht in den Admin-Ordner");
        var m = Assert.Single(meldungen);
        Assert.Contains("4 Einträge", m);
    }

    [Fact]
    public void Kaputte_Rueckgaengig_Liste_wird_gemeldet_der_Rest_trotzdem_uebernommen()
    {
        var alt = AltOrdnerAnlegen(); var neu = Pfad("neu");
        File.WriteAllText(Path.Combine(alt, "undo.json"), "{ kaputt");
        Directory.CreateDirectory(neu);
        var meldungen = new List<string>();
        AppPaths.Uebernehmen(alt, neu, meldungen.Add);
        Assert.False(File.Exists(Path.Combine(neu, "undo.json")));
        Assert.True(File.Exists(Path.Combine(neu, "keep.json")));
        Assert.Contains("nicht lesbar", Assert.Single(meldungen));
    }

    [Fact]
    public void Gesperrte_Datei_verhindert_weder_den_Rest_noch_die_Marke()
    {
        var alt = AltOrdnerAnlegen(); var neu = Pfad("neu");
        Directory.CreateDirectory(neu);
        var meldungen = new List<string>();
        using (new FileStream(Path.Combine(alt, "keep.json"), FileMode.Open, FileAccess.Read, FileShare.None))   // belegt, wie von einem anderen Programm
            AppPaths.Uebernehmen(alt, neu, meldungen.Add);
        Assert.Contains(meldungen, m => m.StartsWith("keep.json nicht übernommen") && m.Contains("IOException"));
        Assert.False(File.Exists(Path.Combine(neu, "keep.json")));
        Assert.True(File.Exists(Path.Combine(neu, "timings.json")), "die übrigen Dateien werden trotzdem übernommen");
        Assert.True(File.Exists(Path.Combine(neu, "reports", "scan-20260101.json")));
        Assert.True(File.Exists(Path.Combine(neu, "uebernommen.txt")), "die Marke wird trotzdem gesetzt");
    }

    [Fact]
    public void Uebernahme_ist_einmalig()
    {
        var alt = AltOrdnerAnlegen(); var neu = Pfad("neu");
        Directory.CreateDirectory(neu);
        AppPaths.Uebernehmen(alt, neu, _ => { });
        File.WriteAllText(Path.Combine(alt, "keep.json"), "[\"neu\"]");
        File.WriteAllText(Path.Combine(neu, "keep.json"), "[\"jetzt\"]");
        AppPaths.Uebernehmen(alt, neu, _ => { });
        Assert.Equal("[\"jetzt\"]", File.ReadAllText(Path.Combine(neu, "keep.json")));
    }

    [Fact]
    public void Ohne_alten_Ordner_passiert_nichts()
    {
        var neu = Pfad("neu");
        Directory.CreateDirectory(neu);
        AppPaths.Uebernehmen(Pfad("gibtsnicht"), neu, _ => throw new Exception("keine Meldung erwartet"));
        Assert.Empty(Directory.GetFileSystemEntries(neu));
    }

    [Fact]
    public void Kaputte_Rueckgaengig_Liste_wird_nicht_uebernommen_der_Rest_schon()
    {
        var alt = AltOrdnerAnlegen(); var neu = Pfad("neu");
        File.WriteAllText(Path.Combine(alt, "undo.json"), "{ kaputt");
        Directory.CreateDirectory(neu);
        var meldungen = new List<string>();
        AppPaths.Uebernehmen(alt, neu, meldungen.Add);
        Assert.False(File.Exists(Path.Combine(neu, "undo.json")));
        Assert.True(File.Exists(Path.Combine(neu, "keep.json")));
        Assert.Single(meldungen);
    }

    [Fact]
    public void Verknuepfung_als_Berichteordner_wird_nicht_gefolgt()
    {
        var alt = Pfad("alt"); var ziel = Pfad("fremdesziel"); var neu = Pfad("neu");
        Directory.CreateDirectory(alt); Directory.CreateDirectory(ziel); Directory.CreateDirectory(neu);
        File.WriteAllText(Path.Combine(ziel, "geheim.txt"), "x");
        using (var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c mklink /J \"{Path.Combine(alt, "reports")}\" \"{ziel}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true }))
            p.WaitForExit();
        if (!Directory.Exists(Path.Combine(alt, "reports"))) return; // Verknüpfung nicht anlegbar: nichts zu prüfen
        AppPaths.Uebernehmen(alt, neu, _ => { });
        Assert.False(File.Exists(Path.Combine(neu, "reports", "geheim.txt")), "Dateien hinter der Verknüpfung dürfen nicht kopiert werden");
        Directory.Delete(Path.Combine(alt, "reports"));   // nur die Verknüpfung, nicht das Ziel
    }
}
