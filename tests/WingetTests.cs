// winget-Tabelle (layout.ps1, ConvertFrom-WingetTable): erfundene Beispielausgaben deutsch und englisch, winget wird nie aufgerufen.
using System.Text.Json;
using Xunit;

namespace YoumuCompactor.Tests;

public class WingetTests
{
    record Zeile(string Name, string Id, string Version, string Available);

    static Zeile[] Lesen(string text)
    {
        var e = PsFunktion.Aufrufen("layout.ps1", "ConvertFrom-WingetTable", text);
        if (e.ValueKind == JsonValueKind.Null) return new Zeile[0];
        var liste = e.ValueKind == JsonValueKind.Array ? e.EnumerateArray().ToArray() : new[] { e };
        return liste.Select(x => new Zeile(x.GetProperty("Name").GetString()!, x.GetProperty("Id").GetString()!,
            x.GetProperty("Version").GetString()!, x.GetProperty("Available").GetString()!)).ToArray();
    }

    static string Tabelle(params string[] z) => string.Join("\r\n", z);

    [Fact]
    public void Englische_Ausgabe_mit_Quelle_wird_gelesen()
    {
        var r = Lesen(Tabelle(
            "Name                      Id                        Version   Available Source",
            "------------------------------------------------------------------------------",
            "Mozilla Firefox (x64 en)  Mozilla.Firefox           120.0     121.0.1   winget",
            "7-Zip                     7zip.7zip                 23.01     24.08     winget",
            "Notepad++ (64-bit x64)    Notepad++.Notepad++       8.6.1     8.7       winget",
            "3 upgrades available."));
        Assert.True(r.Length == 3, "Zeilen: " + r.Length);
        Assert.Equal(new Zeile("Mozilla Firefox (x64 en)", "Mozilla.Firefox", "120.0", "121.0.1"), r[0]);
        Assert.Equal(new Zeile("7-Zip", "7zip.7zip", "23.01", "24.08"), r[1]);
        Assert.Equal("Notepad++.Notepad++", r[2].Id);
    }

    [Fact]
    public void Deutsche_Ausgabe_mit_Umlauten_und_Fusszeile_wird_gelesen()
    {
        var r = Lesen(Tabelle(
            "Name                    ID                      Version  Verfügbar Quelle",
            "-------------------------------------------------------------------------",
            "Microsoft Teams         Microsoft.Teams         1.6.0    1.7.2     winget",
            "VLC media player        VideoLAN.VLC            3.0.18   3.0.21    winget",
            "2 Aktualisierungen verfügbar.",
            "Die folgenden Pakete haben eine Aktualisierung, benötigen aber explizite Angabe:",
            "Name                    ID                      Version  Verfügbar Quelle",
            "-------------------------------------------------------------------------",
            "Anderes Programm        Foo.Bar                 1.0      2.0       winget"));
        Assert.True(r.Select(x => x.Id).SequenceEqual(new[] { "Microsoft.Teams", "VideoLAN.VLC" }), "Ids: " + string.Join(",", r.Select(x => x.Id)));
    }

    [Fact]
    public void Gekuerzter_Name_mit_Auslassungszeichen_verschiebt_nichts()
    {
        var r = Lesen(Tabelle(
            "Name                         Id                       Version Available Source",
            "------------------------------------------------------------------------------",
            "Microsoft Visual Studio Bu…  Microsoft.VisualStudio.BuildTools 17.8.1 17.9.0 winget",
            "Adobe Acrobat (64-bit)       Adobe.Acrobat.Reader.64-bit 23.8 24.1 winget"));
        Assert.True(r.Length == 2);
        Assert.Equal("Microsoft Visual Studio Bu…", r[0].Name);
        Assert.Equal("Microsoft.VisualStudio.BuildTools", r[0].Id);
        Assert.Equal("17.9.0", r[0].Available);
        Assert.Equal("Adobe.Acrobat.Reader.64-bit", r[1].Id);
    }

    [Fact]
    public void Gekuerzte_Id_gibt_keinen_Fund()
    {
        var r = Lesen(Tabelle(
            "Name      Id                     Version Available Source",
            "----------------------------------------------------------",
            "Langes    Microsoft.VisualStud…  17.8    17.9      winget",
            "Kurz      Foo.Bar                1.0     2.0       winget"));
        Assert.True(r.Length == 1 && r[0].Id == "Foo.Bar", "Zeilen: " + string.Join(",", r.Select(x => x.Id)));
    }

