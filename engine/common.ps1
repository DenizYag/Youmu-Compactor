# Gemeinsame Hilfsfunktionen für Youmu Compactor (PowerShell 5.1)

if (-not $Sync) {
    $global:Sync = [hashtable]::Synchronized(@{
        State = 'idle'; Progress = 0; Step = ''
        Findings = [System.Collections.ArrayList]::new()
        Log = [System.Collections.ArrayList]::new()
        Data = @{}; System = @{}; FixResults = @{}; Report = $null
    })
}

$script:IsAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
$script:L = $env:LOCALAPPDATA
$script:A = $env:APPDATA

$script:Categories = [ordered]@{
    hardware    = 'Hardware'
    storage     = 'Speicher & Laufwerke'
    cleanup     = 'Datenmüll'
    performance = 'Leistung'
    startup     = 'Autostart & Dienste'
    security    = 'Sicherheit'
    network     = 'Netzwerk'
    software    = 'Programme & Treiber'
    stability   = 'Stabilität & Fehler'
    gaming      = 'Gaming'
    windows     = 'Windows-Einstellungen'
}
$script:Penalty = @{ ok = 0; info = 0; low = 2; medium = 6; high = 15; critical = 35 }

if (-not ('PcOpt.Fs' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace PcOpt {
public static class Native {
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern uint GetCompressedFileSizeW(string lpFileName, out uint lpFileSizeHigh);
}
public class BigFile { public string Path; public long Bytes; public DateTime Date; }
public class TreeResult {
    public Dictionary<string, long> Sizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
    public List<BigFile> Big = new List<BigFile>();
    public long Files; public long Bytes;
}
public class DupGroup { public long Bytes; public List<string> Paths = new List<string>(); }

public static class Fs {
    public static long Alloc(FileInfo f) {
        if ((f.Attributes & (FileAttributes.SparseFile | FileAttributes.Compressed)) != 0) {
            uint hi; uint lo = Native.GetCompressedFileSizeW(f.FullName, out hi);
            if (lo != uint.MaxValue) return ((long)hi << 32) + lo;
        }
        return f.Length;
    }
    static bool Skip(DirectoryInfo d) { return (d.Attributes & FileAttributes.ReparsePoint) != 0; }

    // [Bytes, Dateien] eines Ordners, ohne Verknüpfungen zu folgen
    public static long[] Stats(string path, int minAgeDays, string filter) {
        long bytes = 0, files = 0;
        if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return new long[] { 0, 0 };
        DateTime cut = DateTime.Now.AddDays(-minAgeDays);
        var stack = new Stack<string>(); stack.Push(path);
        while (stack.Count > 0) {
            var d = new DirectoryInfo(stack.Pop());
            try {
                foreach (var f in d.EnumerateFiles(filter ?? "*")) {
                    if (minAgeDays > 0 && f.LastWriteTime > cut) continue;
                    bytes += Alloc(f); files++;
                }
            } catch { }
            try { foreach (var s in d.EnumerateDirectories()) if (!Skip(s)) stack.Push(s.FullName); } catch { }
        }
        return new long[] { bytes, files };
    }

    // Ordnergrößen bis maxDepth unterhalb von root + Dateien über bigThreshold
    public static TreeResult Tree(string root, int maxDepth, long bigThreshold) {
        var r = new TreeResult();
        var stack = new Stack<string>(); stack.Push(root);
        string rootT = root.TrimEnd('\\');
        while (stack.Count > 0) {
            string dp = stack.Pop();
            var d = new DirectoryInfo(dp);
            long local = 0;
            try {
                foreach (var f in d.EnumerateFiles()) {
                    long sz = Alloc(f); local += sz; r.Files++;
                    if (sz >= bigThreshold) r.Big.Add(new BigFile { Path = f.FullName, Bytes = sz, Date = f.LastWriteTime });
                }
            } catch { }
            if (local > 0) {
                r.Bytes += local;
                string rel = dp.TrimEnd('\\').Length > rootT.Length ? dp.TrimEnd('\\').Substring(rootT.Length + 1) : "";
                string[] parts = rel.Length > 0 ? rel.Split('\\') : new string[0];
                string key = rootT;
                for (int i = 0; i < parts.Length && i < maxDepth; i++) {
                    key = key + "\\" + parts[i];
                    long v; r.Sizes.TryGetValue(key, out v); r.Sizes[key] = v + local;
                }
            }
            try { foreach (var s in d.EnumerateDirectories()) if (!Skip(s)) stack.Push(s.FullName); } catch { }
        }
        return r;
    }

    static string Sample(string path, long len) {
        using (var md5 = MD5.Create())
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16)) {
            var buf = new byte[1 << 20];
            long[] offs = len <= 3L * buf.Length ? new long[] { 0 } : new long[] { 0, len / 2, len - buf.Length };
            foreach (long o in offs) {
                fs.Seek(o, SeekOrigin.Begin);
                int n = fs.Read(buf, 0, buf.Length);
                md5.TransformBlock(buf, 0, n, null, 0);
            }
            md5.TransformFinalBlock(new byte[0], 0, 0);
            return BitConverter.ToString(md5.Hash);
        }
    }
    static string Full(string path) {
        using (var md5 = MD5.Create())
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 20))
            return BitConverter.ToString(md5.ComputeHash(fs));
    }

    static readonly HashSet<string> SkipExt = new HashSet<string>(new[] { ".dll", ".exe", ".sys", ".so", ".node", ".pyd", ".pak", ".asar", ".vpk", ".bundle", ".assets", ".resource", ".ress", ".uasset", ".ucas", ".utoc", ".paz", ".pad", ".big", ".bnk", ".wem", ".jar", ".lib", ".obj", ".pdb", ".msi", ".cab", ".vhdx", ".vmdk" }, StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> SkipDirs = new HashSet<string>(new[] { "node_modules", ".git", ".venv", "venv", "site-packages", "AppData", "Program Files", "Program Files (x86)", "Windows", "steamapps", "overwolf", "CurseForge", "WindowsApps", "Packages", ".gradle", ".nuget", ".m2" }, StringComparer.OrdinalIgnoreCase);

    // Doppelte Dateien: gleiche Größe -> Stichproben-Hash -> voller Hash (bis 2 GB)
    public static List<DupGroup> Duplicates(string[] roots, long minSize) {
        var bySize = new Dictionary<long, List<string>>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots) {
            if (!Directory.Exists(root)) continue;
            var stack = new Stack<string>(); stack.Push(root);
            while (stack.Count > 0) {
                var d = new DirectoryInfo(stack.Pop());
                try {
                    foreach (var f in d.EnumerateFiles()) {
                        if (f.Length < minSize) continue;
                        if (SkipExt.Contains(f.Extension)) continue;
                        if ((f.Attributes & FileAttributes.Offline) != 0 || ((int)f.Attributes & 0x400000) != 0) continue;
                        if (!seen.Add(f.FullName)) continue;
                        List<string> l; if (!bySize.TryGetValue(f.Length, out l)) { l = new List<string>(); bySize[f.Length] = l; }
                        l.Add(f.FullName);
                    }
                } catch { }
                try { foreach (var s in d.EnumerateDirectories()) if (!Skip(s) && !SkipDirs.Contains(s.Name)) stack.Push(s.FullName); } catch { }
            }
        }
        var result = new List<DupGroup>();
        foreach (var kv in bySize) {
            if (kv.Value.Count < 2) continue;
            var bySample = new Dictionary<string, List<string>>();
            foreach (var p in kv.Value) {
                try { string h = Sample(p, kv.Key); List<string> l; if (!bySample.TryGetValue(h, out l)) { l = new List<string>(); bySample[h] = l; } l.Add(p); } catch { }
            }
            foreach (var g in bySample.Values) {
                if (g.Count < 2) continue;
                if (kv.Key > (2L << 30)) { var dg = new DupGroup { Bytes = kv.Key }; dg.Paths.AddRange(g); result.Add(dg); continue; }
                var byFull = new Dictionary<string, List<string>>();
                foreach (var p in g) {
                    try { string h = Full(p); List<string> l; if (!byFull.TryGetValue(h, out l)) { l = new List<string>(); byFull[h] = l; } l.Add(p); } catch { }
                }
                foreach (var fg in byFull.Values) if (fg.Count > 1) { var dg = new DupGroup { Bytes = kv.Key }; dg.Paths.AddRange(fg); result.Add(dg); }
            }
        }
        return result;
    }
}
}
'@
}

