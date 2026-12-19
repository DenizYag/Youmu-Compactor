// Browser & Co. vor dem Aufräumen: richtige Zuordnung, Schließen, und »übersprungen« zählt nicht als erledigt.
using System.Diagnostics;
using System.Text.RegularExpressions;
using Xunit;

namespace YoumuCompactor.Tests;

public class LaufendeProgrammeTests
{
    static string Lies(string name) => File.ReadAllText(Repo.Engine(name));

    [Fact]
    public void Auftraege_werden_dem_richtigen_Programm_zugeordnet()
    {
        var n = LaufendeProgramme.Noetig(new[] { "clean:br-brave-cache", "clean:br-brave-sw", "clean:br-operagx-cache", "clean:br-opera-cache", "clean:temp-user", "clean:app-steam" });
        Assert.Equal(new[] { "brave", "opera" }, n.Select(p => p.Prozess).ToArray());
    }

    [Fact]
    public void Prozessnamen_stimmen_mit_der_Engine_ueberein()
    {
        var checks = Lies("checks.ps1");
        foreach (var p in LaufendeProgramme.Bekannt)
        {
            var key = p.Praefix["clean:".Length..].TrimEnd('-');
            var zeile = checks.Split('\n').First(z => key.StartsWith("br-") ? z.Contains($"key = '{key[3..]}'") || z.Contains($"id = '{key}-cache'") : z.Contains($"id = '{key}'"));
            Assert.Contains($"proc = '{p.Prozess}'", zeile);
        }
        foreach (Match m in Regex.Matches(checks, @"key = '(\w+)';\s+name ="))
            Assert.Contains(LaufendeProgramme.Bekannt, p => p.Praefix == $"clean:br-{m.Groups[1].Value}-");
    }

    [Fact]
    public void Fensterloser_Hintergrundprozess_wird_beendet()
    {
        // Eigene Kopie mit eindeutigem Namen, damit nie ein fremder Prozess getroffen wird
        var name = "youmutest" + Guid.NewGuid().ToString("N")[..8];
        var exe = Path.Combine(Path.GetTempPath(), name + ".exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), exe);
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, "-n 60 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false });
            Assert.True(LaufendeProgramme.Schliessen(name, 10000, 300));
            Assert.True(p!.WaitForExit(2000));
        }
        finally { foreach (var r in Process.GetProcessesByName(name)) { r.Kill(); r.WaitForExit(2000); } File.Delete(exe); }
    }

    [Theory]
    [InlineData(false, true)]    // Fenster lässt sich schließen
    [InlineData(true, false)]    // Fenster verweigert (z. B. Rückfrage): Programm bleibt laufen, nichts wird abgeschossen
    public void Programm_mit_Fenster_wird_nur_hoeflich_geschlossen(bool weigert, bool geschlossen)
    {
        var name = "youmutest" + Guid.NewGuid().ToString("N")[..8];
        var exe = Path.Combine(Path.GetTempPath(), name + ".exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), exe);
        try
        {
            var skript = "Add-Type -AssemblyName System.Windows.Forms; $f = New-Object Windows.Forms.Form; $f.Text = 'Youmu-Test'; "
                + (weigert ? "$f.add_FormClosing({ $_.Cancel = $true }); " : "") + "[Windows.Forms.Application]::Run($f)";
            using var p = Process.Start(new ProcessStartInfo(exe) { ArgumentList = { "-NoProfile", "-Command", skript }, CreateNoWindow = true, UseShellExecute = false });
            for (int i = 0; i < 100 && p!.MainWindowHandle == IntPtr.Zero; i++) { Thread.Sleep(100); p.Refresh(); }
            Assert.NotEqual(IntPtr.Zero, p!.MainWindowHandle);
            Assert.Equal(geschlossen, LaufendeProgramme.Schliessen(name, 4000, 1500));
            Assert.Equal(geschlossen, p.HasExited);
        }
        finally { foreach (var r in Process.GetProcessesByName(name)) { r.Kill(); r.WaitForExit(2000); } File.Delete(exe); }
    }

    [Fact]
    public void Nicht_laufendes_Programm_gilt_als_geschlossen() => Assert.True(LaufendeProgramme.Schliessen("youmu-gibt-es-nicht"));

    [Fact]
    public void Engine_meldet_laufendes_Programm_als_uebersprungen()
    {
        var f = Lies("fixes.ps1");
        Assert.Matches(@"\$run\.Count\) \{ \$Sync\.FixExtra\.skip = \$true; return", f);
        int setzt = f.IndexOf("if ($st -eq 'ok' -and $x.skip) { $st = 'skip'; $err = $msg }", StringComparison.Ordinal);
        Assert.True(setzt > 0 && setzt < f.IndexOf("$res = [ordered]@{ ok = ($st -in 'ok', 'reboot')", StringComparison.Ordinal));
    }
}
