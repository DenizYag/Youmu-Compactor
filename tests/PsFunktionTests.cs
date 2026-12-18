// Reine PowerShell-Funktionen der Engine, einzeln über den Helfer aufgerufen (die Engine selbst läuft nie).
using System.Text.Json;
using Xunit;

namespace YoumuCompactor.Tests;

public class PsFunktionTests
{
    static string Text(string datei, string name, params object[] a) => PsFunktion.Aufrufen(datei, name, a).GetString();

    // ---- Schutz des Helfers
    [Theory]
    [InlineData("Invoke-Fix")]
    [InlineData("Remove-Game")]
    [InlineData("Invoke-Fixes")]
    [InlineData("")]
    public void Helfer_lehnt_Funktionen_ausserhalb_der_Liste_ab(string name)
    {
        // bricht ab, bevor PowerShell überhaupt startet
        Assert.Throws<InvalidOperationException>(() => PsFunktion.Aufrufen("fixes.ps1", name));
    }

    [Fact]
    public void Helfer_meldet_fehlende_Datei()
    {
        Assert.Throws<FileNotFoundException>(() => PsFunktion.Aufrufen("gibt-es-nicht.ps1", "Format-Bytes", 1));
    }

    [Fact]
    public void Helfer_meldet_Funktion_die_in_der_Datei_nicht_steht()
    {
        Assert.Throws<InvalidOperationException>(() => PsFunktion.Aufrufen("plain.ps1", "Format-Bytes", 1));
    }

    // ---- common.ps1
    [Theory]
    [InlineData(512.0, "1 KB")]
    [InlineData(5242880.0, "5 MB")]
    [InlineData(1610612736.0, "1,5 GB")]
    [InlineData(2199023255552.0, "2,00 TB")]
    public void FormatBytes_waehlt_Einheit_und_rundet(double bytes, string erwartet) => Assert.Equal(erwartet, Text("common.ps1", "Format-Bytes", bytes));

    [Fact]
    public void FormatReason_nimmt_nur_die_erste_Zeile_und_ersetzt_den_Strich()
    {
        Assert.Equal("a/b c", Text("common.ps1", "Format-Reason", "a|b \t c\nzweite Zeile"));
    }

    [Fact]
    public void FormatReason_kuerzt_Ausreisser_auf_600_Zeichen()
    {
        Assert.Equal(600, Text("common.ps1", "Format-Reason", new string('x', 2000)).Length);
    }

    [Fact]
    public void FormatReason_laesst_Umlaute_und_Pfeile_heil()
    {
        Assert.Equal("Größe → fertig", Text("common.ps1", "Format-Reason", "Größe → fertig"));
    }

    // ---- plain.ps1
    [Fact]
    public void GetFirstLine_liefert_die_erste_Zeile_ohne_Rand() => Assert.Equal("Eins", Text("plain.ps1", "Get-FirstLine", "  Eins  \nZwei"));

    [Theory]
    [InlineData("Hallo Welt.", "hallo   welt", true)]
    [InlineData("Fertig!", "fertig", true)]
    [InlineData("Eins", "Zwei", false)]
    [InlineData("", "", false)]
    public void TestSameText_vergleicht_ohne_Gross_Klein_und_Schlusszeichen(string a, string b, bool erwartet)
    {
        Assert.Equal(erwartet, PsFunktion.Aufrufen("plain.ps1", "Test-SameText", a, b).ValueKind == JsonValueKind.True);
    }

    // ---- layout.ps1, settings.ps1
    [Fact]
    public void Rot13_ist_seine_eigene_Umkehrung()
    {
        var chiffre = Text("layout.ps1", "ConvertFrom-Rot13", "Hello, Welt 42!");
        Assert.Equal("Uryyb, Jryg 42!", chiffre);
        Assert.Equal("Hello, Welt 42!", Text("layout.ps1", "ConvertFrom-Rot13", chiffre));
    }

    [Theory]
    [InlineData(0, "weniger als einen Monat")]
    [InlineData(1, "1 Monat")]
    [InlineData(7, "7 Monate")]
    public void FormatMonths_nennt_Einzahl_und_Mehrzahl(int n, string erwartet) => Assert.Equal(erwartet, Text("settings.ps1", "Format-Months", n));

