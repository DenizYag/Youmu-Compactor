// Prüft die Engine-Dateien, ohne sie auszuführen: Syntax per Parser, UTF-8-BOM (nötig für PowerShell 5.1),
// und dass jede Datei unverändert in die App eingebettet ist.
using System.Reflection;
using Xunit;

namespace YoumuCompactor.Tests;

public class EngineDateienTests
{
    public static IEnumerable<object[]> Skripte => Repo.EngineSkripte.Select(x => new object[] { x });
    public static IEnumerable<object[]> AlleEngineDateien => Repo.EngineSkripte.Append("sensors.cs").Select(x => new object[] { x });

    // Ein einziger PowerShell-Start für alle Dateien (je Datei ein Test über das gemerkte Ergebnis).
    static readonly Lazy<Dictionary<string, string[]>> Syntax = new(() => PsParser.Pruefen(Repo.EngineSkripte.Select(Repo.Engine)));

    [Fact]
    public void Es_gibt_die_neun_bekannten_Skripte()
    {
        var erwartet = new[] { "checks.ps1", "common.ps1", "debloat.ps1", "engine.ps1", "fixes.ps1", "hwdeep.ps1", "layout.ps1", "plain.ps1", "settings.ps1" };
        Assert.True(erwartet.SequenceEqual(Repo.EngineSkripte), "Engine-Skripte: " + string.Join(", ", Repo.EngineSkripte));
    }

    [Theory, MemberData(nameof(Skripte))]
    public void Skript_hat_keinen_Syntaxfehler(string datei)
    {
        var fehler = Syntax.Value[Repo.Engine(datei)];
        Assert.True(fehler.Length == 0, $"{datei}: {string.Join(" | ", fehler)}");
    }

    [Theory, MemberData(nameof(Skripte))]
    public void Skript_beginnt_mit_UTF8_BOM(string datei)
    {
        var b = new byte[3];
        using (var s = File.OpenRead(Repo.Engine(datei))) s.ReadExactly(b);
        Assert.True(b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF, $"{datei} hat kein UTF-8-BOM (PowerShell 5.1 liest Umlaute sonst falsch)");
    }

    [Theory, MemberData(nameof(AlleEngineDateien))]
    public void Datei_ist_unveraendert_eingebettet(string datei)
    {
        using var s = typeof(MainForm).Assembly.GetManifestResourceStream("engine\\" + datei);
        Assert.True(s != null, $"engine\\{datei} fehlt in der App");
        using var m = new MemoryStream(); s!.CopyTo(m);
        Assert.True(File.ReadAllBytes(Repo.Engine(datei)).AsSpan().SequenceEqual(m.ToArray()), $"{datei}: eingebettete Fassung weicht ab (App neu bauen)");
    }

    [Fact]
    public void Es_ist_nichts_Fremdes_unter_engine_eingebettet()
    {
        var eingebettet = typeof(MainForm).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("engine\\")).Select(n => n[7..]).OrderBy(x => x).ToArray();
        var erwartet = Repo.EngineSkripte.Append("sensors.cs").OrderBy(x => x).ToArray();
        Assert.True(erwartet.SequenceEqual(eingebettet), "eingebettet: " + string.Join(", ", eingebettet));
    }

    [Fact]
    public void Parser_meldet_einen_echten_Syntaxfehler()
    {
        // Gegenprobe: ohne sie könnte der Parser-Test leer durchlaufen
        var ordner = Repo.NeuerTempOrdner();
        try
        {
            var kaputt = Path.Combine(ordner, "kaputt.ps1");
            File.WriteAllText(kaputt, "function A { if ($x) { 1 \r\n", new System.Text.UTF8Encoding(true));
            var r = PsParser.Pruefen(new[] { kaputt });
            Assert.True(r[kaputt].Length > 0, "Der Parser hat den Fehler nicht gefunden");
        }
        finally { Directory.Delete(ordner, true); }
    }
}