# Ausgabe an die exe: Zeilen mit Präfix @P (Fortschritt) und @L (Protokoll)
function Send-EngineLine([string]$Line) {
    if ($Sync.Emit) { [Console]::Out.WriteLine(($Line -replace "[`r`n]+", ' ')); [Console]::Out.Flush() }
}

function Set-ScanProgress([int]$Pct, [string]$Step) {
    $Sync.Progress = $Pct; $Sync.Step = $Step
    Send-EngineLine "@P|$Pct|$Step"
}

function Write-PcLog([string]$Msg) {
    $line = '{0:HH:mm:ss}  {1}' -f (Get-Date), $Msg
    [void]$Sync.Log.Add($line)
    while ($Sync.Log.Count -gt 400) { $Sync.Log.RemoveAt(0) }
    Send-EngineLine "@L|$line"
}

function Format-Bytes([double]$B) {
    if ($B -ge 1TB) { return '{0:N2} TB' -f ($B / 1TB) }
    if ($B -ge 1GB) { return '{0:N1} GB' -f ($B / 1GB) }
    if ($B -ge 1MB) { return '{0:N0} MB' -f ($B / 1MB) }
    return '{0:N0} KB' -f ($B / 1KB)
}

function Add-Finding {
    param(
        [string]$Cat, [string]$Id, [string]$Title,
        [ValidateSet('ok', 'info', 'low', 'medium', 'high', 'critical')][string]$Sev = 'info',
        [string]$Detail = '', [string]$Rec = '', [object[]]$Fixes = @(), [int64]$Bytes = 0
    )
    [void]$Sync.Findings.Add([ordered]@{
        cat = $Cat; id = $Id; title = $Title; sev = $Sev; detail = $Detail; rec = $Rec
        fixes = @($Fixes | Where-Object { $_ }); bytes = $Bytes
    })
}

