// Sensor-Einordnung: Messwerte den Arten zuordnen (PcOpt.Sensors), Farbe nach Temperatur und Bewertung des Belastungstests.
using System.Text.Json;
using PcOpt;
using Xunit;

namespace YoumuCompactor.Tests;

public class SensorEinordnungTests
{
    static string Art(string typ, string label, string gruppe = "") =>
        Reflektion.Statisch<string>(typeof(Sensors), "Classify", new SensorValue { Type = typ, Label = label, Group = gruppe });

    [Theory]
    [InlineData("temp", "CPU (Tctl/Tdie)", "", "cputemp")]
    [InlineData("temp", "CPU Package", "", "cputemp")]
    [InlineData("temp", "CPU (Tdie)", "", "cputemp")]
    [InlineData("temp", "CPU Die (average)", "", "cputemp")]
    [InlineData("temp", "GPU Temperature", "", "gputemp")]
    [InlineData("temp", "GPU Hot Spot Temperature", "", "gpuhotspot")]
    [InlineData("temp", "GPU Hotspot", "", "gpuhotspot")]
    [InlineData("temp", "Drive Temperature", "", "disktemp")]
    [InlineData("temp", "Temperature", "S.M.A.R.T.: Samsung SSD 990", "disktemp")]
    [InlineData("temp", "Temperature", "CPU [#0]", "")]
    [InlineData("usage", "Total CPU Usage", "", "cpuload")]
    [InlineData("usage", "Core 0 T0 Usage", "", "")]
    [InlineData("clock", "Core Clocks (avg)", "", "cpuclock")]
    [InlineData("clock", "Average Effective Clock", "", "cpuclock")]
    [InlineData("clock", "Bus Clock", "", "")]
    [InlineData("power", "CPU Package Power", "", "cpupower")]
    [InlineData("power", "CPU PPT", "", "cpupower")]
    [InlineData("power", "GPU Power", "", "")]
    [InlineData("fan", "CPU", "", "cpufan")]
    [InlineData("fan", "Chassis 1", "", "")]
    [InlineData("volt", "CPU Package", "", "")]   // Art muss zum Typ passen
    public void Classify_ordnet_Messwerte_der_Art_zu(string typ, string label, string gruppe, string erwartet) => Assert.Equal(erwartet, Art(typ, label, gruppe));

    [Fact]
    public void Find_liefert_den_hoechsten_Wert_der_Art_oder_null()
    {
        var liste = new List<SensorValue>
        {
            new() { Kind = "disktemp", Value = 40 }, new() { Kind = "disktemp", Value = 52 }, new() { Kind = "cputemp", Value = 61 }, new() { Kind = "", Value = 99 },
        };
        Assert.Equal(52, Sensors.Find(liste, "disktemp").Value);
        Assert.Equal(61, Sensors.Find(liste, "cputemp").Value);
        Assert.Null(Sensors.Find(liste, "gputemp"));
        Assert.Null(Sensors.Find(new List<SensorValue>(), "cputemp"));
    }

    [Theory]
    [InlineData(40.0, "Lime")]
    [InlineData(69.9, "Lime")]
    [InlineData(70.0, "Amber")]
    [InlineData(84.9, "Amber")]
    [InlineData(85.0, "Red")]
    [InlineData(120.0, "Red")]
    public void Temp_faerbt_nach_Warn_und_Grenzwert(double grad, string farbe)
    {
        var erwartet = farbe switch { "Lime" => Theme.Lime, "Amber" => Theme.Amber, _ => Theme.Red };
        Assert.Equal(erwartet, Reflektion.Statisch<Color>(typeof(SensorPanel), "Temp", grad, 70.0, 85.0));
    }
}

/// Bewertung des 60-Sekunden-Belastungstests (SensorPanel.Evaluate): Messreihe hineinlegen, Ergebnis aus stress-last.json lesen.
public class BelastungstestBewertungTests : IDisposable
{
    readonly string ordner = Repo.NeuerTempOrdner();
    public void Dispose() { try { Directory.Delete(ordner, true); } catch (IOException) { } }

    JsonElement Bewerten(double[] temps, double[] takte, double leerlauf = 35)
    {
        using var panel = new SensorPanel(ordner);
        var proben = Reflektion.Feld<List<(double T, double Temp, double Clock, double Load)>>(panel, "samples");
        for (int i = 0; i < Math.Max(temps.Length, takte.Length); i++)
            proben.Add((i, i < temps.Length ? temps[i] : double.NaN, i < takte.Length ? takte[i] : double.NaN, 100));
        Reflektion.SetzeFeld(panel, "idleTemp", leerlauf);
        Reflektion.Aufrufen(panel, "Evaluate");
        using var d = JsonDocument.Parse(File.ReadAllText(Path.Combine(ordner, "stress-last.json")));
        return d.RootElement.Clone();
    }

    static double[] Gleich(double wert, int n = 30) => Enumerable.Repeat(wert, n).ToArray();

    [Theory]
    [InlineData(65.0, "sehr gut")]
    [InlineData(70.0, "gut")]
    [InlineData(79.9, "gut")]
    [InlineData(80.0, "akzeptabel")]
    [InlineData(89.9, "akzeptabel")]
    [InlineData(90.0, "schlecht")]
    public void Bewertung_richtet_sich_nach_der_hoechsten_Temperatur(double spitze, string erwartet)
    {
        var t = Gleich(60); t[10] = spitze;
        var r = Bewerten(t, Array.Empty<double>());
        Assert.Equal(erwartet, r.GetProperty("rating").GetString());
        Assert.Equal(spitze, r.GetProperty("maxTemp").GetDouble());
    }

    [Fact]
    public void Ohne_Temperaturquelle_gibt_es_keine_Bewertung()
    {
        var r = Bewerten(Array.Empty<double>(), Gleich(4000));
        Assert.Equal("unbekannt", r.GetProperty("rating").GetString());
        Assert.Contains("Ohne Temperaturquelle", r.GetProperty("advice").GetString());
    }

    [Fact]
    public void Fallender_Takt_stuft_eine_gute_Kuehlung_herab()
    {
        var takte = Gleich(4000).Select((x, i) => i < 15 ? 4000.0 : 3000.0).ToArray();
        var r = Bewerten(Gleich(65), takte);
        Assert.Equal("akzeptabel", r.GetProperty("rating").GetString());
        Assert.Contains("Drosselung", r.GetProperty("advice").GetString());
    }

    [Fact]
    public void Fallender_Takt_macht_eine_schlechte_Bewertung_nicht_besser()
    {
        var takte = Gleich(4000).Select((x, i) => i < 15 ? 4000.0 : 3000.0).ToArray();
        Assert.Equal("schlecht", Bewerten(Gleich(95), takte).GetProperty("rating").GetString());
    }

    [Fact]
    public void Gleichbleibender_Takt_aendert_nichts() => Assert.Equal("sehr gut", Bewerten(Gleich(60), Gleich(4000)).GetProperty("rating").GetString());
}