    // ---- debloat.ps1
    [Theory]
    [InlineData(0, "")]
    [InlineData(1605, "Installer meldet: Programm ist nicht (mehr) installiert")]
    [InlineData(5, "Zugriff verweigert – Adminrechte nötig")]
    [InlineData(4711, "Deinstaller endete mit Code 4711")]
    public void UninstallCodeText_uebersetzt_bekannte_Codes(int code, string erwartet) => Assert.Equal(erwartet, Text("debloat.ps1", "Get-UninstallCodeText", code));

    [Fact]
    public void SplitCommandLine_trennt_Datei_in_Anfuehrung_von_den_Argumenten()
    {
        var r = PsFunktion.Aufrufen("debloat.ps1", "Split-CommandLine", "\"C:\\Pfad mit Leerzeichen\\x.exe\" /a /b");
        Assert.Equal("C:\\Pfad mit Leerzeichen\\x.exe", r[0].GetString());
        Assert.Equal("/a /b", r[1].GetString());
    }

    [Fact]
    public void SplitCommandLine_findet_exe_ohne_Anfuehrung()
    {
        var r = PsFunktion.Aufrufen("debloat.ps1", "Split-CommandLine", "C:\\Tools\\unins000.exe /SILENT");
        Assert.Equal("C:\\Tools\\unins000.exe", r[0].GetString());
        Assert.Equal("/SILENT", r[1].GetString());
    }

    // ---- checks.ps1
    [Theory]
    [InlineData("\"C:\\Program Files\\App\\app.exe\" --min", "C:\\Program Files\\App\\app.exe")]
    [InlineData("C:\\Tools\\run.cmd /x", "C:\\Tools\\run.cmd")]
    [InlineData("notepad.exe datei.txt", "notepad.exe")]
    [InlineData("tool -x", "tool")]
    public void GetExeFromCmd_findet_das_Programm(string befehl, string erwartet) => Assert.Equal(erwartet, Text("checks.ps1", "Get-ExeFromCmd", befehl));

    // ---- fixes.ps1 (Get-WingetReason ruft Get-InstallerCodeText auf)
    [Fact]
    public void WingetReason_Code_0_ist_ok_ohne_Grund()
    {
        var r = PsFunktion.Aufrufen("fixes.ps1", "Get-WingetReason", 0, "");
        Assert.Equal("ok", r.GetProperty("State").GetString());
        Assert.Equal("", r.GetProperty("Reason").GetString());
    }

    [Theory]
    [InlineData(0x8A150109u, "reboot")]
    [InlineData(0x8A15010Du, "ok")]       // schon aktuell
    [InlineData(0x8A150001u, "err")]
    [InlineData(0xFFFFFFFFu, "err")]      // unbekannt (-1)
    public void WingetReason_ordnet_Codes_ein(uint roh, string zustand)
    {
        int code = unchecked((int)roh);
        Assert.Equal(zustand, PsFunktion.Aufrufen("fixes.ps1", "Get-WingetReason", code, "").GetProperty("State").GetString());
    }

    [Fact]
    public void WingetReason_uebersetzt_den_Installer_Code_aus_der_Ausgabe()
    {
        var r = PsFunktion.Aufrufen("fixes.ps1", "Get-WingetReason", unchecked((int)0x8A150101u), "Installer failed with exit code: 1618");
        Assert.Equal("err", r.GetProperty("State").GetString());
        Assert.Contains("Eine andere Installation läuft gerade", r.GetProperty("Reason").GetString());
        Assert.Contains("(Code 1618)", r.GetProperty("Reason").GetString());
    }

    [Fact]
    public void WingetReason_Installer_Code_3010_heisst_Neustart()
    {
        Assert.Equal("reboot", PsFunktion.Aufrufen("fixes.ps1", "Get-WingetReason", unchecked((int)0x8A150101u), "Installer failed with exit code: 3010").GetProperty("State").GetString());
    }

    [Theory]
    [InlineData(1618, "Eine andere Installation läuft gerade")]
    [InlineData(1603, "Schwerer Installer-Fehler")]
    public void InstallerCodeText_uebersetzt_bekannte_Codes(int code, string anfang) => Assert.StartsWith(anfang, Text("fixes.ps1", "Get-InstallerCodeText", code));

    [Fact]
    public void InstallerCodeText_unbekannter_Code_gibt_leeren_Text()
    {
        // Ergebnis kommt als leerer Text (oder null, wenn PowerShell nichts ausgibt) – beides heißt »unbekannt«
        var r = PsFunktion.Aufrufen("fixes.ps1", "Get-InstallerCodeText", 99999);
        Assert.True(r.ValueKind == JsonValueKind.Null || r.GetString() == "");
    }
}
