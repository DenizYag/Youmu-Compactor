// Paket 08: report.json und fixresults.json lesen (Bericht) und Engine-Zeilen auswerten (EngineZeile) – alles mit erfundenen Beispieldaten.
using System.Text.Json;
using Xunit;

namespace YoumuCompactor.Tests;

public class BerichtLesenTests
{
    [Fact]
    public void Alte_Rueckgaengig_Liste_zeigt_nur_offene_Eintraege_und_wirft_nie()
    {
        var ordner = Repo.NeuerTempOrdner();
        try
        {
            var f = Path.Combine(ordner, "undo.json");
            Assert.Empty(Bericht.AlteAenderungen(null));
            Assert.Empty(Bericht.AlteAenderungen(f));
            File.WriteAllText(f, @"[{""uid"":""1"",""label"":""Offen"",""time"":""2026-12-01T10:00:00"",""undone"":false},{""uid"":""2"",""label"":""Zurück"",""undone"":true}]");
            Assert.Equal(new[] { ("2026-12-01T10:00:00", "Offen") }, Bericht.AlteAenderungen(f));
            File.WriteAllText(f, "{ kaputt");
            Assert.Empty(Bericht.AlteAenderungen(f));
        }
        finally { Directory.Delete(ordner, true); }
    }

    static JsonElement Json(string s) { using var d = JsonDocument.Parse(s); return d.RootElement.Clone(); }

    // Erfundener Bericht: zwei Kategorien, ein Bündel, ein Plan, ein älterer Fund ohne Klartext-Schicht.
    const string Beispiel = """
    {
      "time": "2026-03-04T10:15:00", "duration": 125,
      "system": { "computer": "TESTPC", "os": "Windows 11", "cpu": "", "ram": "16 GB", "gpu": "  ", "uptime": "" },
      "scores": { "overall": 72, "categories": {
        "security": { "name": "Sicherheit", "score": 80, "counts": { "critical": 1, "high": 2, "medium": 3, "low": 4, "info": 9 } },
        "storage":  { "name": "Speicher",   "score": 60 } } },
      "groups": { "clean": ["Datenmüll", "Nimmt Platz weg."], "kaputt": "x", "kurz": ["nur eins"] },
      "findings": [
        { "cat": "storage", "id": "tmp", "title": "Temp-Dateien", "sev": "low", "detail": "d", "rec": "weg damit", "kind": "auto", "group": "clean",
          "stitle": "Temp", "swhy": "alt", "bytes": 2048, "pick": "tmp-clean", "defoff": true, "pending": "true",
          "fixes": [ { "id": "tmp-clean", "label": "Löschen", "admin": false, "risk": "low", "confirm": false, "note": "", "available": true } ] },
        { "cat": "storage", "id": "plan", "title": "Plan", "sev": "info", "detail": "Zeile eins\nZeile zwei", "kind": "plansum" },
        { "cat": "security", "id": "alt-ok", "title": "Alles gut", "sev": "ok", "fixes": [] },
        { "cat": "security", "id": "alt-fix", "title": "Firewall aus", "sev": "high", "rec": "einschalten",
          "fixes": [ { "id": "open:ms-settings:windowsdefender", "label": "Öffnen" }, { "id": "firewall-on", "label": "Einschalten", "available": "true" } ] },
        { "cat": "security", "id": "alt-hand", "title": "BIOS", "sev": "medium",
          "fixes": { "id": "run:fw-reboot", "label": "BIOS" } }
      ]
    }
    """;

    // ---------------------------------------------------------------- Bericht.Lesen
    [Fact]
    public void Beispielbericht_liefert_Note_Dauer_Zeit_und_alle_Funde()
    {
        var d = Bericht.Lesen(Beispiel);
        Assert.Equal(72, d.Note);
        Assert.Equal(125, d.Dauer);
        Assert.Equal(new DateTime(2026, 3, 4, 10, 15, 0), d.Zeit);
        Assert.Equal(5, d.Funde.Count);
    }

    [Fact]
    public void Kategorien_zaehlen_nur_die_vier_Schweregrade_und_fehlende_Zaehler_sind_null()
    {
        var k = Bericht.Lesen(Beispiel).Kategorien;
        Assert.Equal(("Sicherheit", 80, 10), k["security"]);   // 1+2+3+4, »info« zählt nicht mit
        Assert.Equal(("Speicher", 60, 0), k["storage"]);
    }