    [Fact]
    public void Breite_Zeichen_im_Namen_verschieben_die_Spalten_nicht()
    {
        // Das Anzeige-Raster stimmt mit den Zeichenpositionen nicht überein (je 2 Spalten pro Zeichen): nur die Wortfolge zählt
        var r = Lesen(Tabelle(
            "Name                 Id                   Version Available Source",
            "---------------------------------------------------------------",
            "网易云音乐 官方版 NetEase.CloudMusic 2.10 3.0 winget",
            "Foo       Foo.Bar 1.0 2.0 winget"));
        Assert.True(r.Length == 2);
        Assert.Equal("网易云音乐 官方版", r[0].Name);
        Assert.Equal("NetEase.CloudMusic", r[0].Id);
        Assert.Equal("3.0", r[0].Available);
    }

    [Fact]
    public void Fortschrittszeichen_und_Leerzeilen_stoeren_nicht()
    {
        var text = "\r-\r\\\r|\r   \r\n" + "   \r\n" + "\r█▒▒▒▒▒▒▒▒▒  10%\r██████████  100%\r\n" +
            "Name   Id       Version Available Source\r\n" + "\r\n" + "---------------------------------------\r\n" +
            "App    Foo.App  1.0     1.1       winget\r\n" + "\r\n" + "1 upgrades available.\r\n";
        var r = Lesen(text);
        Assert.True(r.Length == 1 && r[0].Id == "Foo.App" && r[0].Available == "1.1", "Zeilen: " + r.Length);
    }

    [Fact]
    public void Fortschritt_vor_der_Zeile_im_selben_Textstueck_wird_verworfen()
    {
        var r = Lesen("Name   Id       Version Available Source\n" + "----------------------------------------\n" +
            "\r  -  \rApp    Foo.App  1.0     1.1       winget\n");
        Assert.True(r.Length == 1 && r[0].Name == "App", "Zeilen: " + r.Length);
    }

    [Fact]
    public void Version_mit_Vergleichszeichen_und_unbekannte_Version_und_fehlende_Quelle()
    {
        var r = Lesen(Tabelle(
            "Name    Id         Version  Available Source",
            "---------------------------------------------",
            "Alt     Foo.Alt    < 1.2.0  1.3.0     winget",
            "Fremd   Foo.Fremd  Unknown  2.0       winget",
            "Ohne    Foo.Ohne   1.0      1.1"));
        Assert.True(r.Length == 3, "Zeilen: " + r.Length);
        Assert.Equal("< 1.2.0", r[0].Version);
        Assert.Equal("Foo.Alt", r[0].Id);
        Assert.Equal("Unknown", r[1].Version);
        Assert.Equal(new Zeile("Ohne", "Foo.Ohne", "1.0", "1.1"), r[2]);
    }

    [Fact]
    public void Tabelle_ohne_Quellspalte_wird_gelesen()
    {
        var r = Lesen(Tabelle(
            "Name         Id            Version Available",
            "---------------------------------------------",
            "Mein Tool    Foo.MeinTool  1.0     1.1"));
        Assert.True(r.Length == 1 && r[0].Name == "Mein Tool" && r[0].Id == "Foo.MeinTool");
    }

    [Theory]
    [InlineData("")]
    [InlineData("Es wurden keine installierten Pakete gefunden, die den Eingabekriterien entsprechen.")]
    [InlineData("Name Id Version Available Source\r\nApp Foo.App 1.0 1.1 winget")]   // ohne Trennlinie
    public void Ohne_Tabelle_gibt_es_keine_Zeilen(string text) => Assert.Empty(Lesen(text));

    [Theory]
    [InlineData("Nombre   Id        Versión  Disponible Origen")]       // Spanisch
    [InlineData("Nazwa    Identyfikator  Wersja  Dostępne  Źródło")]    // Polnisch
    public void Kopfzeile_in_anderer_Sprache_wird_ueber_die_Trennlinie_erkannt(string kopf)
    {
        var r = Lesen(Tabelle(kopf, "--------------------------------------------------", "App     Foo.App   1.0     1.1        winget"));
        Assert.True(r.Length == 1 && r[0].Id == "Foo.App" && r[0].Name == "App" && r[0].Available == "1.1", "Zeilen: " + r.Length);
    }

