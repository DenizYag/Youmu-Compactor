// Paket 17: Startgröße, Versionsanzeige, Anleitung öffnen (Datei schreiben) und Demo-Schalter nur im Debug-Bau.
using System.Reflection;
using Xunit;

namespace YoumuCompactor.Tests;

public class StartTests
{
    [Theory]
    [InlineData(1920, 1040, 1440, 920)]
    [InlineData(1366, 728, 1366, 728)]   // kleiner Bildschirm: nie größer als der Arbeitsbereich
    [InlineData(1024, 700, 1024, 700)]
    public void Startgroesse_passt_in_den_Arbeitsbereich(int bw, int bh, int w, int h)
    {
        var (start, minimum) = MainForm.StartGroesse(new Rectangle(0, 0, bw, bh));
        Assert.True(start == new Size(w, h), $"Start: {start}");
        Assert.True(minimum.Width <= start.Width && minimum.Height <= start.Height, $"Minimum {minimum} größer als Start {start}");
    }

    [Fact]
    public void Version_kommt_aus_der_Assembly()
    {
        var erwartet = typeof(MainForm).Assembly.GetName().Version!;
        Assert.True(MainForm.VersionNr == $"{erwartet.Major}.{erwartet.Minor}.{erwartet.Build}", "Version: " + MainForm.VersionNr);
    }

    [Fact]
    public void Anleitung_wird_als_Datei_geschrieben()
    {
        var ordner = Path.Combine(@"C:\Users\Deniz.Yagbasan\Desktop\Projekte\Andere\_Temp\youmu-p17", "anleitung-test");
        var datei = MainForm.AnleitungSchreiben(ordner);
        Assert.True(File.Exists(datei) && datei.EndsWith("Anleitung.html"), "Datei fehlt: " + datei);
        Assert.True(File.ReadAllText(datei).Contains("<html lang=\"de\">"), "Anleitung ohne html-Kopf");
    }

#if !DEBUG
    [Fact]
    public void Release_kennt_keine_Demo_Schalter()
    {
        var dll = typeof(MainForm).Assembly.Location;
        var utf16 = System.Text.Encoding.Unicode.GetBytes("--demo-");
        var bytes = File.ReadAllBytes(dll);
        bool gefunden = false;
        for (int i = 0; i + utf16.Length <= bytes.Length && !gefunden; i++) gefunden = bytes.AsSpan(i, utf16.Length).SequenceEqual(utf16);
        Assert.True(!gefunden, "Release enthält --demo-");
    }
#endif
}
