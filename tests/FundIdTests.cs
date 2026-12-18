// Prüft per Text, dass keine Fund-Id in zwei Engine-Dateien vergeben wird (sonst überschreibt oder verdoppelt sich ein Fund).
// Mehrfache Vergabe in einer Datei ist erlaubt: dort sind es Fälle desselben Funds (if/else).
using System.Text.RegularExpressions;
using Xunit;

namespace YoumuCompactor.Tests;

public class FundIdTests
{
    // Nur feste Ids; berechnete wie "ping-$($t.H)" enthalten ein $ und werden übersprungen.
    static readonly Regex FundAufruf = new(@"Add-Finding\s+\w+\s+([A-Za-z0-9_-]+)\b");

    static Dictionary<string, HashSet<string>> IdsJeDatei() =>
        Repo.EngineSkripte.SelectMany(d => FundAufruf.Matches(File.ReadAllText(Repo.Engine(d))).Select(m => (id: m.Groups[1].Value, datei: d)))
            .GroupBy(x => x.id).ToDictionary(g => g.Key, g => g.Select(x => x.datei).ToHashSet());

    // Absichtlich: hwdeep ersetzt "bios" aus checks (entfernt den alten Fund zuerst); settings legt "drv-wu" nur an, wenn der Scan keinen lieferte.
    static readonly string[] Ersetzer = { "bios", "drv-wu" };

    [Fact]
    public void FundId_wird_nur_in_einer_Datei_vergeben()
    {
        var doppelt = IdsJeDatei().Where(p => p.Value.Count > 1 && !Ersetzer.Contains(p.Key)).Select(p => $"{p.Key} in {string.Join(", ", p.Value)}").ToArray();
        Assert.True(doppelt.Length == 0, "Doppelte Fund-Ids: " + string.Join("; ", doppelt));
    }

    [Theory, InlineData("ram-single"), InlineData("ram-mix"), InlineData("gpu-pcie")]
    public void Aeltere_Doppel_Funde_sind_aus_checks_raus(string id)
    {
        Assert.DoesNotContain("checks.ps1", IdsJeDatei().GetValueOrDefault(id) ?? new HashSet<string>());
    }
}
