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
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

namespace PcOpt {
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
public struct FindData {
    public uint Attr; public long Created; public long Accessed; public long Written;
    public uint SizeHigh; public uint SizeLow; public uint R0; public uint R1;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string Alt;
}
public static class Native {
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern uint GetCompressedFileSizeW(string lpFileName, out uint lpFileSizeHigh);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr FindFirstFileExW(string name, int level, out FindData data, int op, IntPtr filter, int flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool FindNextFileW(IntPtr h, out FindData data);
    [DllImport("kernel32.dll")]
    public static extern bool FindClose(IntPtr h);
}
public class BigFile { public string Path; public long Bytes; public DateTime Date; }
public class TreeResult {
    public Dictionary<string, long> Sizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
    public List<BigFile> Big = new List<BigFile>();
    public long Files; public long Bytes;
}
public class DupGroup { public long Bytes; public List<string> Paths = new List<string>(); }

public static class Net {
    // Mehrere Ziele gleichzeitig anpingen; je Ziel Liste der Antwortzeiten (ms), verlorene Pakete fehlen
    public static List<long>[] PingMany(string[] hosts, int count, int intervalMs, int timeoutMs) {
        var res = new List<long>[hosts.Length];
        var th = new Thread[hosts.Length];
        for (int i = 0; i < hosts.Length; i++) {
            int k = i; res[k] = new List<long>();
            th[k] = new Thread(delegate() {
                using (var p = new System.Net.NetworkInformation.Ping()) {
                    for (int n = 0; n < count; n++) {
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        try { var r = p.Send(hosts[k], timeoutMs); if (r.Status == System.Net.NetworkInformation.IPStatus.Success) res[k].Add(r.RoundtripTime); } catch { }
                        int rest = intervalMs - (int)sw.ElapsedMilliseconds; if (rest > 0 && n < count - 1) Thread.Sleep(rest);
                    }
                }
            });
            th[k].IsBackground = true; th[k].Start();
        }
        foreach (var t in th) t.Join();
        return res;
    }
}

public static class Fs {
    const uint ATTR_DIR = 0x10, ATTR_REPARSE = 0x400, ATTR_SPARSE = 0x200, ATTR_COMPRESSED = 0x800;

    static long AllocRaw(string full, ref FindData fd) {
        long len = ((long)fd.SizeHigh << 32) + fd.SizeLow;
        if ((fd.Attr & (ATTR_SPARSE | ATTR_COMPRESSED)) != 0) {
            uint hi; uint lo = Native.GetCompressedFileSizeW(full, out hi);
            if (lo != uint.MaxValue) return ((long)hi << 32) + lo;
        }
        return len;
    }
    static bool Skip(DirectoryInfo d) { return (d.Attributes & FileAttributes.ReparsePoint) != 0; }

    // Schneller Ordner-Durchlauf (FindFirstFileEx, Basic-Info, Large-Fetch); Verknüpfungen werden nicht verfolgt
    public delegate void FileFn(string dir, ref FindData fd);
    static void ListDir(string dir, FileFn onFile, List<string> subdirs) {
        string d = dir.EndsWith("\\") ? dir : dir + "\\";
        string q = d.StartsWith("\\\\") ? d + "*" : "\\\\?\\" + d + "*";
        FindData fd;
        IntPtr h = Native.FindFirstFileExW(q, 1, out fd, 0, IntPtr.Zero, 2);
        if (h == new IntPtr(-1)) return;
        try {
            do {
                if ((fd.Attr & ATTR_DIR) != 0) {
                    if (fd.Name == "." || fd.Name == ".." || (fd.Attr & ATTR_REPARSE) != 0) continue;
                    if (subdirs != null) subdirs.Add(d + fd.Name);
                } else if (onFile != null) onFile(d, ref fd);
            } while (Native.FindNextFileW(h, out fd));
        } finally { Native.FindClose(h); }
    }
    static DateTime FileTime(long ft) { try { return DateTime.FromFileTime(ft); } catch { return DateTime.MinValue; } }
    static Regex Wild(string filter) {
        if (string.IsNullOrEmpty(filter) || filter == "*" || filter == "*.*") return null;
        return new Regex("^" + Regex.Escape(filter).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase);
    }

    // [Bytes, Dateien] eines Ordners, ohne Verknüpfungen zu folgen
    public static long[] Stats(string path, int minAgeDays, string filter) {
        long bytes = 0, files = 0;
        if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return new long[] { 0, 0 };
        long cut = DateTime.Now.AddDays(-minAgeDays).ToFileTime();
        Regex rx = Wild(filter);
        var stack = new Stack<string>(); stack.Push(path);
        var subs = new List<string>();
        while (stack.Count > 0) {
            subs.Clear();
            ListDir(stack.Pop(), delegate(string dir, ref FindData fd) {
                if (minAgeDays > 0 && fd.Written > cut) return;
                if (rx != null && !rx.IsMatch(fd.Name)) return;
                bytes += AllocRaw(dir + fd.Name, ref fd); files++;
            }, subs);
            foreach (var s in subs) stack.Push(s);
        }
        return new long[] { bytes, files };
    }

