// Aufgabenliste: TaskItem (Wahl, Zustand), TaskList.Grouped (Abschnitte), Doppel-Erkennung, Zeilen des Systemberichts.
using Xunit;

namespace YoumuCompactor.Tests;

public class AufgabenTests
{
    static FixItem Fix(string id, bool verfuegbar = true) => new(id, id, false, "", false, "", verfuegbar);

    static Finding Fund(string id, string kat = "cleanup", string pick = "clean:temp", bool bereit = true, long bytes = 0, string icon = "", params FixItem[] fixes) =>
        new(kat, id, "Titel " + id, "low", "Detail " + id, "", fixes.Length > 0 ? fixes.ToList() : new List<FixItem> { Fix(pick) }, bytes) { Pick = pick, Ready = bereit, Icon = icon };

    static TaskItem Aufgabe(string kind, params Finding[] funde)
    {
        var t = new TaskItem { Kind = kind, Key = string.Join("+", funde.Select(f => f.Id)) };
        t.Members.AddRange(funde);
        return t;
    }

    // ---- TaskItem
    [Fact]
    public void Cat_kommt_vom_ersten_Fund_und_ist_ohne_Funde_leer()
    {
        Assert.Equal("storage", Aufgabe("auto", Fund("a", "storage")).Cat);
        Assert.Equal("", new TaskItem().Cat);
    }

    [Theory]
    [InlineData("auto", true, true)]
    [InlineData("plan", true, true)]
    [InlineData("ask", true, true)]
    [InlineData("manual", true, false)]
    [InlineData("report", true, false)]
    [InlineData("auto", false, false)]   // ohne Adminrechte nicht ausführbar
    public void Checkable_nur_fuer_ausfuehrbare_Aufgaben(string art, bool bereit, bool erwartet) =>
        Assert.Equal(erwartet, Aufgabe(art, Fund("a", bereit: bereit)).Checkable);

    [Fact]
    public void WillRun_braucht_Haken_und_mindestens_einen_aktiven_Fund()
    {
        var t = Aufgabe("auto", Fund("a"));
        Assert.False(t.WillRun);
        t.Checked = true;
        Assert.True(t.WillRun);
        t.Off.Add("a");
        Assert.False(t.WillRun);
    }

    [Fact]
    public void Abgewaehlte_Unterpunkte_fallen_aus_Active_und_FixIds()
    {
        var t = Aufgabe("auto", Fund("a", pick: "clean:a"), Fund("b", pick: "clean:b"), Fund("c", pick: "clean:b"));
        t.Off.Add("a");
        Assert.Equal(new[] { "b", "c" }, t.Active.Select(m => m.Id).ToArray());
        Assert.Equal(new[] { "clean:b" }, t.FixIds.ToArray());   // gleiche Fix-Id nur einmal
    }

    [Fact]
    public void PickOf_nimmt_die_Wahl_des_Nutzers_nur_wenn_sie_verfuegbar_ist()
    {
        var f = Fund("a", pick: "uninstall:x", fixes: new[] { Fix("uninstall:x"), Fix("move-folder:x"), Fix("nicht-da", false) });
        var t = Aufgabe("ask", f);
        Assert.Equal("uninstall:x", t.PickOf(f));
        t.Choice["a"] = "move-folder:x"; Assert.Equal("move-folder:x", t.PickOf(f));
        t.Choice["a"] = "nicht-da"; Assert.Equal("uninstall:x", t.PickOf(f));
        t.Choice["a"] = "gibt-es-nicht"; Assert.Equal("uninstall:x", t.PickOf(f));
    }

    [Fact]
    public void Options_zeigen_nur_verfuegbare_echte_Aktionen_ohne_Doppelte()
    {
        var f = Fund("a", pick: "uninstall:x", fixes: new[] { Fix("uninstall:x"), Fix("uninstall:x"), Fix("open:ordner"), Fix("run:tool"), Fix("start-app:x"), Fix("move-folder:x"), Fix("weg", false) });
        Assert.Equal(new[] { "uninstall:x", "move-folder:x" }, Aufgabe("ask", f).Options.Select(x => x.Id).ToArray());
        Assert.Empty(Aufgabe("manual", f).Options);
        Assert.Empty(Aufgabe("ask", f, Fund("b")).Options);   // Bündel: keine Auswahl
    }

