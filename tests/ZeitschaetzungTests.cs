// Dauer-Schätzung der Scan-/Umsetz-Ansicht (ScanView, ScanStep) und die Anzeigeformate für Größe und Dauer.
using Xunit;

namespace YoumuCompactor.Tests;

[CollectionDefinition("Zeiten", DisableParallelization = true)]
public class ZeitenSammlung { }

/// Die gelernten Zeiten sind ein statischer Zwischenspeicher: diese Tests laufen nacheinander und beginnen leer.
[Collection("Zeiten")]
public class ZeitschaetzungTests
{
    readonly Dictionary<string, double> zeiten = Reflektion.LeereZeiten();

    static ScanStep Schritt(int zustand, double erwartet, double echt = 0, string key = "k") =>
        new() { Group = "g", Name = "n", State = zustand, ExpectedMs = erwartet, ElapsedMs = echt, Key = key };

    // ---- FixKind
    [Theory]
    [InlineData("winget:Foo.Bar", "fix:winget")]
    [InlineData("winget-all", "fix:winget")]
    [InlineData("wu-install:drivers", "fix:wu-drivers")]
    [InlineData("wu-install:all", "fix:wu")]
    [InlineData("sfc", "fix:sfc")]
    [InlineData("dism-restore", "fix:dism")]
    [InlineData("defender-quickscan", "fix:virus")]
    [InlineData("defender-update", "fix:defender-update")]
    [InlineData("uninstall:Key", "fix:uninstall")]
    [InlineData("uninstall-game:12", "fix:uninstall")]
    [InlineData("appx-remove:Foo", "fix:appx")]
    [InlineData("move-folder:x", "fix:move")]
    [InlineData("clean:temp", "fix:clean")]
    [InlineData("recycle-empty", "fix:clean")]
    [InlineData("chkdsk-c", "fix:chkdsk")]
    [InlineData("restore-point", "fix:restore")]
    [InlineData("feature-smb1", "fix:feature")]
    [InlineData("hibernate-off", "fix:setting")]
    [InlineData("", "fix:setting")]
    [InlineData(null, "fix:setting")]
    public void FixKind_ordnet_die_Fix_Id_einer_Art_zu(string id, string art) => Assert.Equal(art, ScanView.FixKind(id));

    // ---- erwartete Dauer
    [Theory]
    [InlineData("sfc", 0L, 0, 900000.0)]
    [InlineData("hibernate-off", 0L, 0, 2000.0)]
    [InlineData("winget-all", 0L, 3, 135000.0)]
    [InlineData("winget-all", 0L, 0, 45000.0)]      // mindestens ein Paket
    [InlineData("winget:Foo", 0L, 7, 45000.0)]      // Einzelpaket: Anzahl zählt nicht
    [InlineData("move-folder:x", 0L, 0, 20000.0)]   // Größe unbekannt: Startwert der Art
    public void ExpectFix_nutzt_die_Startwerte(string id, long bytes, int anzahl, double erwartet) => Assert.Equal(erwartet, ScanView.ExpectFix(id, bytes, anzahl));

    [Theory]
    [InlineData(1L, 10000.0)]                         // kleine Umzüge: mindestens 10 s
    [InlineData(600L * 1048576, 15000.0)]             // 600 MB bei 60 MB/s = 10 s, dazu 5 s
    public void ExpectFix_Umzug_rechnet_nach_Groesse(long bytes, double erwartet) => Assert.Equal(erwartet, ScanView.ExpectFix("move-folder:x", bytes, 0), 3);

    [Fact]
    public void ExpectFix_nimmt_gelernte_Werte_vor_den_Startwerten()
    {
        zeiten["fix:sfc"] = 1234;
        zeiten["rate:move"] = 1000;   // Bytes je ms
        Assert.Equal(1234, ScanView.ExpectFix("sfc", 0, 0));
        Assert.Equal(100_000_000.0 / 1000 + 5000, ScanView.ExpectFix("move-folder:x", 100_000_000, 0), 3);
    }

