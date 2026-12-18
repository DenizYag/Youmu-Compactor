// Schutz vor dem Löschen ganzer Ordner (fixes.ps1): die reine Prüfung Test-LoeschPfadErlaubt wird über den Helfer
// aufgerufen, ohne dass etwas gelöscht oder die Engine gestartet wird. Dazu Textprüfungen am Skript.
using System.Text.RegularExpressions;
using Xunit;

namespace YoumuCompactor.Tests;

public class LoeschSchutzTests
{
    static bool Erlaubt(string pfad) => PsFunktion.Aufrufen("fixes.ps1", "Test-LoeschPfadErlaubt", pfad).GetBoolean();
    static bool Unsicher(string pfad) => PsFunktion.Aufrufen("fixes.ps1", "Test-SpielPfadUnsicher", pfad).GetBoolean();

    static string Windows => Environment.GetEnvironmentVariable("windir")!.TrimEnd('\\');
    static string Programme => Environment.GetEnvironmentVariable("ProgramFiles")!.TrimEnd('\\');
    static string Profil => Environment.GetEnvironmentVariable("USERPROFILE")!.TrimEnd('\\');

    // ---- erlaubt
    [Theory]
    [InlineData(@"D:\Spiele\Eigenes Spiel")]
    [InlineData(@"D:\SteamLibrary\steamapps\common\Spiel")]
    [InlineData(@"D:\SteamLibrary\steamapps\downloading\12345")]
    [InlineData(@"D:\Spiele\Spiel\")]                 // Schlusszeichen stört nicht
    [InlineData(@"\\server\freigabe\Ordner\Unter")]
    [InlineData(@"D:\Fortnite")]                      // eine Ebene unter der Wurzel
    [InlineData(@"D:\Spiele")]
    [InlineData(@"\\server\freigabe\Ordner")]
    [InlineData(@"D:\Spiele\100% Orange Juice")]      // % ist harmlos, der Pfad geht über eine Umgebungsvariable
    [InlineData(@"D:\Spiele\%TEMP%\Spiel")]
    public void Normale_Ordner_sind_erlaubt(string pfad) => Assert.True(Erlaubt(pfad), pfad);

    [Fact]
    public void Unterordner_von_Programmen_und_Benutzer_sind_erlaubt()
    {
        Assert.True(Erlaubt(Programme + @"\Steam\steamapps\common\Spiel"));
        Assert.True(Erlaubt(Profil + @"\Downloads\Alt"));
    }

    // ---- verboten
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(@"C:\")]
    [InlineData(@"D:")]
    [InlineData(@"\\server\freigabe")]                 // Freigabewurzel
    [InlineData(@"Spiele\Spiel")]                      // relativ
    [InlineData(@"C:Spiele\Spiel")]                    // laufwerksrelativ
    [InlineData(@"\\?\C:\Spiele\Spiel")]               // Sonderschreibweise
    [InlineData(@"D:\Spiele\Spiel""x")]                // Anführungszeichen im Namen
    [InlineData(@"C:\Users")]
    [InlineData(@"D:\Windows")]                       // Systemordner-Namen auch auf anderen Laufwerken
    [InlineData(@"D:\Program Files (x86)")]
    [InlineData(@"D:\$Recycle.Bin")]
    [InlineData(@"C:\Users\Anderer")]                  // fremdes Benutzerprofil
    [InlineData(@"\\localhost\C$\Windows")]             // eigener PC über das Netz
    [InlineData(@"\\127.0.0.1\daten\Ordner")]
    [InlineData(@"\\server\C$\Users")]                 // Verwaltungsfreigabe
    [InlineData(@"C:\Users\Name\Documents")]
    [InlineData(@"C:\Users\Name\AppData\Local")]
    [InlineData(@"C:\Boot")]
    [InlineData(@"C:\Recovery")]
    [InlineData(@"C:\ProgramData\Microsoft\Windows")]
    [InlineData(@"C:\Program Files\Common Files")]
    [InlineData(@"D:\Spiele\..\..")]                   // läuft nach oben aus
    public void Gefaehrliche_Pfade_sind_verboten(string pfad) => Assert.False(Erlaubt(pfad), pfad);

    [Fact]
    public void Windows_Programme_und_Benutzerordner_selbst_sind_verboten()
    {
        Assert.False(Erlaubt(Windows));
        Assert.False(Erlaubt(Windows + @"\System32"));
        Assert.False(Erlaubt(Windows + @"\Temp\x"));
        Assert.False(Erlaubt(Programme));
        Assert.False(Erlaubt(Profil));
        Assert.False(Erlaubt(Profil + @"\"));
        Assert.False(Erlaubt(@"C:\ProgramData"));
    }

    [Fact]
    public void Verkleidung_ueber_Punkte_und_Gross_Klein_hilft_nicht()
    {
        Assert.False(Erlaubt(Windows.ToUpperInvariant()));
        Assert.False(Erlaubt(@"D:\Spiele\..\..\" + Path.GetFileName(Windows)));
        Assert.False(Erlaubt(Programme + @"\Steam\..\.."));
    }

    [Fact]
    public void Eigene_Ordner_des_Nutzers_sind_auch_umgezogen_geschuetzt_ihr_Inhalt_nicht()
    {
        var dokumente = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        Assert.False(Erlaubt(dokumente));
        Assert.True(Erlaubt(Path.Combine(dokumente, "Archiv 2019")));
    }

    // ---- Spielordner-Prüfung (Remove-Game, auch für das Ziel einer Verknüpfung)
    [Theory]
    [InlineData(@"C:\Windows", true)]
    [InlineData(@"C:\Program Files\Steam", true)]
    [InlineData(@"C:\Program Files (x86)", true)]
    [InlineData(@"C:\Users\Name", true)]
    [InlineData(@"D:\", true)]
    [InlineData(@"D:\Spiele\Eigenes Spiel", false)]
    public void Spielpfad_unsicher_erkennt_Systemordner(string pfad, bool erwartet) => Assert.Equal(erwartet, Unsicher(pfad));

    // ---- Skript
    static string Skript() => File.ReadAllText(Repo.Engine("fixes.ps1"));

    [Fact]
    public void Nur_ein_Helfer_ruft_rd_auf()
    {
        var code = string.Join("\n", Skript().Split('\n').Where(z => !z.TrimStart().StartsWith("#")));
        Assert.Single(Regex.Matches(code, @"rd /s /q"));
        Assert.Contains("cmd /d /c 'rd /s /q \"%PCOPT_RD%\"'", code);
    }

    [Fact]
    public void Fix_Id_wird_nicht_in_Programmtext_eingebaut()
    {
        var code = Skript();
        Assert.DoesNotContain("[scriptblock]::Create", code);
        Assert.Contains("Invoke-Fix $Sync.FixId", code);
    }

    [Fact]
    public void Fixes_Skript_hat_keine_Syntaxfehler() => Assert.Empty(PsParser.Pruefen(new[] { Repo.Engine("fixes.ps1") }).Single().Value);

    [Fact]
    public void Kein_festes_Laufwerk_C_beim_freien_Platz() => Assert.DoesNotContain("-DriveLetter C", Skript());
}