    [Fact]
    public void OpenFix_findet_oeffnen_Aktionen()
    {
        var t = Aufgabe("manual", Fund("a", pick: "", fixes: new[] { Fix("run:tool", false), Fix("open:ordner") }));
        Assert.Equal("open:ordner", t.OpenFix.Id);
    }

    [Fact]
    public void NeedsAdmin_wenn_Aktion_da_ist_aber_noch_nicht_bereit()
    {
        Assert.True(Aufgabe("auto", Fund("a", bereit: false)).NeedsAdmin);
        Assert.False(Aufgabe("auto", Fund("a", bereit: true)).NeedsAdmin);
        Assert.False(Aufgabe("manual", Fund("a", bereit: false)).NeedsAdmin);
    }

    [Fact]
    public void ActiveBytes_summiert_bei_Buendeln_nur_aktive_Funde()
    {
        var a = Fund("a", bytes: 100); var b = Fund("b", bytes: 50);
        var einzeln = Aufgabe("auto", a); einzeln.Bytes = 70;
        Assert.Equal(70, einzeln.ActiveBytes);
        var buendel = Aufgabe("auto", a, b); buendel.Bytes = 999;
        Assert.Equal(150, buendel.ActiveBytes);
        buendel.Off.Add("a");
        Assert.Equal(50, buendel.ActiveBytes);
    }

    [Fact]
    public void Tech_fuegt_Details_zusammen_und_beschriftet_Buendel()
    {
        Assert.Equal("Detail a", Aufgabe("auto", Fund("a")).Tech);
        var buendel = Aufgabe("auto", Fund("a"), Fund("b")).Tech;
        Assert.Contains("■ Titel a\nDetail a", buendel);
        Assert.Contains("■ Titel b\nDetail b", buendel);
    }

    [Fact]
    public void IconPath_nimmt_das_erste_nichtleere_Symbol() => Assert.Equal("c:\\x.exe", Aufgabe("auto", Fund("a"), Fund("b", icon: " "), Fund("c", icon: "c:\\x.exe")).IconPath);

    // ---- Grouped
    static string[] Schluessel(IEnumerable<object> zeilen) => zeilen.OfType<TaskList.Section>().Select(s => s.Key).ToArray();

    [Fact]
    public void Grouped_ordnet_Bereiche_nach_Wichtigkeit_und_unbekannte_ans_Ende()
    {
        var aufgaben = new[] { Aufgabe("auto", Fund("w", "windows")), Aufgabe("auto", Fund("x", "zzz")), Aufgabe("auto", Fund("c", "cleanup")), Aufgabe("auto", Fund("s", "storage")), Aufgabe("auto", Fund("a", "aaa")) };
        Assert.Equal(new[] { "cat:cleanup", "cat:storage", "cat:windows", "cat:aaa", "cat:zzz" }, Schluessel(TaskList.Grouped(aufgaben, null, "")));
    }

    [Fact]
    public void Grouped_stellt_die_Aufgaben_hinter_ihre_Ueberschrift()
    {
        var a1 = Aufgabe("auto", Fund("a1", "cleanup")); var a2 = Aufgabe("manual", Fund("a2", "cleanup")); var s1 = Aufgabe("auto", Fund("s1", "storage"));
        var zeilen = TaskList.Grouped(new[] { s1, a1, a2 }, null, "");
        Assert.Equal(5, zeilen.Count);
        Assert.IsType<TaskList.Section>(zeilen[0]); Assert.Same(a1, zeilen[1]); Assert.Same(a2, zeilen[2]);
        Assert.IsType<TaskList.Section>(zeilen[3]); Assert.Same(s1, zeilen[4]);
    }

    [Fact]
    public void Grouped_haengt_Bericht_Behalten_und_Neustart_an_feste_Abschnitte()
    {
        var aufgaben = new[] { Aufgabe("kept", Fund("k")), Aufgabe("report", Fund("r")), Aufgabe("pending", Fund("p")), Aufgabe("auto", Fund("a")) };
        Assert.Equal(new[] { "cat:cleanup", "kind:pending", "kind:report", "kind:kept" }, Schluessel(TaskList.Grouped(aufgaben, null, "")));
    }

    [Fact]
    public void Grouped_ohne_Aufgaben_bleibt_leer() => Assert.Empty(TaskList.Grouped(new List<TaskItem>(), null, ""));

