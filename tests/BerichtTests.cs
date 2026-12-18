// Bericht nach dem Umsetzen (Klartext der Datei reports\umsetzen-*.txt) und das Lesen von Berichts-JSON (private Hilfen in MainForm).
using System.Text.Json;
using Xunit;

namespace YoumuCompactor.Tests;

public class UmsetzBerichtTests
{
    static FixOutcome Aus(string zustand, string titel = "Schritt", string id = "x", string msg = "", string url = "", string von = "", string nach = "") =>
        new() { Id = id, Title = titel, State = zustand, Msg = msg, Url = url, From = von, To = nach };

    static string Text(bool komplett, params FixOutcome[] a) => ReportDialog.Text(a.ToList(), komplett);

    [Fact]
    public void Kopf_nennt_Programm_und_Datum() => Assert.Contains("Youmu Compactor – Umsetzen am " + DateTime.Now.ToString("dd.MM.yyyy"), Text(true));

    [Fact]
    public void Zusammenfassung_zaehlt_erledigt_Neustart_Fehler_und_Uebersprungenes()
    {
        var t = Text(true, Aus("ok"), Aus("reboot"), Aus("err"), Aus("skip"));
        Assert.Contains("2 von 4 erledigt (1 wirkt erst nach einem Neustart), 1 nicht geklappt, 1 übersprungen.", t);
        Assert.DoesNotContain("vorzeitig", t);
    }

    [Fact]
    public void Zusammenfassung_zaehlt_Zeitlimit_als_nicht_geklappt_und_nutzt_die_Mehrzahl()
    {
        var t = Text(true, Aus("reboot"), Aus("reboot"), Aus("timeout"));
        Assert.Contains("2 von 3 erledigt (2 wirken erst nach einem Neustart), 1 nicht geklappt.", t);
    }

    [Fact]
    public void Ohne_Ausgaenge_steht_null_von_null() => Assert.Contains("0 von 0 erledigt.", Text(true));

    [Fact]
    public void Abgebrochener_Lauf_wird_gekennzeichnet() => Assert.Contains("Der Vorgang wurde vorzeitig beendet – Details im Protokoll.", Text(false, Aus("ok")));

    [Fact]
    public void Abschnitte_stehen_in_fester_Reihenfolge_mit_Anzahl()
    {
        var t = Text(true, Aus("ok", "A"), Aus("open", "B"), Aus("skip", "C"), Aus("reboot", "D"), Aus("ok", "E", von: "C:\\a", nach: "D:\\a"), Aus("timeout", "F"), Aus("err", "G"));
        var reihe = new[] { "== NICHT GEKLAPPT (1) ==", "== ZEITLIMIT ERREICHT (1) ==", "== VERSCHOBEN (1) ==", "== WARTET AUF NEUSTART (1) ==", "== ÜBERSPRUNGEN (1) ==", "== NICHT MEHR DRANGEKOMMEN (1) ==", "== ERLEDIGT (1) ==" };
        var stellen = reihe.Select(r => t.IndexOf(r, StringComparison.Ordinal)).ToArray();
        Assert.DoesNotContain(-1, stellen);
        Assert.Equal(stellen.OrderBy(x => x).ToArray(), stellen);
    }

    [Fact]
    public void Umzug_zeigt_von_und_nach_und_steht_nicht_unter_erledigt()
    {
        var t = Text(true, Aus("ok", "Spiel", von: "C:\\Spiele\\A", nach: "D:\\Spiele\\A"));
        Assert.Contains("    von: C:\\Spiele\\A", t);
        Assert.Contains("    nach: D:\\Spiele\\A", t);
        Assert.DoesNotContain("ERLEDIGT", t);
    }

    [Fact]
    public void Suchlink_nur_bei_Fehler_und_Zeitlimit()
    {
        var t = Text(true, Aus("err", "A", url: "https://a.example/"), Aus("timeout", "B", url: "https://b.example/"), Aus("ok", "C", url: "https://c.example/"));
        Assert.Contains("Lösung suchen: https://a.example/", t);
        Assert.Contains("Lösung suchen: https://b.example/", t);
        Assert.DoesNotContain("c.example", t);
    }

