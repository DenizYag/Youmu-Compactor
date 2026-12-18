// Aufgabenliste per Tastatur: Zielzeile für auf/ab, Bild auf/ab, Pos1/Ende; Leertaste und Enter in der Liste.
using System.Reflection;
using Xunit;

namespace YoumuCompactor.Tests;

public class TaskViewTastaturTests
{
    // Oberkanten wie in der Liste: Zeile 0 bei 4, danach je 66 weiter
    static float[] Oben(int n) => Enumerable.Range(0, n).Select(i => 4f + i * 66).ToArray();

    [Theory]
    [InlineData(0, Keys.Down, 1)]
    [InlineData(3, Keys.Up, 2)]
    [InlineData(4, Keys.Down, 4)]   // letzte Zeile bleibt
    [InlineData(0, Keys.Up, 0)]     // erste Zeile bleibt
    [InlineData(2, Keys.Home, 0)]
    [InlineData(2, Keys.End, 4)]
    public void Ziel_Pfeile_Pos1_Ende(int von, Keys taste, int erwartet) =>
        Assert.Equal(erwartet, TaskList.Ziel(Oben(5), von, taste, 300));

    [Theory]
    [InlineData(0, 4)]    // 300 px = bis Zeile 4 (Oberkante 268)
    [InlineData(10, 14)]
    [InlineData(18, 19)]  // am Ende bleibt die letzte Zeile
    public void Ziel_BildAb_springt_eine_Sicht_weit(int von, int erwartet) =>
        Assert.Equal(erwartet, TaskList.Ziel(Oben(20), von, Keys.PageDown, 300));

    [Theory]
    [InlineData(19, 15)]
    [InlineData(5, 1)]
    [InlineData(2, 0)]
    [InlineData(0, 0)]
    public void Ziel_BildAuf_springt_eine_Sicht_zurueck(int von, int erwartet) =>
        Assert.Equal(erwartet, TaskList.Ziel(Oben(20), von, Keys.PageUp, 300));

    [Fact]
    public void Ziel_BildAb_bewegt_sich_auch_bei_sehr_kleiner_Sicht_mindestens_eine_Zeile()
    {
        Assert.Equal(3, TaskList.Ziel(Oben(5), 2, Keys.PageDown, 1));
        Assert.Equal(1, TaskList.Ziel(Oben(5), 2, Keys.PageUp, 1));
    }

    [Fact]
    public void Ziel_hohe_aufgeklappte_Zeile_wird_mit_Bild_ab_uebersprungen()
    {
        var tops = new float[] { 4, 70, 800, 866 };   // Zeile 1 ist 730 px hoch
        Assert.Equal(2, TaskList.Ziel(tops, 1, Keys.PageDown, 300));
    }

    [Theory]
    [InlineData(Keys.Down, 0)]
    [InlineData(Keys.Up, 0)]
    [InlineData(Keys.PageDown, 0)]
    [InlineData(Keys.Home, 0)]
    [InlineData(Keys.End, 4)]
    public void Ziel_ohne_bisherigen_Fokus_beginnt_oben_oder_Ende_unten(Keys taste, int erwartet) =>
        Assert.Equal(erwartet, TaskList.Ziel(Oben(5), -1, taste, 300));

    [Fact]
    public void Ziel_ohne_Zeilen_ist_minus_eins() => Assert.Equal(-1, TaskList.Ziel(new float[0], -1, Keys.Down, 300));

    [Fact]
    public void Ziel_andere_Taste_laesst_Fokus_stehen() => Assert.Equal(2, TaskList.Ziel(Oben(5), 2, Keys.A, 300));

    // ---- die Liste selbst (ohne Fenster): dieselben Aktionen wie bei der Maus
    static TaskItem Aufgabe(string id, string art = "auto")
    {
        var fund = new Finding("cleanup", id, "Titel " + id, "low", "Detail", "", new List<FixItem> { new("clean:temp", "clean:temp", false, "", false, "", true) }, 0) { Pick = "clean:temp", Ready = true };
        var t = new TaskItem { Kind = art, Key = id, Title = "Titel " + id };
        t.Members.Add(fund);
        return t;
    }

