// Abbrechen und Fehlermeldungen: Wahl des Abbruch-Wegs, Dialogtexte, Fehlertexte und die Berichtszeile zum Wiederherstellungspunkt.
using Xunit;

namespace YoumuCompactor.Tests;

public class AbbruchTests
{
    [Theory]
    [InlineData("scan", false, false, "Nichts")]
    [InlineData("fix", false, false, "Nichts")]
    [InlineData(null, false, false, "Nichts")]
    [InlineData("scan", true, false, "Sofort")]
    [InlineData("fix", true, false, "NachSchritt")]
    [InlineData("undo", true, false, "NachSchritt")]
    [InlineData("fix", true, true, "SofortMitWarnung")]
    [InlineData("undo", true, true, "SofortMitWarnung")]
    public void Weg_richtet_sich_nach_Modus_und_bisherigem_Stopp(string modus, bool laeuft, bool stopp, string erwartet) =>
        Assert.Equal(erwartet, AbbruchRegeln.Waehle(modus, laeuft, stopp).ToString());

    [Fact]
    public void Scan_stoppt_sofort_ohne_Warnung_und_mit_klaren_Knoepfen()
    {
        var f = AbbruchRegeln.Frage("scan", AbbruchWeg.Sofort);
        Assert.Equal(("Vorgang stoppen", "Weiterlaufen lassen", false), (f.Ja, f.Nein, f.Warnung));
        Assert.Contains("Scan", f.Text);
    }

    [Fact]
    public void Erster_Abbruch_beim_Umsetzen_sagt_dass_der_laufende_Schritt_zu_Ende_geht()
    {
        var f = AbbruchRegeln.Frage("fix", AbbruchWeg.NachSchritt);
        Assert.Equal(("Vorgang stoppen", "Weiterlaufen lassen", false), (f.Ja, f.Nein, f.Warnung));
        Assert.Contains("laufende Schritt", f.Text);
        Assert.Contains("kein weiterer Schritt", f.Text);
    }

    [Fact]
    public void Zweiter_Abbruch_warnt_vor_halb_fertigen_Schritten()
    {
        var f = AbbruchRegeln.Frage("fix", AbbruchWeg.SofortMitWarnung);
        Assert.Equal(("Sofort beenden", "Weiterlaufen lassen", true), (f.Ja, f.Nein, f.Warnung));
        Assert.Contains("halb fertig", f.Text);
    }

    [Fact]
    public void Rest_nicht_gestartet_nur_wenn_ein_Schritt_wegen_des_Stopps_offen_blieb()
    {
        Assert.True(AbbruchRegeln.RestNichtGestartet(true, new[] { "ok", "open" }));
        Assert.False(AbbruchRegeln.RestNichtGestartet(true, new[] { "ok", "skip", "err" }), "Stopp erst nach dem letzten Schritt: nichts blieb offen");
        Assert.False(AbbruchRegeln.RestNichtGestartet(false, new[] { "open" }));
        Assert.False(AbbruchRegeln.RestNichtGestartet(true, Array.Empty<string>()));
    }

    [Fact]
    public void Wegen_Stopp_nicht_gestartete_Schritte_sind_in_den_Ergebnissen_erkennbar()
    {
        var e = Bericht.LiesErgebnisse(@"{""results"":{""a"":{""ok"":false,""skipped"":true,""stopped"":true},""b"":{""ok"":false,""skipped"":true},""c"":{""ok"":true,""note"":""Reste""}}}");
        Assert.True(e["a"].Gestoppt);
        Assert.False(e["b"].Gestoppt);
        Assert.Equal("Reste", e["c"].Hinweis);
        Assert.Contains("$res.stopped = $true", File.ReadAllText(Repo.Engine("fixes.ps1")));
    }

    [Fact]
    public void Stopp_Marke_heisst_wie_in_der_Engine() => Assert.Equal("stop.flag", AbbruchRegeln.StoppMarke);

