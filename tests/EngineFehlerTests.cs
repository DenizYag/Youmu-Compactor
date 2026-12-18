// Paket 14: Engine-Fehler bleiben sichtbar (keine leeren catch in engine.ps1 und common.ps1, sfc-Meldung nach Rückgabewert).
using System.Text.RegularExpressions;
using Xunit;

namespace YoumuCompactor.Tests;

public class EngineFehlerTests
{
    // Gesucht wird die PowerShell-Schreibweise "catch {}"; der eingebettete C#-Code in common.ps1 schreibt "catch { }".
    [Theory]
    [InlineData("engine.ps1")]
    [InlineData("common.ps1")]
    public void Kein_leeres_PowerShell_catch(string datei)
    {
        var treffer = Regex.Matches(File.ReadAllText(Repo.Engine(datei)), @"catch\s*\{\}").Count;
        Assert.True(treffer == 0, $"{datei}: {treffer} leere catch-Blöcke");
    }

    [Fact]
    public void Nicht_lesbare_data_json_wird_gemeldet()
    {
        var text = File.ReadAllText(Repo.Engine("engine.ps1"));
        Assert.Contains("data.json) nicht lesbar", text);
    }

    [Fact]
    public void Sfc_Code_null_ist_Erfolg_und_nennt_keinen_Fehler()
    {
        var t = PsFunktion.Aufrufen("common.ps1", "Get-SfcText", 0).GetString();
        Assert.True(t.StartsWith("SFC beendet") && !t.Contains("nicht"), t);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void Sfc_anderer_Code_nennt_Code_und_Fehler(int code)
    {
        var t = PsFunktion.Aufrufen("common.ps1", "Get-SfcText", code).GetString();
        Assert.True(t.Contains($"Code {code}") && t.Contains("nicht alles"), t);
    }
}
