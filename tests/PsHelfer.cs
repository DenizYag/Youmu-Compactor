// Hilfen für die Tests: Pfade, Zahlenformat und der Zugang zu den PowerShell-Skripten der Engine.
// Die Engine wird nie gestartet: Skripte werden nur vom Parser gelesen, und einzelne reine Funktionen
// aus der festen Liste PsFunktion.Erlaubt werden in einer leeren PowerShell-Sitzung definiert und aufgerufen.
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace YoumuCompactor.Tests;

static class Repo
{
    public static readonly string Wurzel = Ermittle();
    public static string EngineDir => Path.Combine(Wurzel, "engine");
    public static string Engine(string datei) => Path.Combine(EngineDir, datei);
    public static string[] EngineSkripte => Directory.GetFiles(EngineDir, "*.ps1").Select(Path.GetFileName).OrderBy(x => x).ToArray();

    /// Arbeitsordner für Testdateien: ...\Andere\_Temp\youmu-tests\arbeit (frisch je Aufruf).
    public static string NeuerTempOrdner()
    {
        var d = Path.Combine(Wurzel, "..", "_Temp", "youmu-tests", "arbeit", Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(d);
        return Path.GetFullPath(d);
    }

    // Der Pfad der Quelldatei ist beim Übersetzen eingebrannt, so findet der Test die Engine unabhängig vom Ausgabeordner.
    static string Ermittle([CallerFilePath] string quelle = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(quelle)!, ".."));
}

/// Zahlen und Zeiten deutsch wie bei den Nutzern, egal wie der Testrechner eingestellt ist.
static class Kultur
{
    [ModuleInitializer]
    internal static void Setzen()
    {
        var de = CultureInfo.GetCultureInfo("de-DE");
        CultureInfo.DefaultThreadCurrentCulture = de;
        CultureInfo.DefaultThreadCurrentUICulture = de;
        CultureInfo.CurrentCulture = de;
    }
}

static class PsLauf
{
    /// Startet powershell.exe 5.1 (wie die Engine) mit einem festen Skript; Eingaben nur über Umgebungsvariablen.
    public static string Ausfuehren(string skript, IDictionary<string, string> umgebung)
    {
        var psi = new ProcessStartInfo("powershell.exe",
            "-NoProfile -NonInteractive -ExecutionPolicy Bypass -OutputFormat Text -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes("$ProgressPreference = 'SilentlyContinue'\r\ntry {\r\n" + skript + "\r\n} catch { [Console]::Error.WriteLine($_.Exception.Message); exit 1 }")))
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var kv in umgebung) psi.Environment[kv.Key] = kv.Value;
        using var p = Process.Start(psi)!;
        var aus = p.StandardOutput.ReadToEndAsync(); var fehler = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(60000)) { try { p.Kill(true); } catch (InvalidOperationException) { } throw new TimeoutException("PowerShell antwortet nicht"); }
        if (p.ExitCode != 0) throw new InvalidOperationException("PowerShell-Fehler: " + fehler.Result.Trim());
        return aus.Result.Trim();
    }

    /// Macht aus einem Ausdruck eine Zeile reines ASCII-JSON (unabhängig von Codepage und BOM).
    public const string JsonAusgabe = @"
function Ausgabe($wert) {
    $j = ConvertTo-Json -InputObject $wert -Compress -Depth 4
    [regex]::Replace($j, '[^\x00-\x7F]', { param($m) '\u{0:x4}' -f [int][char]$m.Value })
}";
}

/// Liest Syntaxfehler mit dem PowerShell-Parser; führt nichts aus.
static class PsParser
{
    /// Dateiname -> Fehlermeldungen (leer = fehlerfrei).
    public static Dictionary<string, string[]> Pruefen(IEnumerable<string> dateien)
    {
        const string skript = PsLauf.JsonAusgabe + @"
$ergebnis = [ordered]@{}
foreach ($d in ($env:YC_DATEIEN -split '\|')) {
    $t = $null; $f = $null
    [void][System.Management.Automation.Language.Parser]::ParseFile($d, [ref]$t, [ref]$f)
    $ergebnis[$d] = @($f | ForEach-Object { 'Zeile ' + $_.Extent.StartLineNumber + ': ' + $_.Message })
}
Write-Output (Ausgabe $ergebnis)";
        var liste = dateien.ToList();
        var json = PsLauf.Ausfuehren(skript, new Dictionary<string, string> { ["YC_DATEIEN"] = string.Join("|", liste) });
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.EnumerateObject().ToDictionary(o => o.Name,
            o => o.Value.ValueKind == JsonValueKind.Array ? o.Value.EnumerateArray().Select(x => x.GetString()).ToArray() : new string[0]);
    }
}

