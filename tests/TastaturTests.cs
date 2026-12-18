// Tastaturbedienung der gezeichneten Steuerelemente: Knopf mit Enter/Leertaste, sicherer Standard in Dialogen, Navigation.
using System.Reflection;
using Xunit;

namespace YoumuCompactor.Tests;

public class TastaturTests
{
    const BindingFlags Alle = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    static void Taste(Control c, string ereignis, Keys k) =>
        typeof(Control).GetMethod(ereignis, Alle)!.Invoke(c, new object[] { new KeyEventArgs(k) });

    static void Druecken(Control c, Keys k) { Taste(c, "OnKeyDown", k); Taste(c, "OnKeyUp", k); }

    [Theory]
    [InlineData(Keys.Enter)]
    [InlineData(Keys.Space)]
    public void Knopf_loest_mit_Enter_und_Leertaste_einmal_aus(Keys k)
    {
        using var b = new NeonButton("Test");
        int n = 0; b.Click += (_, _) => n++;
        Druecken(b, k);
        Assert.True(n == 1, $"Click kam {n}x statt 1x");
    }

    [Fact]
    public void Knopf_ignoriert_Loslassen_ohne_vorheriges_Druecken()
    {
        // z. B. Enter hat einen Dialog geöffnet: das Loslassen darf im neuen Dialog nichts auslösen
        using var b = new NeonButton("Test");
        int n = 0; b.Click += (_, _) => n++;
        Taste(b, "OnKeyUp", Keys.Enter);
        Assert.True(n == 0, "Loslassen allein hat ausgelöst");
    }

    [Fact]
    public void Knopf_ist_Tab_Halt_mit_Rolle_Knopf_und_Namen()
    {
        using var b = new NeonButton("Weiter");
        Assert.True(b.TabStop, "kein Tab-Halt");
        Assert.True(b.AccessibleRole == AccessibleRole.PushButton, "Rolle fehlt");
        Assert.True(b.AccessibleName == "Weiter", "Name fehlt");
        b.Text = "Zurück";
        Assert.True(b.AccessibleName == "Zurück", "Name folgt dem Text nicht");
    }

    static Form Dialog(string ja, string nein)
    {
        var ctor = typeof(NeonDialog).GetConstructors(Alle).Single();
        return (Form)ctor.Invoke(new object[] { "Frage", "Text", ja, nein, Theme.Red, null });
    }

    [Fact]
    public void Dialog_mit_Auswahl_hat_Abbrechen_als_Standard_und_Enter_bricht_ab()
    {
        using var d = Dialog("Löschen", "Abbrechen");
        var fokus = Assert.IsType<NeonButton>(d.ActiveControl);
        Assert.True(fokus.Text == "Abbrechen", "Standard ist nicht Abbrechen: " + fokus.Text);
        Druecken(fokus, Keys.Enter);
        Assert.True(d.DialogResult == DialogResult.Cancel, "Enter hat bestätigt: " + d.DialogResult);
    }

    [Fact]
    public void Dialog_ohne_Auswahl_hat_den_einen_Knopf_als_Standard()
    {
        using var d = Dialog("OK", null);
        var fokus = Assert.IsType<NeonButton>(d.ActiveControl);
        Assert.True(fokus.Text == "OK", "Standard ist nicht OK: " + fokus.Text);
    }

    [Fact]
    public void Dialog_Tab_Reihenfolge_ist_links_Abbrechen_dann_Bestaetigung()
    {
        using var d = Dialog("Löschen", "Abbrechen");
        var knoepfe = Kinder(d).OfType<NeonButton>().OrderBy(b => b.TabIndex).Select(b => b.Text).ToList();
        Assert.True(knoepfe.SequenceEqual(new[] { "Abbrechen", "Löschen" }), "Reihenfolge: " + string.Join(", ", knoepfe));
    }

    static IEnumerable<Control> Kinder(Control c) => c.Controls.Cast<Control>().SelectMany(k => new[] { k }.Concat(Kinder(k)));

    [Fact]
    public void Navigation_Pfeile_wechseln_den_Fokus_und_Enter_oeffnet_den_Bereich()
    {
        using var nav = new NavBar();
        nav.Items.AddRange(new[] { new NavBar.Item("a", "", "Eins"), new NavBar.Item("b", "", "Zwei"), new NavBar.Item("c", "", "Drei") });
        nav.Selected = "a";
        string geoeffnet = null; nav.Navigate += k => geoeffnet = k;
        typeof(Control).GetMethod("OnGotFocus", Alle)!.Invoke(nav, new object[] { EventArgs.Empty });
        Taste(nav, "OnKeyDown", Keys.Down); Taste(nav, "OnKeyDown", Keys.Down); Taste(nav, "OnKeyDown", Keys.Down);   // ganz unten bleibt der Fokus stehen
        Druecken(nav, Keys.Enter);
        Assert.True(geoeffnet == "c", "geöffnet: " + geoeffnet);
        Druecken(nav, Keys.Home); Druecken(nav, Keys.Enter);
        Assert.True(geoeffnet == "a", "Pos1 öffnet: " + geoeffnet);
    }

    [Fact]
    public void Titelleiste_nennt_ihre_Knoepfe_fuer_Vorleseprogramme()
    {
        using var f = new Form();
        using var t = new TitleBar(f) { Width = 600 };
        var acc = t.AccessibilityObject;
        var namen = Enumerable.Range(0, acc.GetChildCount()).Select(i => acc.GetChild(i).Name).ToList();
        Assert.True(namen.Count == 4, "Anzahl: " + namen.Count);
        Assert.True(namen.Contains("Minimieren") && namen.Contains("Schließen"), "Namen: " + string.Join(", ", namen));
    }
}