    [Fact]
    public void Fund_uebernimmt_Felder_und_liest_Zahl_Text_und_Schalter_richtig()
    {
        var f = Bericht.Lesen(Beispiel).Funde[0];
        Assert.Equal(("storage", "tmp", "auto", "clean"), (f.Cat, f.Id, f.Kind, f.Group));
        Assert.Equal(2048, f.Bytes);
        Assert.Equal("tmp-clean", f.Pick);
        Assert.True(f.Pending);   // PowerShell schreibt Schalter auch als Text
        Assert.True(f.DefOff);
        Assert.Equal("Temp", f.STitle);
        Assert.Equal("alt", f.SWhy);
        Assert.Single(f.Fixes);
        Assert.Equal(new FixItem("tmp-clean", "Löschen", false, "low", false, "", true), f.Fixes[0]);
    }

    [Fact]
    public void DefOff_zaehlt_nur_als_echtes_JSON_true()
    {
        var f = Bericht.Lesen("""{"scores":{"overall":1},"findings":[{"id":"a","defoff":true},{"id":"b","defoff":"true"},{"id":"c"}]}""").Funde;
        Assert.Equal(new[] { true, false, false }, f.Select(x => x.DefOff).ToArray());
    }

    [Fact]
    public void Kurztitel_und_Kurzgrund_fallen_auf_Titel_und_Empfehlung_zurueck()
    {
        var f = Bericht.Lesen("""{"scores":{"overall":1},"findings":[{"id":"a","title":"Titel","rec":"Empfehlung","kind":"ask"}]}""").Funde[0];
        Assert.Equal("Titel", f.STitle);
        Assert.Equal("Empfehlung", f.SWhy);
    }

    [Fact]
    public void Bytes_nur_als_Zahl_sonst_null()
    {
        var f = Bericht.Lesen("""{"scores":{"overall":1},"findings":[{"id":"a","bytes":"12"},{"id":"b"},{"id":"c","bytes":7}]}""").Funde;
        Assert.Equal(new long[] { 0, 0, 7 }, f.Select(x => x.Bytes).ToArray());
    }

    [Fact]
    public void Aelterer_Bericht_ohne_Art_waehlt_Info_Ask_oder_Manual()
    {
        var f = Bericht.Lesen(Beispiel).Funde;
        Assert.Equal("info", f[2].Kind);                 // sev ok
        Assert.Equal("ask", f[3].Kind);                  // hat einen echten Fix
        Assert.Equal("firewall-on", f[3].Pick);          // open:/run:/start-app: zählen nicht als Fix
        Assert.Equal("manual", f[4].Kind);               // nur »Öffnen«-Aktion
        Assert.Equal("", f[4].Pick);
    }

    [Fact]
    public void Fehlende_Art_bei_Info_und_ok_bleibt_Info_auch_mit_Fix()
    {
        var f = Bericht.Lesen("""{"scores":{"overall":1},"findings":[{"id":"a","sev":"info","fixes":[{"id":"x"}]}]}""").Funde[0];
        Assert.Equal("info", f.Kind);
        Assert.Equal("x", f.Pick);
    }

    [Fact]
    public void Einzelobjekt_der_PowerShell_wird_wie_eine_Liste_gelesen()
    {
        var d = Bericht.Lesen("""{"scores":{"overall":1},"findings":{"id":"a","kind":"auto","fixes":{"id":"f1","label":"L"}}}""");
        Assert.Equal("a", d.Funde.Single().Id);
        Assert.Equal("f1", d.Funde[0].Fixes.Single().Id);
    }

    [Fact]
    public void Ready_ist_ausdruecklich_oder_aus_verfuegbarem_Fix_abgeleitet()
    {
        var f = Bericht.Lesen("""
        {"scores":{"overall":1},"findings":[
          {"id":"a","kind":"auto","pick":"x","fixes":[{"id":"x","available":true}]},
          {"id":"b","kind":"auto","pick":"x","fixes":[{"id":"x","available":false}]},
          {"id":"c","kind":"auto","pick":"x","ready":true,"fixes":[]},
          {"id":"d","kind":"auto","pick":"x","ready":false,"fixes":[{"id":"x","available":true}]}]}
        """).Funde;
        Assert.Equal(new[] { true, false, true, false }, f.Select(x => x.Ready).ToArray());
    }

    [Fact]
    public void Ohne_Funde_ist_die_Liste_leer()
    {
        var d = Bericht.Lesen("""{"scores":{"overall":90}}""");
        Assert.Empty(d.Funde);
        Assert.Equal(90, d.Note);
        Assert.Empty(d.Kategorien);
        Assert.Equal("", d.PlanText);
    }

