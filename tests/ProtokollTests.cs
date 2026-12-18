using Xunit;

namespace YoumuCompactor.Tests;

public class ProtokollTests
{
    [Fact]
    public void Zeile_enthaelt_Ort_Typ_und_Text()
    {
        var z = Protokoll.Zeile("Scan.Laden", new InvalidOperationException("kaputt"));
        Assert.Contains("Scan.Laden", z);
        Assert.Contains("InvalidOperationException: kaputt", z);
    }

    [Fact]
    public void Benutzerpfad_wird_nicht_mitgeschrieben()
    {
        var z = Protokoll.Zeile("x", new FileNotFoundException(@"Could not find file 'C:\Users\Max Muster\Documents\Spiel\a.exe'."));
        Assert.DoesNotContain("Max", z);
        Assert.DoesNotContain("Spiel", z);
        Assert.Contains("'<Pfad>'", z);
    }

    [Theory]
    [InlineData(@"Zugriff auf den Pfad D:\Games\Mein Spiel\save.dat verweigert", "Games")]
    [InlineData(@"Netz \\server\freigabe\ordner nicht erreichbar", "freigabe")]
    [InlineData(@"Fehler in C:\Users\anna.beispiel\AppData\Local\x", "anna")]
    public void Pfade_aller_Laufwerke_und_Netzfreigaben_fallen_weg(string text, string verboten)
    {
        var r = Protokoll.OhnePfade(text);
        Assert.DoesNotContain(verboten, r);
        Assert.Contains("<Pfad>", r);
    }

    [Fact]
    public void Windows_Benutzername_wird_ersetzt()
    {
        var name = Environment.UserName;
        if (name.Length < 3) return;   // so kurze Namen werden bewusst nicht ersetzt
        var r = Protokoll.OhnePfade($"Konto {name} gesperrt");
        Assert.DoesNotContain(name, r, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<Benutzer>", r);
    }

    [Fact]
    public void Text_ist_einzeilig_und_hoechstens_300_Zeichen_lang()
    {
        var r = Protokoll.OhnePfade("a\r\nb\n\n  c " + new string('x', 1000));
        Assert.DoesNotContain("\n", r);
        Assert.StartsWith("a b c x", r);
        Assert.True(r.Length <= 301, "Länge " + r.Length);
    }

    [Fact]
    public void Ohne_Ausnahme_oder_Text_gibt_es_keinen_Absturz()
    {
        Assert.Equal("", Protokoll.OhnePfade(null));
        Assert.Contains("-:", Protokoll.Zeile("x", null));
    }

    [Fact]
    public void Schreibe_haengt_Zeilen_an_und_legt_den_Ordner_an()
    {
        var ordner = Repo.NeuerTempOrdner();
        try
        {
            var datei = Path.Combine(ordner, "unterordner", "app.log");
            Protokoll.Schreibe(datei, "A", new Exception("eins"));
            Protokoll.Schreibe(datei, "B", new Exception("zwei"));
            var zeilen = File.ReadAllLines(datei);
            Assert.Equal(2, zeilen.Length);
            Assert.Contains("A  Exception: eins", zeilen[0]);
            Assert.Contains("B  Exception: zwei", zeilen[1]);
        }
        finally { Directory.Delete(ordner, true); }
    }

    [Fact]
    public void Schreibe_wirft_nie_auch_wenn_die_Datei_ein_Ordner_ist()
    {
        var ordner = Repo.NeuerTempOrdner();
        try { Protokoll.Schreibe(ordner, "A", new Exception("x")); }   // darf nicht werfen
        finally { Directory.Delete(ordner, true); }
    }

    [Fact]
    public void Zu_grosse_Datei_wird_neu_begonnen()
    {
        var ordner = Repo.NeuerTempOrdner();
        try
        {
            var datei = Path.Combine(ordner, "app.log");
            File.WriteAllBytes(datei, new byte[600 * 1024]);
            Protokoll.Schreibe(datei, "A", new Exception("neu"));
            Assert.True(new FileInfo(datei).Length < 1024, "Datei wurde nicht neu begonnen");
        }
        finally { Directory.Delete(ordner, true); }
    }
}