    [Fact]
    public void Fehlertexte_sagen_was_passiert_ist_und_was_zu_tun_ist()
    {
        var alle = new[]
        {
            FehlerTexte.ScanFehlgeschlagen(), FehlerTexte.Haengt("Scan"), FehlerTexte.StartNichtMoeglich(),
            FehlerTexte.AuswahlNichtGespeichert(), FehlerTexte.StoppNichtMoeglich(), FehlerTexte.OeffnenFehlgeschlagen(),
        };
        foreach (var f in alle)
        {
            Assert.True(f.Text.Contains("\n\nWas tun: "), $"»{f.Titel}« ohne Handlungsanweisung");
            Assert.True(f.Titel.Split(' ').Length <= 4 && !f.Titel.Contains('?') && !f.Titel.Contains(':') && !f.Titel.EndsWith("!"), $"Überschrift »{f.Titel}« bricht Regel 13");
            Assert.True(!f.Text.Contains("..."), $"»{f.Titel}« nutzt drei Punkte statt …");
        }
    }

    [Fact]
    public void Haengt_nennt_den_Vorgang() => Assert.Contains("Umsetzen hat sich", FehlerTexte.Haengt("Umsetzen").Text);

    // ---- Wiederherstellungspunkt im Bericht nach dem Umsetzen
    static readonly string[] Schritte = { "clean:temp", "faststart-off" };

    [Fact]
    public void Gelungener_oder_fehlender_Punkt_macht_keine_Zeile()
    {
        Assert.Null(ReportDialog.PunktZeile(null, Schritte));
        Assert.Null(ReportDialog.PunktZeile(new FixResult(true, "Wiederherstellungspunkt erstellt"), Schritte));
    }

    [Fact]
    public void Kein_neuer_Punkt_wegen_24_Stunden_steht_als_Hinweis_im_Bericht()
    {
        var z = ReportDialog.PunktZeile(new FixResult(true, "") { Hinweis = "In den letzten 24 Stunden gab es schon einen." }, Schritte);
        Assert.Equal(("warn", "Kein neuer Wiederherstellungspunkt"), (z.State, z.Title));
        Assert.Contains("24 Stunden", z.Msg);
    }

    [Fact]
    public void War_der_Punkt_ein_gewaehlter_Schritt_steht_sein_Ergebnis_schon_im_Bericht() =>
        Assert.Null(ReportDialog.PunktZeile(new FixResult(false, "nicht erstellt"), new[] { "restore-point", "clean:temp" }));

    [Fact]
    public void Fehlgeschlagener_Punkt_wird_eigene_Zeile_mit_Grund_und_Handlung()
    {
        var z = ReportDialog.PunktZeile(new FixResult(false, "Ohne Administratorrechte lässt sich kein Wiederherstellungspunkt erstellen. Änderungen laufen trotzdem weiter."), Schritte);
        Assert.NotNull(z);
        Assert.Equal("warn", z.State);
        Assert.Contains("Ohne Administratorrechte", z.Msg);
        Assert.Contains("Was tun:", z.Msg);
    }

    [Fact]
    public void Ohne_Grund_steht_ein_Standardtext() =>
        Assert.Contains("kein Wiederherstellungspunkt erstellt", ReportDialog.PunktZeile(new FixResult(false, ""), Schritte).Msg);

    [Fact]
    public void Bericht_zeigt_Punkt_Hinweis_ohne_ihn_als_Schritt_zu_zaehlen()
    {
        var outs = new List<FixOutcome>
        {
            ReportDialog.PunktZeile(new FixResult(false, "Kein Punkt."), Schritte),
            new() { Id = "clean:temp", Title = "Temp", State = "ok" },
            new() { Id = "faststart-off", Title = "Schnellstart", State = "ok" },
        };
        var t = ReportDialog.BerichtText(outs, true);
        Assert.Contains("== HINWEIS (1) ==", t);
        Assert.Contains("Kein Wiederherstellungspunkt", t);
        Assert.Contains("2 von 2 erledigt.", t);
        Assert.True(t.IndexOf("== HINWEIS") < t.IndexOf("== ERLEDIGT"), "Hinweis steht nicht vor den erledigten Schritten");
    }
}