    [Fact]
    public void Erledigt_zeigt_Meldung_einzeilig()
    {
        var t = Text(true, Aus("ok", "A", msg: "zeile eins\nzeile zwei"), Aus("ok", "B"));
        Assert.Contains("- A – zeile eins zeile zwei", t);
        Assert.Contains("- B\r\n", t);
    }

    [Fact]
    public void Updatehinweis_nur_wenn_ein_winget_Schritt_dabei_war()
    {
        Assert.Contains("Hinweis zu Updates: " + TaskList.UpdateNote, Text(true, Aus("ok", id: "winget:Foo.Bar")));
        Assert.DoesNotContain("Hinweis zu Updates", Text(true, Aus("ok", id: "sfc")));
    }
}

public class BerichtLesenTests
{
    static JsonElement Json(string s) { using var d = JsonDocument.Parse(s); return d.RootElement.Clone(); }
    static T M<T>(string name, params object[] a) => Reflektion.Statisch<T>(typeof(MainForm), name, a);

    [Theory]
    [InlineData("https://beispiel.de/a b", "https://beispiel.de/a%20b")]
    [InlineData(" http://beispiel.de ", "http://beispiel.de/")]
    [InlineData("javascript:alert(1)", "")]
    [InlineData("file:///C:/Windows/system32/cmd.exe", "")]
    [InlineData("ms-settings:", "")]
    [InlineData("nur text", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void SafeUrl_laesst_nur_http_und_https_durch(string url, string erwartet) => Assert.Equal(erwartet, M<string>("SafeUrl", url));

    [Fact]
    public void Str_liest_Text_Zahlen_Listen_und_fehlende_Felder()
    {
        var o = Json("""{"a":"x","b":null,"c":[1,"z"],"d":5,"e":true}""");
        Assert.Equal("x", M<string>("Str", o, "a"));
        Assert.Equal("", M<string>("Str", o, "b"));
        Assert.Equal("1\nz", M<string>("Str", o, "c"));   // PowerShell macht aus Textlisten Arrays
        Assert.Equal("5", M<string>("Str", o, "d"));
        Assert.Equal("True", M<string>("Str", o, "e"));
        Assert.Equal("", M<string>("Str", o, "fehlt"));
        Assert.Equal("", M<string>("Str", Json("[1]"), "a"));   // kein Objekt
    }

    [Fact]
    public void Int_liest_nur_echte_ganze_Zahlen()
    {
        var o = Json("""{"n":5,"s":"5","f":1.5,"neg":-3}""");
        Assert.Equal(5, M<int>("Int", o, "n"));
        Assert.Equal(-3, M<int>("Int", o, "neg"));
        Assert.Equal(0, M<int>("Int", o, "s"));
        Assert.Equal(0, M<int>("Int", o, "f"));
        Assert.Equal(0, M<int>("Int", o, "fehlt"));
    }

    [Fact]
    public void Bool_kennt_true_und_die_Textformen_von_PowerShell()
    {
        var o = Json("""{"a":true,"b":"true","c":"True","d":"1","e":false,"f":"nein","g":1}""");
        foreach (var k in new[] { "a", "b", "c", "d" }) Assert.True(M<bool>("Bool", o, k), k);
        foreach (var k in new[] { "e", "f", "g", "fehlt" }) Assert.False(M<bool>("Bool", o, k), k);
    }

    [Fact]
    public void Arr_macht_aus_Einzelobjekt_der_PowerShell_eine_Liste()
    {
        var o = Json("""{"liste":[{"id":1},{"id":2}],"einzeln":{"id":3},"text":"x","leer":[]}""");
        Assert.Equal(2, M<IEnumerable<JsonElement>>("Arr", o, "liste").Count());
        Assert.Equal(3, M<IEnumerable<JsonElement>>("Arr", o, "einzeln").Single().GetProperty("id").GetInt32());
        Assert.Empty(M<IEnumerable<JsonElement>>("Arr", o, "text"));
        Assert.Empty(M<IEnumerable<JsonElement>>("Arr", o, "leer"));
        Assert.Empty(M<IEnumerable<JsonElement>>("Arr", o, "fehlt"));
    }
}
