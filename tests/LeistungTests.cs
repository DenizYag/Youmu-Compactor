// Leistung der Animationen: ohne laufenden Takt rechnet die Zeitschätzung immer frisch (kein veralteter Zwischenspeicher).
using Xunit;

namespace YoumuCompactor.Tests;

[Collection("Zeiten")]
public class LeistungTests
{
    [Fact]
    public void EffMs_ohne_Takt_folgt_geaenderten_Schritten()
    {
        using var v = new ScanView { Running = true };
        var offen = new ScanStep { Group = "g", Name = "n", State = 0, ExpectedMs = 1000, Key = "k" };
        v.Steps = new() { new ScanStep { Group = "g", Name = "a", State = 2, ExpectedMs = 1000, ElapsedMs = 3000, Key = "k" }, offen };
        var vorher = v.EffMs(offen);
        v.Steps[0].ElapsedMs = 1000;
        Assert.True(v.EffMs(offen) < vorher, "Faktor muss neu berechnet werden");
    }
}