    [Fact]
    public void Plantext_kommt_aus_dem_Fund_plan_mit_Zeilenwechsel_als_Luecke()
        => Assert.Equal("Zeile eins     Zeile zwei", Bericht.Lesen(Beispiel).PlanText);

    [Fact]
    public void Systemzeilen_ohne_leere_Angaben_und_ohne_leere_Laufzeit()
        => Assert.Equal(new[] { "TESTPC", "Windows 11", "16 GB" }, Bericht.Lesen(Beispiel).System.Select(x => x.Item2).ToArray());

    [Fact]
    public void Laufzeit_steht_mit_Vorsatz_in_den_Systemzeilen()
        => Assert.Equal("läuft seit 3 Tage", Bericht.Lesen("""{"scores":{"overall":1},"system":{"uptime":"3 Tage"}}""").System.Single().Item2);

    [Fact]
    public void Gruppen_brauchen_eine_Liste_mit_mindestens_zwei_Texten()
    {
        var g = Bericht.Lesen(Beispiel).Gruppen;
        Assert.Equal(("Datenmüll", "Nimmt Platz weg."), g["clean"]);
        Assert.False(g.ContainsKey("kaputt"));
        Assert.False(g.ContainsKey("kurz"));
    }

    [Fact]
    public void Unlesbare_Zeit_wird_durch_jetzt_ersetzt()
    {
        var d = Bericht.Lesen("""{"time":"gestern","scores":{"overall":1}}""");
        Assert.InRange((DateTime.Now - d.Zeit).TotalSeconds, -5, 5);
    }