    [Fact]
    public void ForecastSec_summiert_in_Sekunden() => Assert.Equal(902.0, ScanView.ForecastSec(new[] { ("sfc", 0L, 0), ("hibernate-off", 0L, 0) }));

    // ---- Schritt-Texte
    [Theory]
    [InlineData(1, "", "Zwischenstand", "Zwischenstand")]
    [InlineData(3, "Platte voll", "", "Platte voll")]
    [InlineData(4, "", "", "Zeitlimit erreicht – abgebrochen")]
    [InlineData(5, "", "", "Übersprungen")]
    [InlineData(6, "", "", "Wartet auf Neustart – wirkt erst danach")]
    [InlineData(2, "egal", "egal", "")]
    [InlineData(3, "", "", "")]
    public void ScanStep_Detail_zeigt_den_passenden_Text(int zustand, string grund, string notiz, string erwartet)
    {
        var s = new ScanStep { State = zustand, Reason = grund, Note = notiz };
        Assert.Equal(erwartet, s.Detail);
    }

    [Fact]
    public void ScanStep_Detail_meldet_angeforderte_Ueberspringung() => Assert.Equal("Wird übersprungen …", new ScanStep { State = 1, SkipReq = true, Note = "x" }.Detail);

    [Fact]
    public void Slow_erst_nach_einer_Minute_und_dem_1_5_fachen_der_Erwartung()
    {
        Assert.True(ScanView.Slow(new ScanStep { State = 1, ExpectedMs = 10000, Started = DateTime.Now.AddMinutes(-2) }));
        Assert.False(ScanView.Slow(new ScanStep { State = 1, ExpectedMs = 10000, Started = DateTime.Now.AddSeconds(-30) }));
        Assert.False(ScanView.Slow(new ScanStep { State = 1, ExpectedMs = 200000, Started = DateTime.Now.AddMinutes(-2) }));
        Assert.False(ScanView.Slow(new ScanStep { State = 0, ExpectedMs = 10000, Started = DateTime.Now.AddMinutes(-9) }));
    }

    // ---- Schätzung über die Ansicht
    [Fact]
    public void Estimate_ohne_Schritte_ist_null()
    {
        using var v = new ScanView();
        Assert.Equal((0.0, 0.0), v.Estimate());
    }

    [Fact]
    public void Estimate_gewichtet_nach_Dauer_und_haelt_sich_unter_100_Prozent()
    {
        using var v = new ScanView { Running = true, Steps = new() { Schritt(2, 1000, 1000), Schritt(2, 1000, 1000), Schritt(0, 1000) } };
        var (pct, rest) = v.Estimate();
        Assert.Equal(2.0 / 3, pct, 3);
        Assert.Equal(1.0, rest, 3);

        foreach (var s in v.Steps) { s.State = 2; s.ElapsedMs = 1000; }
        Assert.Equal(0.99, v.Estimate().Pct, 3);   // 100 % erst, wenn der Lauf beendet ist
        v.Running = false;
        Assert.Equal(1.0, v.Estimate().Pct, 3);
    }

    [Fact]
    public void Estimate_rechnet_langsamere_Messwerte_auf_die_Restzeit_hoch()
    {
        // drei fertige Schritte brauchten das Dreifache: der offene wird ebenfalls dreifach geschätzt
        using var v = new ScanView { Running = true, Steps = new() { Schritt(2, 1000, 3000), Schritt(2, 1000, 3000), Schritt(2, 1000, 3000), Schritt(0, 1000) } };
        Assert.Equal(3.0, v.Estimate().RemainSec, 3);
    }

