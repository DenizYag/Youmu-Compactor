// Prüft die eingebettete Anleitung: vorhanden, ohne externe Ressourcen und Skripte, ohne tote Sprungmarken
// und ohne Verweise auf Dateien, die nicht ausgeliefert werden.
using System.Text.RegularExpressions;
using Xunit;

namespace YoumuCompactor.Tests;

public class AnleitungTests
{
    static readonly Lazy<string> Html = new(() =>
    {
        using var s = typeof(MainForm).Assembly.GetManifestResourceStream("Anleitung.html");
        Assert.True(s != null, "Anleitung.html ist nicht in die App eingebettet");
        using var r = new StreamReader(s!);
        return r.ReadToEnd();
    });

    [Fact]
    public void Anleitung_ist_eingebettet_und_deutsch()
    {
        Assert.True(Html.Value.Contains("<html lang=\"de\">"), "html-Element ohne lang=\"de\"");
        Assert.True(Html.Value.Contains("Rückgängig machen"), "Abschnitt „Rückgängig machen“ fehlt");
    }

    [Theory]
    [InlineData("src=\"http")]
    [InlineData("href=\"http")]
    [InlineData("url(http")]
    [InlineData("@import")]
    [InlineData("<script")]
    [InlineData("<link ")]
    [InlineData("<img")]
    public void Anleitung_laedt_nichts_von_aussen(string muster)
        => Assert.True(!Html.Value.Contains(muster, StringComparison.OrdinalIgnoreCase), $"Anleitung enthält „{muster}“");

    [Fact]
    public void Jede_Sprungmarke_hat_ein_Ziel()
    {
        var ids = Regex.Matches(Html.Value, "id=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToHashSet();
        var tot = Regex.Matches(Html.Value, "href=\"([^\"]*)\"").Select(m => m.Groups[1].Value)
            .Where(h => !h.StartsWith('#') || !ids.Contains(h[1..])).ToList();
        Assert.True(tot.Count == 0, "Links ohne Ziel: " + string.Join(", ", tot));
    }

    [Theory]
    [InlineData("Claude")]
    [InlineData("Anthropic")]
    [InlineData("KI-")]
    [InlineData(".md")]
    [InlineData("Quellcode")]
    [InlineData("PLAN")]
    public void Anleitung_verweist_auf_nichts_Fehlendes(string wort)
        => Assert.True(!Html.Value.Contains(wort), $"Anleitung enthält „{wort}“");

    [Theory]
    [InlineData("VOLLSTÄNDIGER SCAN")]
    [InlineData("PROBLEME BEHEBEN")]
    [InlineData("Überspringen")]
    [InlineData("Textbericht öffnen")]
    [InlineData("Core Temp installieren")]
    [InlineData("Nicht über Rückgängig zurückholbar")]
    [InlineData("%ProgramData%\\YoumuCompactor")]
    public void Knopfnamen_und_Texte_stehen_wie_im_Programm(string text)
    {
        var quelle = string.Join("\n", Directory.GetFiles(Repo.Wurzel, "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".cs") || f.EndsWith(".ps1")) && !f.Contains("\\obj\\") && !f.Contains("\\tests\\") && !f.Contains("\\bin\\"))
            .Select(File.ReadAllText));
        Assert.True(Html.Value.Contains(text), $"„{text}“ fehlt in der Anleitung");
        Assert.True(quelle.Contains(text.Replace("\\", "\\\\")) || quelle.Contains(text), $"„{text}“ steht nicht mehr im Programm");
    }
}
