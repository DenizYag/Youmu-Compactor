// Skalierung (Paket 16): Dialoge passen in den Arbeitsbereich, Knopfbreite folgt dem Text, DPI-Modus der App.
using System.Reflection;
using Xunit;

namespace YoumuCompactor.Tests;

public class SkalierungTests
{
    static readonly Rectangle Bildschirm1366 = new(0, 0, 1366, 728);   // 1366x768 abzüglich Taskleiste
    static readonly Rectangle Bildschirm1280 = new(0, 0, 1280, 680);   // 1920x1080 bei 150 %

    [Theory]
    [InlineData(900, 740)]
    [InlineData(820, 640)]
    [InlineData(774, 720)]
    public void Dialoge_passen_auf_kleine_Bildschirme(int b, int h)
    {
        foreach (var bereich in new[] { Bildschirm1366, Bildschirm1280 })
        {
            var s = Mass.Begrenzen(new Size(b, h), bereich);
            Assert.True(s.Width <= bereich.Width && s.Height <= bereich.Height, $"{s} passt nicht in {bereich.Size}");
        }
    }

    [Fact]
    public void Auf_grossen_Bildschirmen_bleibt_die_Wunschgroesse()
    {
        var s = Mass.Begrenzen(new Size(900, 740), new Rectangle(0, 0, 1920, 1140));
        Assert.True(s == new Size(900, 740), "geändert: " + s);
    }

    [Fact]
    public void Begrenzen_laesst_Luft_zum_Rand_und_kippt_nie_unter_1()
    {
        Assert.True(Mass.Begrenzen(new Size(2000, 2000), new Rectangle(0, 0, 1000, 600)) == new Size(952, 552), "kein Rand");
        var winzig = Mass.Begrenzen(new Size(900, 700), new Rectangle(0, 0, 10, 10));
        Assert.True(winzig.Width >= 1 && winzig.Height >= 1, "Größe " + winzig);
    }

    [Theory]
    [InlineData(50, 130)]    // kurzer Text: Mindestbreite
    [InlineData(90, 130)]
    [InlineData(150, 190)]   // langer Text: Text + 40
    public void Knopfbreite_folgt_dem_Text_mit_Mindestbreite(int text, int erwartet) =>
        Assert.True(Mass.KnopfBreite(text) == erwartet, $"{text} → {Mass.KnopfBreite(text)}");

    [Fact]
    public void Abbrechen_Knopf_ist_breit_genug_fuer_Weiterlaufen_lassen()
    {
        int text;
        using (var f = Theme.Ui(9.5f, FontStyle.Bold)) text = TextRenderer.MeasureText("Weiterlaufen lassen", f).Width;
        Assert.True(Mass.KnopfBreite("Weiterlaufen lassen") >= text + 40, "zu schmal für " + text + " px Text");
        Assert.True(Mass.KnopfBreite("Nein") == 130, "Mindestbreite verloren");
    }

    [Fact]
    public void Dialog_baut_den_Nein_Knopf_aus_der_Textbreite()
    {
        using var d = (Form)typeof(NeonDialog).GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Single()
            .Invoke(new object[] { "Frage", "Text", "Vorgang stoppen", "Weiterlaufen lassen", Theme.Red, null });
        var nein = AlleKinder(d).OfType<NeonButton>().Single(b => b.Text == "Weiterlaufen lassen");
        Assert.True(nein.Width == Mass.KnopfBreite("Weiterlaufen lassen"), "Breite " + nein.Width);
        Assert.True(nein.Width > 130, "Breite blieb fest bei " + nein.Width);
    }

    static IEnumerable<Control> AlleKinder(Control c) => c.Controls.Cast<Control>().SelectMany(k => new[] { k }.Concat(AlleKinder(k)));

    [Fact]
    public void Langer_Text_rollt_und_Dialog_bleibt_im_Arbeitsbereich()
    {
        // sehr langer Text: Größe bleibt im Arbeitsbereich des Bildschirms, der Text rollt
        using var d = (Form)typeof(NeonDialog).GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Single()
            .Invoke(new object[] { "Frage", string.Join("\n", Enumerable.Repeat("Eine lange Zeile, die den Dialog hoch macht.", 60)), "Ja", "Nein", Theme.Red, Mascot.Mood.Worried });
        var bereich = System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
        Assert.True(d.Width <= bereich.Width && d.Height <= bereich.Height, $"{d.Size} größer als {bereich.Size}");
        var text = AlleKinder(d).OfType<TextBox>().Single();
        Assert.True(text.ScrollBars == ScrollBars.Vertical, "langer Text rollt nicht");
    }

    [Fact]
    public void App_laesst_Windows_gleichmaessig_skalieren()
    {
        // Feste Pixelmaße im Code gelten nur, wenn das ganze Fenster mitwächst (Skizze E, Variante 1)
        var csproj = File.ReadAllText(Pfad("app", "YoumuCompactor.csproj"));
        Assert.True(csproj.Contains("<ApplicationHighDpiMode>DpiUnawareGdiScaled</ApplicationHighDpiMode>"), "DPI-Modus nicht DpiUnawareGdiScaled");
    }

    // Die Ausgabe liegt bei Testläufen außerhalb des Projekts (--artifacts-path): Projektordner über den Pfad dieser Quelldatei
    static string Pfad(string ordner, string datei, [System.Runtime.CompilerServices.CallerFilePath] string quelle = "") =>
        Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(quelle))!, ordner, datei);
}