    [Fact]
    public void Grouped_zaehlt_die_Arten_im_Untertitel()
    {
        var aufgaben = new[] { Aufgabe("auto", Fund("a")), Aufgabe("auto", Fund("b")), Aufgabe("manual", Fund("c")), Aufgabe("ask", Fund("d")) };
        var sec = TaskList.Grouped(aufgaben, null, "").OfType<TaskList.Section>().Single();
        Assert.Equal("2 automatisch  ·  1 deine Entscheidung  ·  1 selbst erledigen", sec.Sub);
    }

    [Theory]
    [InlineData("storage", "auto", "Plan: 3 Ordner", true)]   // Speicher zeigt den Plan immer
    [InlineData("cleanup", "plan", "Plan: 3 Ordner", true)]   // jeder Bereich mit Umräum-Aufgabe auch
    [InlineData("cleanup", "auto", "Plan: 3 Ordner", false)]
    [InlineData("storage", "auto", "  ", false)]              // ohne Plantext nichts anhängen
    public void Grouped_haengt_den_Plantext_nur_an_wo_er_passt(string kat, string art, string plan, bool erwartet)
    {
        var sec = TaskList.Grouped(new[] { Aufgabe(art, Fund("a", kat)) }, null, plan).OfType<TaskList.Section>().Single();
        Assert.Equal(erwartet, sec.Sub.Contains(plan.Trim()) && plan.Trim().Length > 0);
    }

    [Theory]
    [InlineData("Aufräumen", "cleanup", "AUFRÄUMEN")]
    [InlineData(null, "cleanup", "CLEANUP")]
    [InlineData("  ", "cleanup", "CLEANUP")]
    [InlineData(null, "", "SONSTIGES")]
    public void Grouped_Ueberschrift_nutzt_den_Bereichsnamen_oder_den_Schluessel(string name, string kat, string erwartet)
    {
        var sec = TaskList.Grouped(new[] { Aufgabe("auto", Fund("a", kat)) }, _ => name, "").OfType<TaskList.Section>().Single();
        Assert.Equal(erwartet, sec.Title);
    }

    // ---- Doppel-Erkennung
    [Theory]
    [InlineData("Hallo Welt.", "hallo   welt", true)]
    [InlineData("Alles gut!", "alles gut…", true)]
    [InlineData("Platz schaffen", "Das hier schafft: Platz schaffen und mehr", true)]   // einer steckt im anderen
    [InlineData("Platz", "Zeit", false)]
    [InlineData("", "Text", false)]
    [InlineData(null, "Text", false)]
    [InlineData(null, null, false)]
    public void Dup_erkennt_gleiche_und_enthaltene_Texte(string a, string b, bool erwartet)
    {
        Assert.Equal(erwartet, TaskList.Dup(a, b));
        Assert.Equal(erwartet, TaskList.Dup(b, a));
    }

    // ---- Bericht »Dein System«
    [Fact]
    public void ReportRows_liest_Wert_Bewertung_und_Tipp()
    {
        var t = new TaskItem { Todo = "CPU|Ryzen 5|optimal\nRAM | 8 GB | schlecht | zu wenig ¶ aufrüsten\nkaputt\nGPU|x|gut|" };
        var z = TaskList.ReportRows(t);
        Assert.Equal(3, z.Count);   // die Zeile ohne drei Teile fällt weg
        Assert.Equal(("CPU", "Ryzen 5", "optimal", ""), z[0]);
        Assert.Equal(("RAM", "8 GB", "schlecht", "zu wenig\naufrüsten"), z[1]);
        Assert.Equal("gut", z[2].R);
    }

    [Fact]
    public void ReportRows_ohne_Text_gibt_leere_Liste() => Assert.Empty(TaskList.ReportRows(new TaskItem { Todo = null }));

    [Fact]
    public void RateColor_ordnet_Bewertungen_Farben_zu()
    {
        Assert.Equal(Theme.Lime, TaskList.RateColor("optimal"));
        Assert.Equal(Theme.Cyan, TaskList.RateColor("gut"));
        Assert.Equal(Theme.Amber, TaskList.RateColor("optimierbar"));
        Assert.Equal(Theme.Red, TaskList.RateColor("schlecht"));
        Assert.Equal(Theme.Mute, TaskList.RateColor("?"));
    }
}