function New-Fix {
    param([string]$Id, [string]$Label, [switch]$Admin, [ValidateSet('low', 'medium', 'high')][string]$Risk = 'low', [switch]$Confirm, [string]$Note = '')
    if ($Admin -and -not $script:IsAdmin) { $Note = ($Note + ' Braucht Adminrechte (Tool als Admin starten).').Trim() }
    @{ id = $Id; label = $Label; admin = [bool]$Admin; risk = $Risk; confirm = [bool]$Confirm; note = $Note; available = (-not $Admin -or $script:IsAdmin) }
}

function Get-AllocatedSize([IO.FileInfo]$F) { [PcOpt.Fs]::Alloc($F) }

# Ordnergröße ohne Verknüpfungen zu folgen (schneller C#-Code)
function Get-DirStats {
    param([string]$Path, [int]$MinAgeDays = 0, [string]$Filter = '*')
    $r = [PcOpt.Fs]::Stats($Path, $MinAgeDays, $Filter)
    [pscustomobject]@{ Bytes = [int64]$r[0]; Files = [int64]$r[1] }
}

# Inhalt eines Ordners löschen (Ordner selbst bleibt), gesperrte Dateien werden übersprungen
function Remove-DirContents {
    param([string]$Path, [int]$MinAgeDays = 0, [string]$Filter = '*')
    $freed = [int64]0; $failed = 0
    if (-not $Path -or -not [IO.Directory]::Exists($Path)) { return [pscustomobject]@{ Freed = [int64]0; Failed = 0 } }
    $cut = (Get-Date).AddDays(-$MinAgeDays)
    $dirs = New-Object System.Collections.Generic.List[string]
    $stack = New-Object System.Collections.Generic.Stack[string]
    $stack.Push($Path)
    while ($stack.Count) {
        $d = $stack.Pop()
        try {
            $di = New-Object IO.DirectoryInfo $d
            foreach ($f in @($di.GetFiles($Filter))) {
                if ($MinAgeDays -gt 0 -and $f.LastWriteTime -gt $cut) { continue }
                try { $len = $f.Length; $f.Attributes = 'Normal'; $f.Delete(); $freed += $len } catch { $failed++ }
            }
            foreach ($s in @($di.GetDirectories())) {
                if ($s.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
                $stack.Push($s.FullName); $dirs.Add($s.FullName)
            }
        } catch { $failed++ }
    }
    for ($i = $dirs.Count - 1; $i -ge 0; $i--) {
        try {
            $e = [IO.Directory]::EnumerateFileSystemEntries($dirs[$i]).GetEnumerator()
            if (-not $e.MoveNext()) { [IO.Directory]::Delete($dirs[$i]) }
        } catch {}
    }
    [pscustomobject]@{ Freed = $freed; Failed = $failed }
}

# Pfade mit Platzhaltern auflösen (z. B. "...\User Data\*\Cache")
function Resolve-Paths([string[]]$Patterns) {
    $out = New-Object System.Collections.Generic.List[string]
    foreach ($p in $Patterns) {
        if (-not $p) { continue }
        if ($p -match '[\*\?]') {
            foreach ($i in @(Get-Item -Path $p -Force -ErrorAction SilentlyContinue)) { $out.Add($i.FullName) }
        } elseif (Test-Path -LiteralPath $p -ErrorAction SilentlyContinue) { $out.Add($p) }
    }
    return , $out.ToArray()
}

function Move-ToRecycleBin([string]$Path) {
    Add-Type -AssemblyName Microsoft.VisualBasic
    [Microsoft.VisualBasic.FileIO.FileSystem]::DeleteFile($Path, 'OnlyErrorDialogs', 'SendToRecycleBin')
}

function Get-RegValue([string]$Path, [string]$Name) {
    try { return (Get-ItemProperty -LiteralPath $Path -Name $Name -ErrorAction Stop).$Name } catch { return $null }
}

function Get-RecentEvents {
    param([string]$Log, [int]$Days, [object]$Ids = $null, [string]$Provider = $null, [int[]]$Level = $null, [int]$Max = 5000)
    $f = @{ LogName = $Log; StartTime = (Get-Date).AddDays(-$Days) }
    if ($Ids) { $f.Id = $Ids }
    if ($Provider) { $f.ProviderName = $Provider }
    if ($Level) { $f.Level = $Level }
    try { return @(Get-WinEvent -FilterHashtable $f -MaxEvents $Max -ErrorAction Stop) } catch { return @() }
}

function Get-Scores {
    $res = [ordered]@{}
    foreach ($k in $script:Categories.Keys) {
        $pen = 0; $n = @{ ok = 0; info = 0; low = 0; medium = 0; high = 0; critical = 0 }
        foreach ($f in $Sync.Findings) { if ($f.cat -eq $k -and -not $f.kept -and $f.kind -ne 'info') { $n[$f.sev]++ } }
        # Kleinigkeiten zählen pro Bereich höchstens 20 Punkte, damit viele Kleinkram-Funde die Note nicht verzerren
        $pen = [math]::Min(20, $n.low * $script:Penalty.low) + $n.medium * $script:Penalty.medium + $n.high * $script:Penalty.high + $n.critical * $script:Penalty.critical
        $res[$k] = [ordered]@{ name = $script:Categories[$k]; score = [math]::Max(0, 100 - $pen); counts = $n }
    }
    $avg = ($res.Values | ForEach-Object { $_.score } | Measure-Object -Average).Average
    $crit = @($Sync.Findings | Where-Object { $_.sev -eq 'critical' }).Count
    $overall = [math]::Max(0, [math]::Round($avg - 5 * $crit))
    [ordered]@{ overall = $overall; categories = $res }
}

function Invoke-NativeTimeout([string]$Exe, [string]$ArgLine, [int]$Seconds) {
    $out = [IO.Path]::GetTempFileName()
    try {
        $p = Start-Process -FilePath $Exe -ArgumentList $ArgLine -NoNewWindow -PassThru -RedirectStandardOutput $out
        if (-not $p.WaitForExit($Seconds * 1000)) {
            & taskkill.exe /T /F /PID $p.Id 2>$null | Out-Null
            Write-PcLog "$Exe nach $Seconds s abgebrochen"
            return $null
        }
        return [IO.File]::ReadAllText($out)
    } finally { Remove-Item $out -ErrorAction SilentlyContinue }
}
# Windows-Wartung blockiert (Neustart ausstehend / TrustedInstaller arbeitet) -> DISM & Update-Suche würden nur warten
function Test-ServicingBusy {
    (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending') -or
    (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired') -or
    [bool](Get-Process TiWorker -ErrorAction SilentlyContinue)
}