/// Ruft eine einzelne reine Funktion aus einer Engine-Datei auf. Nur Namen aus Erlaubt; jede andere Funktion bricht ab.
/// Alle erlaubten Funktionen derselben Datei werden mit definiert (z. B. ruft Get-WingetReason Get-InstallerCodeText).
static class PsFunktion
{
    /// Feste Liste. Neue Funktionen (Pakete 02, 09 ...) nur hier eintragen, und nur wenn sie rein sind (kein Schreiben, kein Starten).
    public static readonly HashSet<string> Erlaubt = new(StringComparer.Ordinal)
    {
        "Get-WingetReason", "Get-InstallerCodeText", "Get-UninstallCodeText", "Split-CommandLine", "Get-ExeFromCmd",
        "ConvertFrom-Rot13", "Format-Bytes", "Format-Reason", "Test-SameText", "Get-FirstLine", "Format-Months",
        "Test-LoeschPfadErlaubt", "Test-SpielPfadUnsicher", "ConvertFrom-WingetTable", "Test-WingetId", "Get-HvciZustand", "Get-SfcText",
    };

    /// datei = Dateiname in engine\ (z. B. "common.ps1"); Argumente werden der Reihe nach übergeben (Zahl, Text, Wahrheitswert).
    /// Ergebnis = JSON-Wert der Ausgabe: Text, Zahl, Wahrheitswert, Liste oder Objekt (Hashtable). Eine Liste mit einem Element kommt als Einzelwert.
    // Eine Zeichen Typkennung (i Ganzzahl, d Kommazahl, b Wahrheitswert, s Text), dann Doppelpunkt, dann der Wert
    static string Kodiert(object a) => a switch
    {
        int or long or uint or short or byte => "i:" + Convert.ToInt64(a),
        double or float or decimal => "d:" + Convert.ToDouble(a).ToString("R", CultureInfo.InvariantCulture),
        bool b => "b:" + (b ? "true" : "false"),
        _ => "s:" + a,
    };

    public static JsonElement Aufrufen(string datei, string name, params object[] argumente)
    {
        if (!Erlaubt.Contains(name)) throw new InvalidOperationException($"Funktion {name} steht nicht in der Liste der erlaubten Test-Funktionen.");
        var pfad = Repo.Engine(datei);
        if (!File.Exists(pfad)) throw new FileNotFoundException("Engine-Datei fehlt", pfad);
        const string skript = PsLauf.JsonAusgabe + @"
$ErrorActionPreference = 'Stop'
[Threading.Thread]::CurrentThread.CurrentCulture = [Globalization.CultureInfo]::GetCultureInfo('de-DE')
$t = $null; $f = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile($env:YC_DATEI, [ref]$t, [ref]$f)
if ($f.Count -gt 0) { throw 'Syntaxfehler in der Datei' }
$erlaubt = @($env:YC_ERLAUBT -split ',')
$defs = @($ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $erlaubt -contains $n.Name }, $true))
if (-not ($defs | Where-Object { $_.Name -eq $env:YC_NAME })) { throw ('Funktion nicht in der Datei: ' + $env:YC_NAME) }
foreach ($d in $defs) { Invoke-Expression $d.Extent.Text }
$a = @()
for ($i = 0; $i -lt [int]$env:YC_N; $i++) {
    $v = [Environment]::GetEnvironmentVariable('YC_ARG_' + $i); $w = $v.Substring(2)
    switch ($v[0]) {
        'i' { $a += [int64]$w }
        'd' { $a += [double]::Parse($w, [Globalization.CultureInfo]::InvariantCulture) }
        'b' { $a += ($w -eq 'true') }
        default { $a += $w }
    }
}
$r = & $env:YC_NAME @a
Write-Output (Ausgabe $r)";
        var env = new Dictionary<string, string>
        {
            ["YC_DATEI"] = pfad, ["YC_NAME"] = name, ["YC_ERLAUBT"] = string.Join(",", Erlaubt),
            ["YC_N"] = argumente.Length.ToString(),
        };
        for (int i = 0; i < argumente.Length; i++) env["YC_ARG_" + i] = Kodiert(argumente[i]);
        var json = PsLauf.Ausfuehren(skript, env);
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }
}