    struct Work { public int Root; public string Path; }

    // Ordnergrößen bis maxDepth unterhalb mehrerer Wurzeln + Dateien über bigThreshold, mehrere Threads
    public static TreeResult[] TreeMany(string[] roots, int maxDepth, long bigThreshold, int threads) {
        int n = roots.Length;
        var rootsT = new string[n];
        for (int i = 0; i < n; i++) rootsT[i] = roots[i].TrimEnd('\\');
        var queue = new ConcurrentStack<Work>();
        int pending = n;
        for (int i = 0; i < n; i++) queue.Push(new Work { Root = i, Path = roots[i] });
        if (threads < 1) threads = 1;
        var locals = new TreeResult[threads][];
        var workers = new Thread[threads];
        for (int t = 0; t < threads; t++) {
            var mine = new TreeResult[n];
            for (int i = 0; i < n; i++) mine[i] = new TreeResult();
            locals[t] = mine;
            workers[t] = new Thread(delegate() {
                var subs = new List<string>();
                var spin = new SpinWait();
                while (true) {
                    Work w;
                    if (!queue.TryPop(out w)) {
                        if (Volatile.Read(ref pending) == 0) return;
                        spin.SpinOnce(); continue;
                    }
                    spin.Reset();
                    try {
                    var r = mine[w.Root];
                    long local = 0;
                    subs.Clear();
                    ListDir(w.Path, delegate(string dir, ref FindData fd) {
                        string full = dir + fd.Name;
                        long sz = AllocRaw(full, ref fd); local += sz; r.Files++;
                        if (sz >= bigThreshold) r.Big.Add(new BigFile { Path = full, Bytes = sz, Date = FileTime(fd.Written) });
                    }, subs);
                    if (local > 0) {
                        r.Bytes += local;
                        string rootT = rootsT[w.Root];
                        string dp = w.Path.TrimEnd('\\');
                        string rel = dp.Length > rootT.Length ? dp.Substring(rootT.Length + 1) : "";
                        string[] parts = rel.Length > 0 ? rel.Split('\\') : new string[0];
                        string key = rootT;
                        for (int i = 0; i < parts.Length && i < maxDepth; i++) {
                            key = key + "\\" + parts[i];
                            long v; r.Sizes.TryGetValue(key, out v); r.Sizes[key] = v + local;
                        }
                    }
                    foreach (var s in subs) { Interlocked.Increment(ref pending); queue.Push(new Work { Root = w.Root, Path = s }); }
                    } catch { }
                    finally { Interlocked.Decrement(ref pending); }
                }
            });
            workers[t].IsBackground = true;
            workers[t].Start();
        }
        foreach (var th in workers) th.Join();
        var res = new TreeResult[n];
        for (int i = 0; i < n; i++) {
            var m = new TreeResult();
            for (int t = 0; t < threads; t++) {
                var r = locals[t][i];
                m.Files += r.Files; m.Bytes += r.Bytes; m.Big.AddRange(r.Big);
                foreach (var kv in r.Sizes) { long v; m.Sizes.TryGetValue(kv.Key, out v); m.Sizes[kv.Key] = v + kv.Value; }
            }
            res[i] = m;
        }
        return res;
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
    Send-StepNote $Step
}

# Zwischenstand des laufenden Schritts: @P|i|text (i = $Sync.CurStep; außerhalb eines Schritts nichts senden)
function Send-StepNote([string]$Text) {
    $i = $Sync.CurStep
    if ($null -eq $i -or [int]$i -lt 0 -or -not $Text) { return }
    $t = ($Text -replace '\|', '/' -replace "[`r`n]+", ' ').Trim()
    if ($t.Length -gt 120) { $t = $t.Substring(0, 117) + '…' }
    Send-EngineLine "@P|$i|$t"
}

# Kurzer Grund für @E (≤ 120 Zeichen, ohne |)
function Format-Reason([string]$Text) {
    $t = (("$Text" -split "`n")[0] -replace '\|', '/' -replace '\s+', ' ').Trim()
    if ($t.Length -gt 600) { $t = $t.Substring(0, 600) }   # die App bricht Gründe vollständig um – hier nur gegen Ausreißer begrenzen
    $t
}

# Suchlink für Hersteller-Updates – nur Programmname und Version, keine persönlichen Daten
function Get-UpdateSearchUrl([string]$Name, [string]$Version) {
    'https://www.bing.com/search?q=' + [Uri]::EscapeDataString(("$Name $Version update download" -replace '\s+', ' ').Trim())
}

# Fix-Ids, die erst nach einem Neustart wirken, in pending.json vermerken (boot = letzter Systemstart)
function Add-PendingReboot([string[]]$Ids) {
    if (-not $Ids -or -not $Sync.Root) { return }
    $f = Join-Path $Sync.Root 'pending.json'
    $boot = try { (Get-CimInstance Win32_OperatingSystem -Property LastBootUpTime -OperationTimeoutSec 10 -ErrorAction Stop).LastBootUpTime.ToString('yyyy-MM-ddTHH:mm:ss') } catch { '' }
    $old = @()
    if ([IO.File]::Exists($f)) { try {
        $j = [IO.File]::ReadAllText($f, [Text.Encoding]::UTF8) | ConvertFrom-Json
        if ("$($j.boot)" -eq $boot) { $old = @($j.ids | ForEach-Object { [string]$_ }) }
    } catch { Write-PcLog "pending.json nicht lesbar ($($_.Exception.GetType().Name)) – wird neu angelegt" } }
    $all = @(@($old) + @($Ids) | Where-Object { $_ } | Select-Object -Unique)
    [IO.File]::WriteAllText($f, (ConvertTo-Json -InputObject ([ordered]@{ boot = $boot; ids = $all }) -Depth 3), (New-Object Text.UTF8Encoding $false))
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
        [string]$Detail = '', [string]$Rec = '', [object[]]$Fixes = @(), [int64]$Bytes = 0, [string]$Icon = ''
    )
    $f = [ordered]@{
        cat = $Cat; id = $Id; title = $Title; sev = $Sev; detail = $Detail; rec = $Rec
        fixes = @($Fixes | Where-Object { $_ }); bytes = $Bytes
    }
    if ($Icon) { $f.icon = $Icon }   # Pfad zu exe/ico/Ordner: die App zeigt dessen echtes Symbol
    [void]$Sync.Findings.Add($f)
}

function New-Fix {
    param([string]$Id, [string]$Label, [switch]$Admin, [ValidateSet('low', 'medium', 'high')][string]$Risk = 'low', [switch]$Confirm, [string]$Note = '')
    if ($Admin -and -not $script:IsAdmin) { $Note = ($Note + ' Braucht Adminrechte (Tool als Admin starten).').Trim() }
    @{ id = $Id; label = $Label; admin = [bool]$Admin; risk = $Risk; confirm = [bool]$Confirm; note = $Note; available = (-not $Admin -or $script:IsAdmin) }
}

# Einmal pro Scan abfragen (Get-Volume ~1,3 s, Win32_Processor ~1,3 s – wurden mehrfach aufgerufen)
function Get-VolumeCached {
    if ($null -eq $Sync.Data.Volumes) { $Sync.Data.Volumes = @(Get-Volume -ErrorAction SilentlyContinue) }
    $Sync.Data.Volumes
}
function Get-CpuCached {
    if ($null -eq $Sync.Data.Cpu) { $Sync.Data.Cpu = Get-CimInstance Win32_Processor | Select-Object -First 1 }
    $Sync.Data.Cpu
}

# Windows-Update-Suche früh im Hintergrund starten, später mit Zeitlimit einsammeln
function Start-WuSearch {
    if ($Sync.Data.Wu) { return }
    $ps = [PowerShell]::Create()
    [void]$ps.AddScript({ $r = (New-Object -ComObject Microsoft.Update.Session).CreateUpdateSearcher().Search('IsInstalled=0 and IsHidden=0'); foreach ($u in $r.Updates) { [pscustomobject]@{ Type = [int]$u.Type; Title = [string]$u.Title } } })
    $Sync.Data.Wu = @{ PS = $ps; H = $ps.BeginInvoke(); T = [Diagnostics.Stopwatch]::StartNew() }
}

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
    $dirFail = 0
    for ($i = $dirs.Count - 1; $i -ge 0; $i--) {
        try {
            $e = [IO.Directory]::EnumerateFileSystemEntries($dirs[$i]).GetEnumerator()
            if (-not $e.MoveNext()) { [IO.Directory]::Delete($dirs[$i]) }
        } catch { $dirFail++ }
    }
    if ($dirFail) { Write-PcLog "$dirFail leere Ordner konnten nicht entfernt werden" }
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

# Meldung zum Rückgabewert von sfc /scannow (0 = nichts gefunden oder alles repariert); jeder andere Wert = Fehler
function Get-SfcText([int]$Code) {
    if ($Code -eq 0) { return "SFC beendet: keine Verletzung gefunden oder alles repariert. Details: $env:windir\Logs\CBS\CBS.log" }
    "SFC konnte nicht alles reparieren oder nicht prüfen (Code $Code). Details: $env:windir\Logs\CBS\CBS.log"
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