    [Theory]
    [InlineData("Nimi    Tunniste  Versio")]                        // zu wenige Spalten
    [InlineData("a b c d e f g h i")]                               // Satz statt Kopfzeile
    [InlineData("Name    Id  Version  Verfügbar:  5")]             // keine reine Wörter-Kopfzeile
    public void Unklare_Kopfzeile_gibt_keinen_Fund(string kopf)
    {
        Assert.Empty(Lesen(Tabelle(kopf, "-------------------------------------------", "App     Foo.App   1.0     1.1        winget")));
    }

    [Fact]
    public void Version_mit_Leerzeichen_verschiebt_die_Id_nicht()
    {
        var r = Lesen(Tabelle(
            "Name             Id             Version        Available     Source",
            "--------------------------------------------------------------------",
            "Zoom Workplace   Zoom.Zoom      5.13.3 (11494) 5.13.4.11835  winget",
            "7-Zip            7zip.7zip      23.01 beta2    24.08         winget",
            "Store App        9NBLGGH4NNS1   1.0            1.1           msstore"));
        Assert.Equal(new[] { new Zeile("Zoom Workplace", "Zoom.Zoom", "5.13.3 (11494)", "5.13.4.11835"), new Zeile("7-Zip", "7zip.7zip", "23.01 beta2", "24.08"), new Zeile("Store App", "9NBLGGH4NNS1", "1.0", "1.1") }, r);
    }

    [Fact]
    public void Mehrteilige_Spaltenkoepfe_werden_gelesen()
    {
        var r = Lesen(Tabelle("이름   장치 ID   버전   사용 가능   원본", "----------------------------------------", "App    Foo.App   1.0    1.1         winget"));
        Assert.Equal(new[] { new Zeile("App", "Foo.App", "1.0", "1.1") }, r);
    }

    [Fact]
    public void Name_mit_Zahl_am_Anfang_beendet_die_Tabelle_nicht_die_Fusszeile_schon()
    {
        var r = Lesen(Tabelle(
            "Name               Id              Version Available Source",
            "------------------------------------------------------------",
            "7 Taskbar Tweaker  RaMMicHaeL.7tt  5.1     5.2       winget",
            "Git                Git.Git         2.40    2.41      winget",
            "2 upgrades available.",
            "Fremd              Foo.Fremd       1.0     1.1       winget"));
        Assert.True(r.Select(x => x.Id).SequenceEqual(new[] { "RaMMicHaeL.7tt", "Git.Git" }), string.Join(",", r.Select(x => x.Id)));
    }

    [Fact]
    public void Gekuerzte_Id_wird_nicht_durch_ein_Wort_aus_dem_Namen_ersetzt()
    {
        Assert.Empty(Lesen(Tabelle("Name Id Version Available Source", "------------------------------", "Neues Paint.NET dotPDN.Pai… 5.0 5.1 winget")));
    }

    [Fact]
    public void Alle_Aufrufer_filtern_das_Ergebnis_erst_nach_dem_Speichern_in_eine_Variable()
    {
        // Get-WingetUpgrades gibt das Array per », (…)« als EIN Objekt aus; »Get-WingetUpgrades | Where-Object« sähe nur dieses eine Array als $_
        foreach (var datei in new[] { "fixes.ps1", "layout.ps1" })
            Assert.DoesNotContain("Get-WingetUpgrades |", File.ReadAllText(Repo.Engine(datei)));
        Assert.Contains("$alle = Get-WingetUpgrades", File.ReadAllText(Repo.Engine("fixes.ps1")));
    }

    [Fact]
    public void Falsch_dekodierte_Id_gibt_keinen_Fund()
    {
        var r = Lesen(Tabelle(
            "Name   Id            Version Available Source",
            "---------------------------------------------",
            "App    Foo.BarΓÇª    1.0     1.1       winget"));
        Assert.Empty(r);
    }

    [Fact]
    public void Get_WingetUpgrades_nutzt_die_reine_Funktion()
    {
        // winget selbst wird nie gestartet; es genügt zu prüfen, dass die Tabelle nicht mehr über Spaltenpositionen gelesen wird
        var text = File.ReadAllText(Repo.Engine("layout.ps1"));
        Assert.Contains("ConvertFrom-WingetTable ($raw -join", text);
        Assert.DoesNotContain("$starts[3]", text);
    }
}