    [Fact]
    public void Fehlender_Block_scores_wirft_damit_der_alte_Stand_bleibt() => Assert.ThrowsAny<Exception>(() => Bericht.Lesen("""{"findings":[]}"""));

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("kein json")]
    [InlineData("{\"scores\": ")]
    public void Kaputtes_JSON_wirft_JsonException(string text) => Assert.ThrowsAny<JsonException>(() => Bericht.Lesen(text));

    [Theory]
    [InlineData("[]")]
    [InlineData("42")]
    [InlineData("{}")]
    public void Falsche_Grundform_wirft(string text) => Assert.ThrowsAny<Exception>(() => Bericht.Lesen(text));

    // ---------------------------------------------------------------- fixresults.json
    [Fact]
    public void Ergebnisse_lesen_alle_Felder_und_lassen_nur_sichere_Links_durch()
    {
        var e = Bericht.LiesErgebnisse("""
        {"results":{
          "a":{"ok":true,"msg":"erledigt","reboot":true,"from":"C:\\x","to":"D:\\x"},
          "b":{"ok":false,"msg":"Fehler","url":"https://suche.example/?q=a b"},
          "c":{"ok":false,"skipped":true,"url":"javascript:alert(1)"}}}
        """);
        Assert.Equal(3, e.Count);
        Assert.True(e["a"].Ok); Assert.True(e["a"].Reboot);
        Assert.Equal(("C:\\x", "D:\\x"), (e["a"].From, e["a"].To));
        Assert.Equal("https://suche.example/?q=a%20b", e["b"].Url);
        Assert.True(e["c"].Skipped);
        Assert.Equal("", e["c"].Url);
    }

    [Fact]
    public void Ergebnisse_ohne_Block_results_sind_leer() => Assert.Empty(Bericht.LiesErgebnisse("""{"x":1}"""));

    [Fact]
    public void Ergebnisse_mit_kaputtem_JSON_werfen() => Assert.ThrowsAny<JsonException>(() => Bericht.LiesErgebnisse("{\"results\":"));

    // ---------------------------------------------------------------- Verlauf
    [Fact]
    public void Verlauf_nimmt_die_zehn_neuesten_ältester_zuerst_und_meldet_kaputte_Dateien()
    {
        var ordner = Repo.NeuerTempOrdner();
        for (int i = 1; i <= 12; i++) File.WriteAllText(Path.Combine(ordner, $"scan-2026-01-{i:00}.json"), $"{{\"scores\":{{\"overall\":{i * 5}}}}}");
        File.WriteAllText(Path.Combine(ordner, "scan-2026-01-11b.json"), "{kaputt");   // sortiert zwischen 11 und 12
        File.WriteAllText(Path.Combine(ordner, "anderes.json"), """{"scores":{"overall":1}}""");
        var gemeldet = new List<string>();
        var v = Bericht.Verlauf(ordner, (ort, ex) => gemeldet.Add(ort + ":" + ex.GetType().Name));
        Assert.Equal(new[] { 35, 40, 45, 50, 55, 60 }, v.TakeLast(6).ToArray());   // 03..12 ohne die kaputte Datei
        Assert.Equal(9, v.Count);
        Assert.Single(gemeldet);
    }

    [Fact]
    public void Verlauf_ohne_Ordner_wirft_damit_die_Oberflaeche_ihn_leeren_kann()
        => Assert.ThrowsAny<IOException>(() => Bericht.Verlauf(Path.Combine(Repo.NeuerTempOrdner(), "gibt-es-nicht"), (_, _) => { }));

    // ---------------------------------------------------------------- Hilfen (vorher per Reflexion in MainForm geprüft)
    [Theory]
    [InlineData("https://beispiel.de/a b", "https://beispiel.de/a%20b")]
    [InlineData(" http://beispiel.de ", "http://beispiel.de/")]
    [InlineData("javascript:alert(1)", "")]
    [InlineData("file:///C:/Windows/system32/cmd.exe", "")]
    [InlineData("ms-settings:", "")]
    [InlineData("nur text", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void SafeUrl_laesst_nur_http_und_https_durch(string url, string erwartet) => Assert.Equal(erwartet, Bericht.SafeUrl(url));

    [Fact]
    public void Str_liest_Text_Zahlen_Listen_und_fehlende_Felder()
    {
        var o = Json("""{"a":"x","b":null,"c":[1,"z"],"d":5,"e":true}""");
        Assert.Equal("x", Bericht.Str(o, "a"));
        Assert.Equal("", Bericht.Str(o, "b"));
        Assert.Equal("1\nz", Bericht.Str(o, "c"));   // PowerShell macht aus Textlisten Arrays
        Assert.Equal("5", Bericht.Str(o, "d"));
        Assert.Equal("True", Bericht.Str(o, "e"));
        Assert.Equal("", Bericht.Str(o, "fehlt"));
        Assert.Equal("", Bericht.Str(Json("[1]"), "a"));   // kein Objekt
    }

    [Fact]
    public void Int_liest_nur_echte_ganze_Zahlen()
    {
        var o = Json("""{"n":5,"s":"5","f":1.5,"neg":-3}""");
        Assert.Equal(5, Bericht.Int(o, "n"));
        Assert.Equal(-3, Bericht.Int(o, "neg"));
        Assert.Equal(0, Bericht.Int(o, "s"));
        Assert.Equal(0, Bericht.Int(o, "f"));
        Assert.Equal(0, Bericht.Int(o, "fehlt"));
    }

    [Fact]
    public void Bool_kennt_true_und_die_Textformen_von_PowerShell()
    {
        var o = Json("""{"a":true,"b":"true","c":"True","d":"1","e":false,"f":"nein","g":1}""");
        foreach (var k in new[] { "a", "b", "c", "d" }) Assert.True(Bericht.Bool(o, k), k);
        foreach (var k in new[] { "e", "f", "g", "fehlt" }) Assert.False(Bericht.Bool(o, k), k);
    }

    [Fact]
    public void Arr_macht_aus_Einzelobjekt_der_PowerShell_eine_Liste()
    {
        var o = Json("""{"liste":[{"id":1},{"id":2}],"einzeln":{"id":3},"text":"x","leer":[]}""");
        Assert.Equal(2, Bericht.Arr(o, "liste").Count());
        Assert.Equal(3, Bericht.Arr(o, "einzeln").Single().GetProperty("id").GetInt32());
        Assert.Empty(Bericht.Arr(o, "text"));
        Assert.Empty(Bericht.Arr(o, "leer"));
        Assert.Empty(Bericht.Arr(o, "fehlt"));
    }
}

public class EngineZeileBerichtTests
{
    [Fact]
    public void Schrittliste_wird_an_Semikolon_getrennt()
    {
        var z = EngineZeile.Lesen("@T|Erster Schritt;Zweiter;Dritter");
        Assert.Equal(ZeilenArt.Schritte, z.Art);
        Assert.Equal(new[] { "Erster Schritt", "Zweiter", "Dritter" }, z.Schritte);
    }

    [Fact]
    public void Schrittliste_ohne_Inhalt_wird_ignoriert() => Assert.Equal(ZeilenArt.Ignoriert, EngineZeile.Lesen("@T").Art);

    [Fact]
    public void Schrittstart_liest_Nummer_Limit_und_Sekunden()
    {
        var z = EngineZeile.Lesen("@S|4|120|12.5");
        Assert.Equal(ZeilenArt.SchrittStart, z.Art);
        Assert.Equal((4, 120, 12.5), (z.Index, z.Limit, z.Sekunden));
    }

    [Fact]
    public void Schrittstart_ohne_Limit_nimmt_600_Sekunden()
    {
        var z = EngineZeile.Lesen("@S|2");
        Assert.Equal((2, 600, 0.0), (z.Index, z.Limit, z.Sekunden));
    }

    [Theory]
    [InlineData("@S")]
    [InlineData("@S|x|30")]
    [InlineData("@S|-1|30")]
    public void Schrittstart_mit_unbrauchbarer_Nummer_bleibt_ein_Start_ohne_Nummer_aber_mit_Limit(string zeile)
    {
        var z = EngineZeile.Lesen(zeile);
        Assert.Equal(ZeilenArt.SchrittStart, z.Art);   // die Uhr des Wächters wird trotzdem zurückgesetzt
        Assert.Equal(-1, z.Index);
    }

    [Fact]
    public void Schrittstart_Limit_null_heisst_ohne_Limit() => Assert.Equal(0, EngineZeile.Lesen("@S|1|0").Limit);

    [Fact]
    public void Sekunden_werden_unabhaengig_von_der_Landessprache_mit_Punkt_gelesen()
    {
        Assert.Equal(1.5, EngineZeile.Lesen("@S|1|60|1.5").Sekunden);
        Assert.Equal(0, EngineZeile.Lesen("@S|1|60|1,5").Sekunden);   // Komma ist kein Dezimaltrenner
        Assert.Equal(0, EngineZeile.Lesen("@S|1|60|abc").Sekunden);
    }

    [Fact]
    public void Schrittende_liest_Nummer_Sekunden_Zustand_und_Grund()
    {
        var z = EngineZeile.Lesen("@E|3|42.5| OK |alles gut");
        Assert.Equal(ZeilenArt.SchrittEnde, z.Art);
        Assert.Equal((3, 42.5, "ok", "alles gut"), (z.Index, z.Sekunden, z.Zustand, z.Text));
    }

    [Fact]
    public void Schrittende_mit_senkrechtem_Strich_im_Grund_haengt_die_Teile_mit_Leerzeichen_an()
    {
        var z = EngineZeile.Lesen("@E|1|5|err|Datei a|Datei b|Code 5");
        Assert.Equal("err", z.Zustand);
        Assert.Equal("Datei a Datei b Code 5", z.Text);
    }

    [Fact]
    public void Schrittende_ohne_Grund_hat_leeren_Text()
    {
        var z = EngineZeile.Lesen("@E|0|1|skip");
        Assert.Equal(("skip", ""), (z.Zustand, z.Text));
    }

    [Theory]
    [InlineData("@E|1|5")]
    [InlineData("@E|x|5|ok")]
    [InlineData("@E")]
    public void Schrittende_mit_zu_wenigen_oder_falschen_Feldern_wird_ignoriert(string zeile) => Assert.Equal(ZeilenArt.Ignoriert, EngineZeile.Lesen(zeile).Art);

    [Fact]
    public void Zwischenstand_behaelt_senkrechte_Striche_im_Text()
    {
        var z = EngineZeile.Lesen("@P|2|Kopiere a|b|c");
        Assert.Equal(ZeilenArt.Zwischenstand, z.Art);
        Assert.Equal((2, "Kopiere a|b|c"), (z.Index, z.Text));
    }

    [Fact]
    public void Zwischenstand_ohne_Nummer_gehoert_zum_laufenden_Schritt() => Assert.Equal(-1, EngineZeile.Lesen("@P|abc|Text").Index);

    [Fact]
    public void Zwischenstand_ohne_Text_wird_ignoriert() => Assert.Equal(ZeilenArt.Ignoriert, EngineZeile.Lesen("@P|2").Art);

    [Fact]
    public void Ende_und_Meldung_und_freier_Text()
    {
        Assert.Equal(ZeilenArt.Fertig, EngineZeile.Lesen("@D").Art);
        var m = EngineZeile.Lesen("@L|Hallo|Welt");
        Assert.Equal((ZeilenArt.Meldung, "Hallo|Welt"), (m.Art, m.Text));
        Assert.Equal("", EngineZeile.Lesen("@L").Text);
        var t = EngineZeile.Lesen("irgendeine Zeile");
        Assert.Equal((ZeilenArt.Text, "irgendeine Zeile"), (t.Art, t.Text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Leere_Zeilen_werden_ignoriert(string zeile) => Assert.Equal(ZeilenArt.Ignoriert, EngineZeile.Lesen(zeile).Art);

    [Fact]
    public void Marken_muessen_genau_passen() => Assert.Equal(ZeilenArt.Text, EngineZeile.Lesen("@e|1|2|ok").Art);
}