    [Fact]
    public void Estimate_daempft_bei_wenig_Messwerten()
    {
        // ein einziger Messwert (3x) zählt nur zu einem Drittel: Faktor 1 + (3-1)/3
        using var v = new ScanView { Running = true, Steps = new() { Schritt(2, 1000, 3000), Schritt(0, 3000) } };
        Assert.Equal(3000 * (1 + 2.0 / 3) / 1000, v.Estimate().RemainSec, 3);
    }

    [Fact]
    public void Estimate_begrenzt_den_Faktor_auf_vier()
    {
        using var v = new ScanView { Running = true, Steps = new() { Schritt(2, 100, 99999), Schritt(2, 100, 99999), Schritt(2, 100, 99999), Schritt(0, 1000) } };
        Assert.Equal(4.0, v.Estimate().RemainSec, 3);
    }

    // ---- StepEnd
    [Theory]
    [InlineData("ok", 2)]
    [InlineData("timeout", 4)]
    [InlineData("skip", 5)]
    [InlineData("reboot", 6)]
    [InlineData("err", 3)]
    [InlineData("irgendwas", 3)]
    public void StepEnd_setzt_den_Zustand(string status, int zustand)
    {
        using var v = new ScanView { Steps = new() { new ScanStep { Key = "" } } };
        v.StepEnd(0, 100, status, " Grund ");
        Assert.Equal(zustand, v.Steps[0].State);
        Assert.Equal("Grund", v.Steps[0].Reason);
    }

    [Fact]
    public void StepEnd_ignoriert_ungueltige_Nummern()
    {
        using var v = new ScanView();
        v.StepEnd(-1, 1, "ok"); v.StepEnd(5, 1, "ok");   // darf nicht werfen
    }

    [Fact]
    public void StepEnd_lernt_nur_echte_Erfolge()
    {
        using var v = new ScanView { Steps = new() { new ScanStep { Key = "fix:sfc", FixId = "sfc" } } };
        v.StepEnd(0, 1000, "err"); Assert.Empty(zeiten);
        v.StepEnd(0, 0, "ok"); Assert.Empty(zeiten);
        v.StepEnd(0, 1000, "ok"); Assert.Equal(1000, zeiten["fix:sfc"]);
        v.StepEnd(0, 2000, "reboot"); Assert.Equal(1000 * 0.4 + 2000 * 0.6, zeiten["fix:sfc"], 3);
    }

    [Fact]
    public void StepEnd_lernt_Umzugsgeschwindigkeit_und_winget_je_Paket()
    {
        using var v = new ScanView { Steps = new() {
            new ScanStep { Key = "fix:move", FixId = "move-folder:x", Bytes = 8000 },
            new ScanStep { Key = "fix:winget", FixId = "winget-all", Count = 4 } } };
        v.StepEnd(0, 2000, "ok"); Assert.False(zeiten.ContainsKey("rate:move"));   // unter 3 s zu ungenau
        v.StepEnd(0, 4000, "ok"); Assert.Equal(2.0, zeiten["rate:move"]);
        v.StepEnd(1, 40000, "ok"); Assert.Equal(10000, zeiten["fix:winget"]);
    }
}

public class AnzeigeFormateTests
{
    [Theory]
    [InlineData(0L, "0 MB")]
    [InlineData(10L * 1048576, "10 MB")]
    [InlineData((1L << 30) - 1048576, "1023 MB")]
    [InlineData(1L << 30, "1,0 GB")]
    [InlineData(3L << 29, "1,5 GB")]
    public void Fmt_zeigt_MB_oder_GB(long bytes, string erwartet) => Assert.Equal(erwartet, Theme.Fmt(bytes));

    [Theory]
    [InlineData(0.2, "1 s")]
    [InlineData(45.4, "45 s")]
    [InlineData(59.6, "60 s")]
    [InlineData(60.0, "1:00 min")]
    [InlineData(125.0, "2:05 min")]
    [InlineData(3600.0, "60:00 min")]
    public void Dur_zeigt_Sekunden_oder_Minuten(double sek, string erwartet) => Assert.Equal(erwartet, Theme.Dur(sek));
}
