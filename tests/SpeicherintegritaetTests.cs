// Speicherintegrität (HVCI): Die App liest sie nur und rät zum Einschalten, sie schaltet den Schutz nie aus.
using System.Text.RegularExpressions;
using Xunit;

namespace YoumuCompactor.Tests;

public class SpeicherintegritaetTests
{
    [Theory]
    [InlineData(true, "1", "an")]
    [InlineData(true, "", "an")]
    [InlineData(true, "0", "aus-neustart")]
    [InlineData(false, "1", "an-neustart")]
    [InlineData(false, "0", "aus")]
    [InlineData(false, "", "aus")]
    public void Zustand_aus_Laufzeit_und_Einstellung(bool laeuft, string eingestellt, string erwartet)
        => Assert.Equal(erwartet, PsFunktion.Aufrufen("hwdeep.ps1", "Get-HvciZustand", laeuft, eingestellt).GetString());

    [Fact]
    public void Engine_schaltet_den_Schutz_nie_aus()
    {
        foreach (var f in Repo.EngineSkripte)
        {
            var text = File.ReadAllText(Repo.Engine(f));
            Assert.DoesNotContain("hvci-off", text);
            foreach (Match m in Regex.Matches(text, @"^.*HypervisorEnforcedCodeIntegrity.*$", RegexOptions.Multiline))
                Assert.DoesNotMatch(@"Set-RegTracked|Set-ItemProperty|New-ItemProperty|reg(\.exe)? add", m.Value);
        }
        Assert.Contains("'^hvci$' { $kind = 'manual'", File.ReadAllText(Repo.Engine("plain.ps1")));
    }
}