    static void Taste(TaskList l, Keys k) =>
        typeof(TaskList).GetMethod("OnKeyDown", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(l, new object[] { new KeyEventArgs(k) });

    static (TaskList Liste, TaskItem[] Aufgaben) Liste(int n, string art = "auto")
    {
        var a = Enumerable.Range(0, n).Select(i => Aufgabe("a" + i, art)).ToArray();
        var l = new TaskList { Width = 800, Height = 400 };
        l.SetRows(a.Cast<object>());
        return (l, a);
    }

    [Fact]
    public void Leertaste_hakt_die_fokussierte_Aufgabe_an_und_wieder_ab()
    {
        var (l, a) = Liste(3);
        int geaendert = 0; l.CheckedChanged += () => geaendert++;
        Taste(l, Keys.Down);                  // erste Zeile
        Taste(l, Keys.Down);                  // zweite Zeile
        Taste(l, Keys.Space);
        Assert.True(!a[0].Checked && a[1].Checked && !a[2].Checked, "nur die zweite Aufgabe ist angehakt");
        Taste(l, Keys.Space);
        Assert.False(a[1].Checked);
        Assert.Equal(2, geaendert);
    }

    [Fact]
    public void Enter_klappt_die_fokussierte_Aufgabe_auf_und_zu()
    {
        var (l, a) = Liste(2);
        Taste(l, Keys.Down); Taste(l, Keys.Enter);
        Assert.True(a[0].Expanded && !a[1].Expanded, "nur die erste ist aufgeklappt");
        Taste(l, Keys.Enter);
        Assert.False(a[0].Expanded);
    }

    [Fact]
    public void Gesperrte_Liste_hakt_nicht_an_klappt_aber_auf()
    {
        var (l, a) = Liste(1);
        l.Locked = true;
        Taste(l, Keys.Down); Taste(l, Keys.Space); Taste(l, Keys.Enter);
        Assert.False(a[0].Checked);
        Assert.True(a[0].Expanded);
    }

    [Fact]
    public void Nicht_ankreuzbare_Aufgabe_bleibt_bei_Leertaste_unveraendert()
    {
        var (l, a) = Liste(1, "manual");
        Taste(l, Keys.Down); Taste(l, Keys.Space);
        Assert.False(a[0].Checked);
    }

    [Fact]
    public void Abschnitt_ist_per_Tastatur_erreichbar_und_Leertaste_hakt_alle_an()
    {
        var a = new[] { Aufgabe("a0"), Aufgabe("a1") };
        var l = new TaskList { Width = 800, Height = 400 };
        l.SetRows(TaskList.Grouped(a, null, ""));   // Abschnitt, a0, a1
        Taste(l, Keys.Down);                        // der Abschnitt
        Taste(l, Keys.Space);
        Assert.True(a[0].Checked && a[1].Checked, "alle angehakt");
        Taste(l, Keys.Down); Taste(l, Keys.Space);  // erste Aufgabe wieder ab
        Assert.True(!a[0].Checked && a[1].Checked, "nur die zweite bleibt");
    }

    [Fact]
    public void Jede_Aufgabe_ist_mit_der_Tastatur_erreichbar()
    {
        var (l, a) = Liste(12);
        foreach (var t in a) { Taste(l, Keys.Down); Taste(l, Keys.Space); }
        Assert.All(a, t => Assert.True(t.Checked, "angehakt"));
    }

    [Fact]
    public void Bild_ab_und_Ende_scrollen_die_fokussierte_Zeile_ins_Bild()
    {
        var (l, _) = Liste(30);
        Taste(l, Keys.End);
        var scroll = (int)typeof(TaskList).GetField("scroll", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(l)!;
        Assert.True(scroll > 0, "Liste ist nach unten gescrollt");
    }
}
