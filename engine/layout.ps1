# Laufwerks-Aufteilung, Spiele, Programmnutzung, Updates

# 3 = NVMe, 2 = SSD, 1 = erkannte HDD, 0 = unbekannt (z. B. NVMe hinter RAID/RST – darf nicht als HDD gelten)
function Get-SpeedRank([string]$Letter) {
    $m = $Sync.Data.Media[$Letter]
    if (-not $m) { return 0 }
    switch ($m.kind) { 'NVMe-SSD' { 3 } 'SSD' { 2 } 'HDD' { 1 } default { 0 } }
}

# Buchstabe des Windows-Laufwerks (nie fest »C«)
function Get-SysLetter { "$env:SystemDrive".Substring(0, 1).ToUpper() }

# ---------------------------------------------------------------- Symbole für die App
# DisplayIcon/Befehlszeile → Pfad einer vorhandenen exe/ico (ohne »,Index« und Anführungszeichen)
function Resolve-IconPath([string]$Raw) {
    if (-not $Raw) { return '' }
    $p = [Environment]::ExpandEnvironmentVariables($Raw.Trim())
    if ($p.StartsWith('"')) { $i = $p.IndexOf('"', 1); if ($i -gt 1) { $p = $p.Substring(1, $i - 1) } }
    $p = ($p -replace ',\s*-?\d+\s*$', '').Trim().Trim('"')
    if (-not $p -or $p -match '(?i)\\(msiexec|rundll32|cmd|powershell)\.exe$') { return '' }
    if (Test-Path -LiteralPath $p -PathType Leaf -ErrorAction SilentlyContinue) { return $p }
    ''
}

# Haupt-exe eines Programm-/Spielordners: größte exe ohne Installer/Updater/Hilfsprogramme
function Get-MainExe([string]$Dir, [int]$Depth = 3) {
    if (-not $Dir -or -not (Test-Path -LiteralPath $Dir -PathType Container -ErrorAction SilentlyContinue)) { return $null }
    $skip = '(?i)unins|setup|install|update|crash|report|redist|dxsetup|helper|elevat|service|cef|bugsplat|7z|ffmpeg|anti-?cheat|battleye|prereq|dotnet|directx|benchmark|uploader|repair|patcher|webhelper|notification|vc_'
    Get-ChildItem -LiteralPath $Dir -Filter *.exe -Recurse -Depth $Depth -File -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -notmatch $skip } | Select-Object -First 300 | Sort-Object Length -Descending | Select-Object -First 1
}

# Symbol eines installierten Programms: DisplayIcon, sonst Haupt-exe im Installationsordner, sonst Deinstaller
function Get-ProgramIcon($P) {
    if (-not $P) { return '' }
    $i = Resolve-IconPath "$($P.DisplayIcon)"; if ($i) { return $i }
    $loc = "$($P.InstallLocation)".Trim().Trim('"')
    if ($loc) { $e = Get-MainExe $loc 1; if ($e) { return $e.FullName } }
    $u = "$($P.UninstallString)"
    if ($u -and $u -notmatch '(?i)msiexec') { return (Resolve-IconPath $u) }
    ''
}

# Wann wurde welche exe zuletzt gestartet? (Prefetch = alle Programme, braucht Admin; UserAssist = per Explorer gestartete)
function ConvertFrom-Rot13([string]$S) {
    $sb = New-Object Text.StringBuilder $S.Length
    foreach ($ch in $S.ToCharArray()) {
        $c = [int]$ch
        if ($c -ge 65 -and $c -le 90) { [void]$sb.Append([char](65 + ($c - 65 + 13) % 26)) }
        elseif ($c -ge 97 -and $c -le 122) { [void]$sb.Append([char](97 + ($c - 97 + 13) % 26)) }
        else { [void]$sb.Append($ch) }
    }
    $sb.ToString()
}

function Get-LastRunMap {
    if ($Sync.Data.LastRun) { return }
    $m = @{}
    $pf = @(Get-ChildItem "$env:windir\Prefetch" -Filter *.pf -ErrorAction SilentlyContinue)
    foreach ($f in $pf) {
        $exe = ($f.Name -replace '-[0-9A-F]{8}\.pf$', '').ToLower()
        if (-not $m.ContainsKey($exe) -or $m[$exe] -lt $f.LastWriteTime) { $m[$exe] = $f.LastWriteTime }
    }
    # Ab wann sind die Startprotokolle vollständig? Frühestens ab der Windows-Installation – aber Prefetch wird von Windows
    # gekürzt (ca. 1024 Einträge) und von Reinigungsprogrammen geleert: dann zählt erst der älteste vorhandene Eintrag.
    $since = $null
    if ($pf.Count) {
        $since = (Get-CimInstance Win32_OperatingSystem).InstallDate
        $oldest = ($pf | Measure-Object CreationTime -Minimum).Minimum
        if ($pf.Count -ge 1000) { $oldest = [datetime[]]@($oldest, ($pf | Measure-Object LastWriteTime -Minimum).Minimum) | Sort-Object | Select-Object -Last 1 }
        if ($oldest -and $oldest -gt $since) { $since = $oldest }
    }
    foreach ($k in @(Get-ChildItem 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist' -ErrorAction SilentlyContinue)) {
        $p = Get-ItemProperty -LiteralPath (Join-Path $k.PSPath 'Count') -ErrorAction SilentlyContinue
        if (-not $p) { continue }
        foreach ($prop in $p.PSObject.Properties) {
            if ($prop.Name -like 'PS*') { continue }
            $v = $prop.Value
            if ($v -isnot [byte[]] -or $v.Length -lt 68) { continue }
            $ft = [BitConverter]::ToInt64($v, 60)
            if ($ft -le 0) { continue }
            try { $t = [DateTime]::FromFileTime($ft) } catch { continue }
            $exe = [IO.Path]::GetFileName((ConvertFrom-Rot13 $prop.Name)).ToLower()
            if ($exe -notlike '*.exe') { continue }
            if (-not $m.ContainsKey($exe) -or $m[$exe] -lt $t) { $m[$exe] = $t }
        }
    }
    $Sync.Data.LastRun = $m
    $Sync.Data.LastRunSince = $since
}

function Get-FolderLastRun([string]$Path) {
    if (-not $Path -or -not (Test-Path -LiteralPath $Path)) { return $null }
    $exes = @(Get-ChildItem -LiteralPath $Path -Filter *.exe -Recurse -Depth 3 -File -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -notmatch '(?i)unins|setup|install|update|crash|report|redist|vc_|dxsetup|helper|elevat|service|cef|bugsplat|7z|ffmpeg' } | Select-Object -First 80)
    $last = $null
    foreach ($e in $exes) {
        $n = $e.Name.ToLower(); $t = $Sync.Data.LastRun[$n]
        if (-not $t -and $n.Length -gt 29) { $t = $Sync.Data.LastRun[$n.Substring(0, 29)] }   # Prefetch kürzt exe-Namen auf 29 Zeichen
        if ($t -and (-not $last -or $t -gt $last)) { $last = $t }
    }
    [pscustomobject]@{ Last = $last; ExeCount = $exes.Count }
}

# ---------------------------------------------------------------- Spiele finden
function Get-Games {
    $games = New-Object System.Collections.Generic.List[object]
    $seen = @{}
    $Sync.Data.SteamLast = @{}
    $progs = @($Sync.Data.Programs)
    $add = {
        param($Name, $Launcher, $Path, [int64]$Bytes, $LastPlayed, $AppId = $null, [bool]$Never = $false, $Prog = $null)
        if (-not $Path -or -not (Test-Path -LiteralPath $Path)) { return }
        $Path = $Path.TrimEnd('\')
        $key = $Path.ToLower()
        if ($seen.ContainsKey($key)) { return }
        $seen[$key] = $true
        if ($Bytes -le 0) { $Bytes = (Get-DirStats $Path).Bytes }
        if ($Bytes -lt 500MB) { return }
        $src = 'Launcher'
        if (-not $LastPlayed) { $LastPlayed = (Get-FolderLastRun $Path).Last; $src = 'Startprotokoll' }
        $exe = Get-MainExe $Path
        # Letzter Ausweg: letzter Zugriff auf die Haupt-exe (eher zu neu als zu alt – führt nie fälschlich zu »löschen«)
        if (-not $LastPlayed -and -not $Never -and $exe -and $exe.LastAccessTime -gt $exe.LastWriteTime) { $LastPlayed = $exe.LastAccessTime; $src = 'Dateizugriff' }
        if (-not $Prog) { $Prog = $progs | Where-Object { $_.InstallLocation -and "$($_.InstallLocation)".Trim().Trim('"').TrimEnd('\') -eq $Path } | Select-Object -First 1 }
        $icon = Resolve-IconPath "$($Prog.DisplayIcon)"
        if (-not $icon -and $exe) { $icon = $exe.FullName }
        $inst = try { (Get-Item -LiteralPath $Path -Force).CreationTime } catch { $null }
        $games.Add([pscustomobject]@{ Name = $Name; Launcher = $Launcher; Path = $Path; Drive = $Path.Substring(0, 1).ToUpper(); Bytes = $Bytes; LastPlayed = $LastPlayed; LastSrc = $src; AppId = $AppId; Never = $Never; Icon = $icon; Installed = $inst; ProgKey = "$($Prog.PSChildName)" })
    }
    # Steam
    $steam = Get-RegValue 'HKCU:\Software\Valve\Steam' 'SteamPath'
    if ($steam) {
        $steam = $steam -replace '/', '\'
        # »Zuletzt gespielt« je Konto aus localconfig.vdf (genauer als das appmanifest, das bei manchen Spielen 0 enthält)
        $lcMax = @{}
        foreach ($lc in @(Get-ChildItem (Join-Path $steam 'userdata') -Directory -ErrorAction SilentlyContinue | ForEach-Object { Join-Path $_.FullName 'config\localconfig.vdf' } | Where-Object { Test-Path -LiteralPath $_ })) {
            try {
                $txt = [IO.File]::ReadAllText($lc)
                foreach ($mm in [regex]::Matches($txt, '"(\d+)"\s*\{[^{}]*?"LastPlayed"\s*"(\d+)"')) {
                    $id = $mm.Groups[1].Value; $t = [int64]$mm.Groups[2].Value
                    if (-not $lcMax.ContainsKey($id) -or $lcMax[$id] -lt $t) { $lcMax[$id] = $t }
                }
            } catch { Write-PcLog 'Steam: Bibliotheksdatei nicht lesbar' }
        }
        $libs = @($steam)
        $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
        if (Test-Path $vdf) { $libs += [regex]::Matches((Get-Content $vdf -Raw -Encoding UTF8), '"path"\s+"([^"]+)"') | ForEach-Object { $_.Groups[1].Value -replace '\\\\', '\' } }
        foreach ($lib in ($libs | Select-Object -Unique)) {
            foreach ($acf in @(Get-ChildItem (Join-Path $lib 'steamapps') -Filter 'appmanifest_*.acf' -ErrorAction SilentlyContinue)) {
                $t = Get-Content $acf.FullName -Raw -Encoding UTF8
                $v = @{}; foreach ($mm in [regex]::Matches($t, '"(\w+)"\s+"([^"]*)"')) { if (-not $v.ContainsKey($mm.Groups[1].Value)) { $v[$mm.Groups[1].Value] = $mm.Groups[2].Value } }
                $lpu = 0; if ($v.LastPlayed -match '^\d+$') { $lpu = [int64]$v.LastPlayed }
                if ($v.appid -and $lcMax.ContainsKey("$($v.appid)") -and $lcMax["$($v.appid)"] -gt $lpu) { $lpu = $lcMax["$($v.appid)"] }
                if ($v.appid) { $Sync.Data.SteamLast["$($v.appid)"] = $lpu }
                if ($v.name -match 'Redistributable|Steam Linux Runtime|Proton|Steamworks|Wallpaper Engine|SteamVR|Source SDK|Dedicated Server|Soundtrack|Benchmark') { continue }
                $lp = $null; if ($lpu -gt 0) { $lp = [DateTimeOffset]::FromUnixTimeSeconds($lpu).LocalDateTime }
                $sz = 0; if ($v.SizeOnDisk -match '^\d+$') { $sz = [int64]$v.SizeOnDisk }
                $pr = $progs | Where-Object { $_.PSChildName -eq "Steam App $($v.appid)" } | Select-Object -First 1
                & $add $v.name 'Steam' (Join-Path $lib "steamapps\common\$($v.installdir)") $sz $lp $v.appid (-not $lp) $pr
            }
        }
    }
    # Epic
    foreach ($it in @(Get-ChildItem "$env:ProgramData\Epic\EpicGamesLauncher\Data\Manifests" -Filter *.item -ErrorAction SilentlyContinue)) {
        try { $j = Get-Content $it.FullName -Raw -Encoding UTF8 | ConvertFrom-Json; & $add $j.DisplayName 'Epic' $j.InstallLocation ([int64]$j.InstallSize) $null } catch { Write-PcLog 'Epic: Manifest nicht lesbar' }
    }
    # Weitere Spiele über die Installationsliste
    $pub = 'Riot Games|Pearl Abyss|Blizzard|Ubisoft|Electronic Arts|Rockstar|CD PROJEKT|GOG|Bethesda|Square Enix|BANDAI|Kakao|Smilegate|Grinding Gear|Wargaming|HoYoverse|miHoYo|KRAFTON|Gaijin|Mojang|Activision|NCSOFT|Nexon|Gameforge|Valve|Digital Extremes|Amazon Games|Gearbox|2K|SEGA|Capcom|KONAMI|Paradox'
    $names = 'Black Desert|Fortnite|League of Legends|VALORANT|Minecraft|Genshin|Honkai|Zenless|Lost Ark|Path of Exile|Warframe|World of Warcraft|Diablo|Overwatch|Call of Duty|Battlefield|FIFA|EA SPORTS|GTA|Grand Theft Auto|Red Dead|Cyberpunk|Witcher|Elden Ring|Apex'
    foreach ($p in @($Sync.Data.Programs)) {
        if (-not $p.InstallLocation) { continue }
        if (($p.Publisher -match $pub -or $p.DisplayName -match $names) -and $p.DisplayName -notmatch '(?i)launcher|battle\.net$|^ea app|ubisoft connect|client$|anti-?cheat|vanguard|redistributable|update') {
            $sz = 0; if ($p.EstimatedSize) { $sz = [int64]$p.EstimatedSize * 1KB }
            & $add $p.DisplayName 'Installiert' ($p.InstallLocation.Trim('"')) $sz $null $null $false $p
        }
    }
    # Xbox-App-Spiele
    foreach ($v in @(Get-VolumeCached | Where-Object { $_.DriveLetter -and $_.DriveType -eq 'Fixed' })) {
        foreach ($d in @(Get-ChildItem "$($v.DriveLetter):\XboxGames" -Directory -ErrorAction SilentlyContinue)) { & $add $d.Name 'Xbox' $d.FullName 0 $null }
    }
    $games
}

function Test-Games {
    Get-LastRunMap
    $g = @(Get-Games)
    $Sync.Data.Games = $g
    if (-not $g.Count) { Add-Finding gaming games 'Keine installierten Spiele erkannt' 'info'; return }
    $total = ($g | Measure-Object Bytes -Sum).Sum
    $det = ($g | Sort-Object Bytes -Descending | ForEach-Object {
            $lp = if ($_.LastPlayed) { 'zuletzt {0:dd.MM.yyyy}' -f $_.LastPlayed } else { 'zuletzt: unbekannt' }
            '{0,9}  {1}:  {2}  ({3}, {4})' -f (Format-Bytes $_.Bytes), $_.Drive, $_.Name, $_.Launcher, $lp
        }) -join "`n"
    Add-Finding gaming games ("{0} Spiele installiert ({1})" -f $g.Count, (Format-Bytes $total)) 'info' $det
}

# ---------------------------------------------------------------- Laufwerks-Aufteilung
# Größte Ordner ohne reine »Container« (ein Kind trägt > 60 %). O(n) über eine Eltern-Tabelle statt O(n²).
function Get-MeaningfulDirs($Sizes, [long]$Min, [int]$Take) {
    $cand = @($Sizes.GetEnumerator() | Where-Object { $_.Value -ge $Min -and $_.Key.Split('\').Count -ge 2 -and $_.Key -notmatch '\$Recycle\.Bin|System Volume Information' })
    $maxChild = @{}
    foreach ($c in $cand) {
        $i = $c.Key.LastIndexOf('\'); if ($i -lt 1) { continue }
        $parent = $c.Key.Substring(0, $i)
        if (-not $maxChild.ContainsKey($parent) -or $maxChild[$parent] -lt $c.Value) { $maxChild[$parent] = $c.Value }
    }
    $keep = foreach ($c in $cand) { if (-not ($maxChild.ContainsKey($c.Key) -and $maxChild[$c.Key] -gt 0.6 * $c.Value)) { $c } }
    @($keep | Sort-Object Value -Descending | Select-Object -First $Take)
}

function Test-DriveLayout {
    $media = $Sync.Data.Media
    $vols = @(Get-VolumeCached | Where-Object { $_.DriveLetter -and $_.DriveType -eq 'Fixed' -and $_.Size -gt 5GB } | Sort-Object DriveLetter)
    $trees = @{}
    $allBig = New-Object System.Collections.Generic.List[object]
    # alle Laufwerke gleichzeitig mit mehreren Threads vermessen (vorher nacheinander: Hauptteil der Scan-Zeit)
    Set-ScanProgress $Sync.Progress ("Laufwerke {0} werden vermessen …" -f (($vols | ForEach-Object { "$($_.DriveLetter):" }) -join ' '))
    $all = [PcOpt.Fs]::TreeMany([string[]]@($vols | ForEach-Object { "$($_.DriveLetter):\" }), 6, 1GB, [Math]::Min(16, [Math]::Max(4, 2 * [Environment]::ProcessorCount)))
    $vi = 0
    foreach ($v in $vols) {
        $dl = "$($v.DriveLetter)"
        $t = $all[$vi]; $vi++
        $trees[$dl] = $t
        foreach ($b in $t.Big) { $allBig.Add($b) }
        $top = Get-MeaningfulDirs $t.Sizes 1GB 15
        Add-Finding storage "use-$dl" ("Was {0}: belegt ({1}, {2:N0} Dateien)" -f $dl, (Format-Bytes $t.Bytes), $t.Files) 'info' (($top | ForEach-Object { '{0,9}  {1}' -f (Format-Bytes $_.Value), $_.Key }) -join "`n") 'Die größten Ordner (Container-Ordner sind zusammengefasst).'
    }
    $Sync.Data.Trees = $null
    $Sync.Data.BigFiles = @(foreach ($b in $allBig) { [pscustomobject]@{ Path = "$($b.Path)"; Bytes = [int64]$b.Bytes; Date = $b.Date } })   # für den Speicher-Plan (große Einzeldateien auslagern)
    if ($allBig.Count) {
        Add-Finding storage bigfiles "$($allBig.Count) Dateien über 1 GB auf allen Laufwerken" 'info' (($allBig | Sort-Object Bytes -Descending | Select-Object -First 25 | ForEach-Object { '{0,9}  {1:dd.MM.yy}  {2}' -f (Format-Bytes $_.Bytes), $_.Date, $_.Path }) -join "`n") 'Alte ISOs, Videos, Backups oder VM-Abbilder löschen oder auslagern.'
    }

    # Rollen je Laufwerk
    $games = @($Sync.Data.Games)
    $usr = @{}; foreach ($kf in @(Get-KnownFolders)) { $usr[$kf.Name] = $kf.Path }
    $lines = foreach ($v in $vols) {
        $dl = "$($v.DriveLetter)"; $t = $trees[$dl]
        $g = ($games | Where-Object Drive -eq $dl | Measure-Object Bytes -Sum).Sum
        $sys = 0; foreach ($k in "$($dl):\Windows", "$($dl):\Program Files", "$($dl):\Program Files (x86)", "$($dl):\ProgramData") { $s = 0; if ($t.Sizes.TryGetValue($k, [ref]$s)) { $sys += $s } }
        $u = 0; foreach ($p in $usr.Values) { if ($p -like "$($dl):*") { $s = 0; if ($t -and $t.Sizes.TryGetValue($p.TrimEnd('\'), [ref]$s)) { $u += $s } else { $u += (Get-DirStats $p).Bytes } } }  # Baum kennt die Größe schon
        $m = $media[$dl]
        '{0}:  {1,-9} {2,9} gesamt, {3,9} frei  |  Spiele {4}, System/Programme {5}, Benutzerordner {6}' -f $dl, $m.kind, (Format-Bytes $v.Size), (Format-Bytes $v.SizeRemaining), (Format-Bytes $g), (Format-Bytes $sys), (Format-Bytes $u)
    }
    Add-Finding storage layout 'Laufwerks-Aufteilung' 'info' ($lines -join "`n") 'Ideal: Windows + Programme auf schnellster SSD, Spiele auf (NVMe-)SSD, Fotos/Videos/Backups auf HDD.'

    # Regel 1: Windows auf HDD
    $sysL = Get-SysLetter
    if ((Get-SpeedRank $sysL) -eq 1 -and @($vols | Where-Object { (Get-SpeedRank "$($_.DriveLetter)") -ge 2 }).Count) {
        Add-Finding storage win-hdd 'Windows liegt auf einer Festplatte (HDD), obwohl eine SSD vorhanden ist' 'high' '' 'Größter Geschwindigkeitsgewinn überhaupt: Windows auf die SSD umziehen (mit dem Klon-Programm des SSD-Herstellers oder per Neuinstallation). Lass dir dabei am besten helfen.'
    }
    $vinfo = @{}; foreach ($v in $vols) { $vinfo["$($v.DriveLetter)"] = @{ Free = [int64]$v.SizeRemaining; Size = [int64]$v.Size; Rank = (Get-SpeedRank "$($v.DriveLetter)") } }
    # Regel 2–4 (Spiele, Benutzerordner, große Einzeldateien): siehe Test-StoragePlan

    # Regel 5: Medienordner auf einer Daten-SSD, während eine Festplatte Platz hat (Ordner auf dem Windows-Laufwerk übernimmt der Speicher-Plan)
    $hdd = $vinfo.GetEnumerator() | Where-Object { $_.Key -ne $sysL -and $_.Value.Rank -eq 1 -and $_.Value.Free -gt 100GB } | Select-Object -First 1
    if ($hdd) {
        $media2 = 0; $where = @(); $first = ''
        foreach ($n in 'Videos', 'Bilder', 'Musik') {
            $p = $usr[$n]
            if (-not $p -or $p.Substring(0, 1).ToUpper() -eq $sysL -or (Get-SpeedRank $p.Substring(0, 1)) -lt 2) { continue }
            $s = (Get-DirStats $p).Bytes
            if ($s -gt 1GB) { $media2 += $s; $where += "$n ($(Format-Bytes $s)): $p"; if (-not $first) { $first = $p } }
        }
        if ($media2 -gt 10GB) {
            Add-Finding storage media-ssd ("Fotos/Videos/Musik ({0}) liegen auf der SSD" -f (Format-Bytes $media2)) 'low' ($where -join "`n") ("Für Medien reicht die Festplatte {0}: völlig – SSD-Platz ist für Spiele und Programme wertvoller. Im Explorer: Rechtsklick auf den Ordner → Eigenschaften → Pfad → Verschieben." -f $hdd.Key) -Icon $first
        }
    }

    # Regel 6: Ungleich verteilt
    foreach ($e in $vinfo.GetEnumerator()) {
        $freePct = $e.Value.Free / $e.Value.Size
        if ($freePct -gt 0.8 -and $e.Value.Size -gt 200GB) {
            $tight = @($vinfo.GetEnumerator() | Where-Object { $_.Key -ne $e.Key -and ($_.Value.Free / $_.Value.Size) -lt 0.2 } | ForEach-Object { "$($_.Key):" })
            if ($tight.Count) {
                $note = if ($e.Value.Rank -eq 1) { ' Da es eine Festplatte ist: gut für Archiv, Fotos, Videos, Backups und selten gespielte Spiele.' } else { ' Ideal für Spiele.' }
                Add-Finding storage "unused-$($e.Key)" ("{0}: ist fast leer ({1} frei), während {2} knapp ist" -f $e.Key, (Format-Bytes $e.Value.Free), ($tight -join ', ')) 'medium' '' ("Platz besser verteilen.$note")
            }
        }
    }
    Test-StoragePlan
}

# ---------------------------------------------------------------- Wichtige Programme (nie zum Deinstallieren vorschlagen)
# Allgemeine Muster (keine Modellnamen): Laufzeitumgebungen, Entwicklerwerkzeuge, Treiber- und Hersteller-Software,
# Apple-Gerätedienste, Sicherheits-, Office-, Sicherungs-/Cloud-Software, Anti-Cheat. Dazu Merkmale: Herausgeber,
# Installationsort im Windows-Ordner, mitgebrachte Gerätetreiber (.sys/.inf), Spiele-Launcher mit installierten Spielen.
# (SystemComponent- und Unterpakete mit ParentKeyName filtert schon Get-InstalledPrograms aus.)
$script:ProtectRules = @(
    @('Laufzeitumgebung', '(?i)\.NET|Visual C\+\+|Redistributable|Runtime|Laufzeit|\bJava\b|\bJDK\b|\bJRE\b|Temurin|OpenJDK|Corretto|\bZulu\b|Liberica|Python|Node\.js|DirectX|PhysX|Vulkan|OpenAL|\bXNA\b|WebView|Microsoft Edge'),
    @('Entwicklerwerkzeug', '(?i)^Git\b|Git for Windows|GitHub|PowerShell|Subsystem for Linux|\bWSL\b|Visual Studio|Build Tools|\bSDK\b|Windows Kits|Driver Kit|Android Studio|Docker|CMake|LLVM|MinGW|MSYS2|\bRust\b|Go Programming'),
    @('Treiber- oder Hersteller-Software', '(?i)Driver|Treiber|Chipset|Chipsatz|NVIDIA|GeForce|\bAMD\b|Radeon|Adrenalin|Ryzen|\bIntel\b|Realtek|Nahimic|Dolby|\bDTS\b|Waves|Sound Blaster|Creative|Logitech|G HUB|Razer|Corsair|iCUE|SteelSeries|HyperX|\bASUS\b|Armoury|AI Suite|MSI Center|Dragon Center|Gigabyte|ASRock|Elgato|Wacom|Synaptics|\bELAN\b|Thunderbolt|Bluetooth|Killer|Qualcomm|MediaTek|Broadcom|Marvell|Aquantia|Magician|Crucial|Kingston|Dashboard|HP Smart|Canon|Epson|Brother|Xerox|Lexmark|Printer|Drucker|Scanner'),
    @('Apple-Gerätedienst', '(?i)Apple Mobile Device|Apple Application Support|Apple Software Update|Apple Devices|Bonjour|iCloud|iTunes'),
    @('Sicherheitssoftware', '(?i)Defender|Antivirus|Anti-?Virus|Internet Security|Total Security|Kaspersky|\bESET\b|Bitdefender|Malwarebytes|Sophos|Trend Micro|F-Secure|G DATA|Emsisoft|Webroot|\bVPN\b|Firewall|KeePass|Bitwarden|1Password|VeraCrypt|Authenticator'),
    @('Office- oder Windows-Komponente', '(?i)Microsoft Office|Microsoft 365|Office 1\d|Click-to-Run|OneDrive|Teams Machine|Windows|Microsoft Update|Update Health|Language|Sprach|Proofing|Tools for'),
    @('Sicherungs- oder Cloud-Programm', '(?i)Backup|Sicherung|Dropbox|Google Drive|Drive for desktop|Nextcloud|ownCloud|Synology|pCloud|MEGAsync|Acronis|Macrium|Veeam|AOMEI|Seafile|Box Drive|Tresorit'),
    @('Anti-Cheat', '(?i)Anti-?Cheat|Vanguard|BattlEye|PunkBuster|nProtect|Launcher Prerequisites')
)
$script:ProtectPublisher = '(?i)^(Microsoft|NVIDIA|Advanced Micro Devices|AMD\b|Intel|Realtek|Apple|Qualcomm|MediaTek|Broadcom|Marvell|Logitech|Razer|Corsair|SteelSeries|ASUS|ASUSTeK|Micro-Star|MSI\b|GIGABYTE|ASRock|Dolby|Synaptics|ELAN|Elgato|Wacom|Python Software Foundation|Oracle|Eclipse|Adoptium|Azul|The Git Development Community|GitHub|Docker)'
# Spiele-Launcher: Name des Launchers → woran man seine Spiele erkennt (Launcher, Pfad, Herausgeber des Spiels)
$script:LauncherRules = @(
    @('(?i)^Steam$', 'Steam'), @('(?i)Epic Games Launcher', 'Epic'), @('(?i)^EA( app)?$|^Origin$', 'Electronic Arts|\\EA Games\\'),
    @('(?i)Ubisoft Connect|Uplay', 'Ubisoft'), @('(?i)Battle\.net', 'Blizzard|Battle\.net'), @('(?i)Riot Client', 'Riot Games'),
    @('(?i)Rockstar Games Launcher', 'Rockstar'), @('(?i)GOG GALAXY', '\bGOG\b'), @('(?i)Amazon Games', 'Amazon Games'), @('(?i)^Xbox$', 'Xbox')
)

# Grund, warum ein Programm nie zum Deinstallieren vorgeschlagen wird ('' = nicht geschützt). $Deep: auch den Ordner nach Treibern durchsuchen.
function Get-ProtectReason($P, [switch]$Deep) {
    $n = "$($P.DisplayName)"; $pub = "$($P.Publisher)".Trim()
    foreach ($r in $script:LauncherRules) {
        if ($n -notmatch $r[0]) { continue }
        if ($null -eq $Sync.Data.GameMarks) {
            $Sync.Data.GameMarks = @($Sync.Data.Games | ForEach-Object {
                    $k = "$($_.ProgKey)"; $gp = if ($k) { ($Sync.Data.Programs | Where-Object { $_.PSChildName -eq $k } | Select-Object -First 1).Publisher } else { '' }
                    "$($_.Launcher) $($_.Path) $gp"
                })
        }
        if (@($Sync.Data.GameMarks | Where-Object { $_ -match $r[1] }).Count) { return 'Spiele-Launcher mit installierten Spielen' }
        return ''   # Launcher ohne Spiele darf vorgeschlagen werden
    }
    foreach ($r in $script:ProtectRules) { if ($n -match $r[1]) { return $r[0] } }
    if ($pub -match $script:ProtectPublisher) { return "Hersteller-Software ($(($pub -split '[,\s]')[0]))" }
    $loc = "$($P.InstallLocation)".Trim().Trim('"').TrimEnd('\')
    if ($loc -and $loc -match '(?i)^[A-Z]:\\Windows(\\|$)') { return 'Teil von Windows' }
    if ($Deep -and $loc -and (Test-Path -LiteralPath $loc -PathType Container -ErrorAction SilentlyContinue)) {
        # (-Include greift mit -LiteralPath nicht – daher nach Endung filtern) Treiber = .sys oder .inf mit Signatur-Katalog .cat
        $ext = @(Get-ChildItem -LiteralPath $loc -Recurse -Depth 2 -File -ErrorAction SilentlyContinue | Select-Object -First 3000 | ForEach-Object { $_.Extension.ToLowerInvariant() } | Where-Object { $_ -in '.sys', '.inf', '.cat' } | Select-Object -Unique)
        if ($ext -contains '.sys' -or ($ext -contains '.inf' -and $ext -contains '.cat')) { return 'bringt einen Gerätetreiber mit' }
    }
    ''
}

# ---------------------------------------------------------------- Ungenutzte Programme
function Test-ProgramUsage {
    Get-LastRunMap
    $since = $Sync.Data.LastRunSince
    $gamePaths = @($Sync.Data.Games | ForEach-Object { $_.Path.ToLower().TrimEnd('\') })
    $unused = New-Object System.Collections.Generic.List[object]
    $prot = New-Object System.Collections.Generic.List[string]
    foreach ($p in @($Sync.Data.Programs)) {
        if (-not $p.InstallLocation) { continue }
        $why = Get-ProtectReason $p
        if ($why) { $prot.Add("$($p.DisplayName) ($why)"); continue }
        $loc = $p.InstallLocation.Trim('"').TrimEnd('\')
        if (-not (Test-Path -LiteralPath $loc) -or $loc.Length -lt 6) { continue }
        if ($gamePaths -contains $loc.ToLower()) { continue }
        if ($loc -match '(?i)^[A-Z]:\\(Windows|Program Files( \(x86\))?|ProgramData)$') { continue }
        $inst = $null
        if ($p.InstallDate -match '^(\d{4})(\d{2})(\d{2})$') { try { $inst = Get-Date -Year $matches[1] -Month $matches[2] -Day $matches[3] } catch { Write-PcLog 'Installationsdatum nicht lesbar' } }
        if (-not $inst) { $inst = (Get-Item -LiteralPath $loc).CreationTime }
        if ($inst -gt (Get-Date).AddDays(-90)) { continue }
        $r = Get-FolderLastRun $loc
        if ($p.PSChildName -match '^Steam App (\d+)$' -and $Sync.Data.SteamLast -and $Sync.Data.SteamLast.ContainsKey($matches[1])) {
            $sl = $Sync.Data.SteamLast[$matches[1]]
            $r = [pscustomobject]@{ Last = $(if ($sl -gt 0) { [DateTimeOffset]::FromUnixTimeSeconds($sl).LocalDateTime } else { $null }); ExeCount = 1 }
        }
        if (-not $r.ExeCount) { continue }
        $days = if ($r.Last) { [int]((Get-Date) - $r.Last).TotalDays } else { $null }
        if ($days -ne $null -and $days -lt 180) { continue }
        if ($days -eq $null -and (-not $since -or $since -gt (Get-Date).AddDays(-180))) { continue }   # »nie gestartet« nur, wenn die Protokolle weit genug zurückreichen
        $why = Get-ProtectReason $p -Deep   # erst jetzt (teurer): bringt das Programm einen Gerätetreiber mit?
        if ($why) { $prot.Add("$($p.DisplayName) ($why)"); continue }
        $sz = if ($p.EstimatedSize) { [int64]$p.EstimatedSize * 1KB } else { (Get-DirStats $loc).Bytes }
        $unused.Add([pscustomobject]@{ P = $p; Days = $days; Bytes = $sz; Inst = $inst })
    }
    # Für Test-ProgramUpdates: wer zum Deinstallieren vorgeschlagen wird, steht nicht zusätzlich in der Update-Liste
    $Sync.Data.RemoveSuggest = @($unused | ForEach-Object { [pscustomobject]@{ Key = "$($_.P.PSChildName)"; Name = "$($_.P.DisplayName)"; Fid = "unused-$($_.P.PSChildName)" } })
    $protTxt = if ($prot.Count) { "`n`nBewusst nicht vorgeschlagen ($($prot.Count) wichtige Programme – Laufzeitumgebungen, Treiber, Hersteller-Tools, Sicherheit, Launcher mit Spielen …):`n" + (($prot | Sort-Object -Unique | Select-Object -First 25) -join "`n") } else { '' }
    if (-not $unused.Count) {
        if ($since) { Add-Finding software unused 'Keine lange ungenutzten Programme gefunden' 'ok' $protTxt.Trim() } else { Add-Finding software unused 'Programmnutzung nur eingeschränkt prüfbar' 'info' '' 'Mit Adminrechten wertet das Tool die Windows-Startprotokolle (Prefetch) aus.' }
        return
    }
    $sinceTxt = if ($since) { 'seit {0:dd.MM.yyyy}' -f $since } else { 'im erfassten Zeitraum' }
    $sinceWhy = if ($since) { "`n`n»Nie gestartet seit {0:dd.MM.yyyy}«: So weit reichen die Windows-Startprotokolle zurück (Windows-Installation bzw. ältester Eintrag). Davor kann das Programm benutzt worden sein, seitdem aber nicht." -f $since } else { '' }
    $sum = ($unused | Measure-Object Bytes -Sum).Sum
    Add-Finding software unused ("{0} Programme seit über 6 Monaten nicht benutzt ({1})" -f $unused.Count, (Format-Bytes $sum)) $(if ($unused.Count -gt 10) { 'medium' } else { 'low' }) ((($unused | Sort-Object Bytes -Descending | ForEach-Object {
                $u = if ($_.Days -ne $null) { "zuletzt vor $($_.Days) Tagen" } else { "nie gestartet $sinceTxt" }
                '{0,9}  {1}  ({2})' -f (Format-Bytes $_.Bytes), $_.P.DisplayName, $u
            }) -join "`n") + $sinceWhy + $protTxt) 'Ermittelt aus den Windows-Startprotokollen. Was du nicht mehr brauchst, deinstallieren – jedes Programm bringt Updater, Dienste und Sicherheitslücken mit. Wichtige Programme (Laufzeitumgebungen, Treiber, Hersteller-Tools) schlägt das Tool nie vor.' $null $sum
    foreach ($u in ($unused | Sort-Object Bytes -Descending)) {
        $txt = if ($u.Days -ne $null) { "zuletzt vor $($u.Days) Tagen benutzt" } else { "nie gestartet $sinceTxt" }
        $fx = @(); if ($u.P.UninstallString) { $fx = @(New-Fix "uninstall:$($u.P.PSChildName)" 'Deinstallieren' -Confirm -Note 'Läuft still im Hintergrund, wenn das Programm es erlaubt – sonst öffnet sich sein Deinstallationsfenster.') }
        Add-Finding software "unused-$($u.P.PSChildName)" ("Ungenutzt: {0} – {1}" -f $u.P.DisplayName, $txt) $(if ($u.Bytes -gt 1GB) { 'low' } else { 'info' }) ("{0}`nInstalliert: {1:dd.MM.yyyy}, Größe {2}, Herausgeber: {3}" -f $u.P.InstallLocation, $u.Inst, (Format-Bytes $u.Bytes), $u.P.Publisher) '' $fx $u.Bytes -Icon (Get-ProgramIcon $u.P)
    }
}

# ---------------------------------------------------------------- Programm-Updates (winget)
function Get-WingetPath {
    $c = Get-Command winget.exe -ErrorAction SilentlyContinue
    if ($c) { return $c.Source }
    $p = Get-ChildItem "$env:ProgramFiles\WindowsApps" -Filter 'Microsoft.DesktopAppInstaller_*_x64__8wekyb3d8bbwe' -Directory -ErrorAction SilentlyContinue | Sort-Object Name -Descending | Select-Object -First 1
    if ($p -and (Test-Path "$($p.FullName)\winget.exe")) { return "$($p.FullName)\winget.exe" }
    $u = "$env:LOCALAPPDATA\Microsoft\WindowsApps\winget.exe"
    if (Test-Path $u) { return $u }
    $null
}

# Liest die Tabelle von »winget upgrade« (Text -> Zeilen Name/Id/Version/Available). Gelesen wird von rechts nach Wörtern,
# nicht über Spaltenpositionen: gekürzte Namen (…) und breite Zeichen verschieben die Spalten. Kopfzeile sprachunabhängig: 4–8 Wörter direkt über
# der Trennlinie (in manchen Sprachen hat eine Überschrift zwei Wörter); ob eine Zeile gilt, entscheidet ihr Aufbau. Sonst keine Zeilen.
# Paket-Id: »Hersteller.Paket« oder Store-Kennung (9N…, XP…), aber keine Versionsnummer wie 5.13.3 oder 1.2.3-beta
function Test-WingetId([string]$Wort) {
    if ($Wort -notmatch '^[A-Za-z0-9][A-Za-z0-9._+\-\\{}]*$' -or $Wort -notmatch '[A-Za-z]' -or $Wort -match '^v?\d+(\.\d+)+') { return $false }
    $Wort.Contains('.') -or $Wort -cmatch '^[A-Z0-9]{12,14}$'
}

function ConvertFrom-WingetTable([string]$Text) {
    $out = New-Object System.Collections.Generic.List[object]
    # winget überschreibt Fortschrittszeilen mit CR: je Zeile zählt der letzte nichtleere Teil
    $lines = @("$Text" -split "`n" | ForEach-Object { @($_ -split "`r" | Where-Object { $_.Trim() }) | Select-Object -Last 1 })
    $h = -1; $hatQuelle = $false
    for ($i = 0; $i -lt $lines.Count - 1; $i++) {
        if ($lines[$i + 1] -notmatch '^\s*-{10,}') { continue }
        $k = @("$($lines[$i])".Trim() -split '\s+')
        if ($k.Count -ge 4 -and $k.Count -le 8 -and -not @($k | Where-Object { $_ -notmatch '^[\p{L}\p{M}]+$' }).Count) { $h = $i; $hatQuelle = $k.Count -ge 5; break }
    }
    if ($h -ge 0) {
        for ($i = $h + 2; $i -lt $lines.Count; $i++) {
            $l = "$($lines[$i])".Trim()
            if ($l -match '^-{5,}') { break }
            $fuss = $l -match '^\d+\s'   # Fußzeile »N Updates verfügbar« beendet die Tabelle, ein Name wie »7 Taskbar Tweaker« nicht
            $t = @($l -split '\s+')
            if ($hatQuelle -and $t[-1] -notmatch '^v?\d') { $t = @($t | Select-Object -SkipLast 1) }   # Quelle (winget, msstore)
            if ($t.Count -lt 4 -or $t[-1] -notmatch '^v?\d') { if ($fuss) { break }; continue }
            # Von rechts bis zur Id gehen: die Version kann Leerzeichen haben (»< 1.0«, »5.13.3 (11494)«)
            $ix = $t.Count - 3
            while ($ix -ge 1 -and $t.Count - $ix -le 6 -and -not (Test-WingetId $t[$ix]) -and $t[$ix] -match '^[<>~]$|^[\x21-\x7E]*\d[\x21-\x7E]*$') { $ix-- }
            # Gekürzte oder falsch dekodierte Id würde eine nicht ausführbare Aktion ergeben: lieber kein Fund
            if ($ix -lt 1 -or -not (Test-WingetId $t[$ix])) { if ($fuss) { break }; continue }
            $out.Add([pscustomobject]@{ Name = ($t[0..($ix - 1)] -join ' '); Id = $t[$ix]; Version = ($t[($ix + 1)..($t.Count - 2)] -join ' '); Available = $t[-1] })
        }
    }
    , $out.ToArray()
}

function Get-WingetUpgrades {
    $wg = Get-WingetPath
    if (-not $wg) { return $null }
    $raw = & $wg upgrade --include-unknown --accept-source-agreements --disable-interactivity 2>$null
    $zeilen = ConvertFrom-WingetTable ($raw -join "`n")
    if (-not $zeilen.Count -and @($raw | Where-Object { $_ -match '^\s*-{10,}' }).Count) { Write-PcLog 'Die Update-Tabelle von winget ließ sich nicht lesen – Programm-Updates bitte von Hand prüfen (winget upgrade)' }
    , $zeilen
}

function Test-ProgramUpdates {
    Set-ScanProgress $Sync.Progress 'Suche nach Programm-Updates (winget) …'
    $u = Get-WingetUpgrades
    if ($null -eq $u) { Add-Finding software updates 'Programm-Updates nicht prüfbar (winget fehlt)' 'info' '' '»App-Installer« aus dem Microsoft Store installieren, dann kann das Tool Programme aktualisieren.'; return }
    $u = @($u | Where-Object { $_.Id })
    # Widerspruchsfrei: Was zum Deinstallieren vorgeschlagen wird (ungenutzt oder fragwürdig), fliegt aus der Update-Liste –
    # außer du hast den Vorschlag auf »Behalten« gesetzt. Aktualisieren lohnt nur, was bleibt.
    $keep = @(Get-KeepList)
    $rm = @(@($Sync.Data.RemoveSuggest) + @($Sync.Findings | Where-Object { "$($_.id)" -like 'bloat-*' } | ForEach-Object {
                $k = "$($_.id)".Substring(6); [pscustomobject]@{ Key = $k; Name = "$(($Sync.Data.Programs | Where-Object { $_.PSChildName -eq $k } | Select-Object -First 1).DisplayName)"; Fid = "$($_.id)" } }) |
        Where-Object { $_ -and $keep -notcontains $_.Fid })
    $norm = { param($s) ("$s" -replace '…$', '' -replace '\(.*?\)', ' ' -replace '(?i)\b(x64|x86|64-?bit|32-?bit)\b', ' ' -replace '\bv?\d+(\.\d+)+\S*', ' ' -replace '[^\p{L}\p{N}]+', ' ').Trim().ToLowerInvariant() }
    $rmNames = @($rm | ForEach-Object { & $norm $_.Name } | Where-Object { $_.Length -ge 4 })
    $rmKeys = @($rm | ForEach-Object { $_.Key.ToLowerInvariant() })
    $isRm = {
        param($x)
        $id = "$($x.Id)".ToLowerInvariant()
        if ($rmKeys -contains $id -or @($rmKeys | Where-Object { $id.EndsWith('\' + $_) }).Count) { return $true }
        $a = & $norm $x.Name
        if ($a.Length -lt 4) { return $false }
        @($rmNames | Where-Object { $_ -eq $a -or ($a.Length -ge 6 -and $_.StartsWith($a)) -or ($_.Length -ge 6 -and $a.StartsWith($_)) }).Count -gt 0
    }
    $dropped = @($u | Where-Object { & $isRm $_ })
    if ($dropped.Count) { $u = @($u | Where-Object { $dropped -notcontains $_ }) }
    $dropTxt = if ($dropped.Count) { "`n`nNicht aufgeführt, weil zum Deinstallieren vorgeschlagen (auf »Behalten« setzen, dann erscheint das Update wieder):`n" + (($dropped | ForEach-Object { $_.Name }) -join "`n") } else { '' }
    $how = 'So läuft ein Update: winget ersetzt die alte Version in der Regel an Ort und Stelle. Einstellungen und gespeicherte Daten (AppData, Profile, Spielstände) bleiben erhalten. Ausnahme: Manche Programme (z. B. Java/JDK, Python) installieren die neue Version daneben – die alte bleibt dann stehen und lässt sich später deinstallieren. Programme vorher schließen.'
    if (-not $u.Count) { Add-Finding software updates 'Alle Programme sind aktuell (laut winget)' 'ok' $dropTxt.Trim(); return }
    $sev = if ($u.Count -gt 8) { 'medium' } else { 'low' }
    Add-Finding software updates "$($u.Count) Programme haben Updates" $sev ((($u | ForEach-Object { '{0}  {1} → {2}' -f $_.Name, $_.Version, $_.Available }) -join "`n") + $dropTxt) ("Aktuelle Programme schließen Sicherheitslücken und Fehler. Einzeln unten oder alle auf einmal aktualisieren.`n" + $how) @(New-Fix 'winget-all' 'Alle Programme aktualisieren' -Risk medium -Confirm -Note 'Kann länger dauern. Offene Programme vorher schließen – manche Installer starten Programme neu.')
    # Grafiktreiber: kennt winget ein passendes Treiberpaket des GPU-Herstellers, wird es die empfohlene Aktion bei »drv-gpu«
    $gpuF = $Sync.Findings | Where-Object { $_.id -eq 'drv-gpu' } | Select-Object -First 1
    $rx = @{ NVIDIA = '^Nvidia\.'; AMD = '^AMD\.'; Intel = '^Intel\.' }["$($Sync.Data.GpuVendor)"]
    if ($gpuF -and $rx) {
        $hit = $u | Where-Object { $_.Id -match $rx -and "$($_.Name) $($_.Id)" -match '(?i)driver|treiber|graphics|grafik|adrenalin|radeon software|game ready|support ?assistant' } | Select-Object -First 1
        if ($hit) {
            $gpuF.fixes = @(New-Fix "winget:$($hit.Id)" ("Grafiktreiber aktualisieren ({0} → {1})" -f $hit.Version, $hit.Available) -Risk medium -Note 'Still über winget, ohne Fenster. Der Bildschirm kann dabei kurz schwarz werden.') + @($gpuF.fixes)
            if ($gpuF.sev -eq 'ok') { $gpuF.sev = 'low' }
            $gpuF.rec = "Für »$($hit.Name)« gibt es die Version $($hit.Available). Das Tool installiert sie still im Hintergrund."
        }
    }
    foreach ($x in $u) {
        # Paralleles Installieren: Laufzeitumgebungen mit Version im Namen bleiben oft in der alten Version stehen
        $side = "$($x.Id) $($x.Name)" -match '(?i)JDK|JRE|Temurin|OpenJDK|Corretto|Zulu|Liberica|Python\.Python|DotNet|\.NET|VCRedist|Visual C\+\+'
        $r = if ($side) { 'Wird meist neben der alten Version installiert – die alte bleibt stehen und kann danach weg, wenn nichts mehr sie braucht. Deine Daten bleiben erhalten.' } else { 'Ersetzt die alte Version an Ort und Stelle. Einstellungen und gespeicherte Daten bleiben erhalten.' }
        Add-Finding software "upd-$($x.Id)" ("Update: {0} {1} → {2}" -f $x.Name, $x.Version, $x.Available) 'info' "winget-ID: $($x.Id)" $r @(New-Fix "winget:$($x.Id)" 'Dieses Programm aktualisieren' -Note 'Programm vorher schließen.')
    }
}

# ---------------------------------------------------------------- Speicher-Plan
# Fachliche Regeln (allgemein, kein fester Laufwerksbuchstabe außer dem Windows-Laufwerk aus %SystemDrive%):
#  - Windows-Laufwerk: nur Windows und Programme. Es ist nie Ziel eines Umzugs.
#  - Spiele: aufs schnellste Nicht-System-Laufwerk (NVMe > SATA-SSD > HDD nur als Notlösung).
#    Über 90 Tage nicht gespielt → Empfehlung deinstallieren; Verschieben bleibt als zweite Wahl (und umgekehrt).
#  - Große, selten genutzte Daten (Videos, Archive, ISO/Abbilder, alte Installer) → Festplatte/Datenlaufwerk.
#  - Desktop und Downloads werden nie als Ganzes verschoben (Programme legen dort Verknüpfungen und Zwischendateien ab,
#    der Desktop ist Arbeitsfläche) – stattdessen große Einzelstücke darin auslagern und Downloads aufräumen.
#  - Dokumente/Bilder/Videos/Musik ziehen um, wenn das Windows-Laufwerk knapp ist und ein Datenlaufwerk existiert.
$script:KindName = @{ 3 = 'NVMe-SSD'; 2 = 'SSD'; 1 = 'Festplatte (HDD)'; 0 = 'Datenlaufwerk' }
$script:OldGameDays = 90
$script:SysFreeGoal = 0.20      # Ziel: so viel Prozent sollen auf dem Windows-Laufwerk frei sein
$script:BigAlwaysMove = 10GB    # so große Einzelstücke schlägt der Plan immer zum Auslagern vor

function Get-ShortHash([string]$S) {
    $h = [Security.Cryptography.SHA256]::Create()
    try { -join ($h.ComputeHash([Text.Encoding]::UTF8.GetBytes($S.ToLower()))[0..5] | ForEach-Object { $_.ToString('x2') }) } finally { $h.Dispose() }
}

# Pfad zum Anzeigen: »Desktop\…«, »Downloads\…« bzw. »Benutzerordner\…« statt C:\Users\<Name>\…
function Get-FriendlyPath([string]$Path) {
    $best = ''; $bn = ''
    foreach ($kf in @(Get-KnownFolders)) {
        $k = $kf.Path.TrimEnd('\')
        if (($Path -eq $k -or $Path.StartsWith($k + '\', [StringComparison]::OrdinalIgnoreCase)) -and $k.Length -gt $best.Length) { $best = $k; $bn = $kf.Name }
    }
    if ($best) { return $bn + $Path.Substring($best.Length) }
    $up = "$env:USERPROFILE".TrimEnd('\')
    if ($up -and $Path.StartsWith($up + '\', [StringComparison]::OrdinalIgnoreCase)) { return 'Benutzerordner' + $Path.Substring($up.Length) }
    $Path
}

function New-MoveGameFix($Gm, [string]$To) {
    New-Fix "move-game:$($Gm.Path)|$($To):\Spiele" ("Nach $($To):\Spiele verschieben") -Risk medium -Note 'Kopiert das Spiel, prüft die Kopie und legt am alten Ort eine Verknüpfung an – der Launcher merkt keinen Unterschied. Über »Rückgängig« zurückholbar.'
}

# Deinstallieren ohne Rückfragen: Steam/Epic räumt das Tool selbst ab (deren eigene Deinstallation öffnet Dialoge),
# Xbox über das App-Paket, sonst der stille Deinstaller aus der Programmliste.
function Get-GameRemoveFix($Gm) {
    $note = 'Das Spiel wird endgültig gelöscht (zu groß für den Papierkorb) – du kannst es jederzeit neu herunterladen. Spielstände liegen meist in der Cloud oder unter »Dokumente« bzw. »Gespeicherte Spiele« und bleiben erhalten.'
    switch ($Gm.Launcher) {
        'Steam' { if ($Gm.AppId) { return New-Fix "uninstall-game:Steam|$($Gm.AppId)|$($Gm.Path)" 'Deinstallieren' -Risk medium -Note ('Ohne weitere Rückfrage: Steam wird kurz beendet, dann werden Spielordner und Steam-Eintrag entfernt. ' + $note) } }
        'Epic' { return New-Fix "uninstall-game:Epic||$($Gm.Path)" 'Deinstallieren' -Risk medium -Note ('Ohne weitere Rückfrage: der Epic Games Launcher wird kurz beendet, dann werden Spielordner und Epic-Eintrag entfernt. ' + $note) }
        'Xbox' {
            $pk = @(Get-AppxPackage -ErrorAction SilentlyContinue | Where-Object { $_.InstallLocation -and "$($_.InstallLocation)".StartsWith($Gm.Path, [StringComparison]::OrdinalIgnoreCase) } | Select-Object -First 1)
            if ($pk.Count) { return New-Fix "appx-remove:$($pk[0].PackageFullName)" 'Deinstallieren' -Risk medium -Note 'Entfernt das Spiel wie in den Windows-Einstellungen. Über die Xbox-App jederzeit neu installierbar.' }
        }
    }
    $key = "$($Gm.ProgKey)"
    if (-not $key -or $key -match '^Steam App ') { return $null }
    $p = $Sync.Data.Programs | Where-Object { $_.PSChildName -eq $key } | Select-Object -First 1
    if ($p.UninstallString) { return New-Fix "uninstall:$key" 'Deinstallieren' -Risk medium -Note 'Läuft still im Hintergrund, wenn das Spiel es erlaubt – sonst öffnet sich sein Deinstallationsfenster.' }
    $null
}

function Test-StoragePlan {
    $sys = Get-SysLetter
    $vols = @(Get-VolumeCached | Where-Object { $_.DriveLetter -and $_.DriveType -eq 'Fixed' -and $_.Size -gt 20GB })
    $st = @{}
    foreach ($v in $vols) { $dl = "$($v.DriveLetter)".ToUpper(); $st[$dl] = @{ Free = [int64]$v.SizeRemaining; Size = [int64]$v.Size; Rank = (Get-SpeedRank $dl); Start = [int64]$v.SizeRemaining } }
    if (-not $st.ContainsKey($sys)) { return }
    $kn = $script:KindName
    $pct = { param($d) $st[$d].Free / $st[$d].Size }
    # Ziel für das Windows-Laufwerk: mindestens 20 % frei, aber mindestens 40 GB (Updates, Auslagerungsdatei, SSD-Reserve);
    # bei kleinen Laufwerken höchstens 30 % der Größe. Darunter macht der Plan Vorschläge, bis das Ziel erreicht ist.
    $goal = [int64][math]::Min([math]::Max($script:SysFreeGoal * $st[$sys].Size, 40GB), 0.30 * $st[$sys].Size)
    $need = { $st[$sys].Free -lt $goal }
    $sysTight = & $need
    $sysFree = Format-Bytes $st[$sys].Free
    $hasData = @($st.Keys | Where-Object { $_ -ne $sys }).Count -gt 0
    $fast = @(3, 2, 0, 1); $archive = @(1, 0, 2, 3)
    # Ziel: nie das Windows-Laufwerk; erst nach Laufwerksart, dann nach freiem Platz; danach bleiben ≥ 15 % und ≥ 20 GB frei
    $target = {
        param([string]$From, [int64]$Bytes, [int[]]$Ranks)
        foreach ($r in $Ranks) {
            $c = @($st.Keys | Where-Object { $_ -ne $From -and $_ -ne $sys -and $st[$_].Rank -eq $r -and ($st[$_].Free - $Bytes) -gt [math]::Max(20GB, 0.15 * $st[$_].Size) } | Sort-Object { - $st[$_].Free })
            if ($c.Count) { return $c[0] }
        }
        $null
    }
    $move = { param($From, $To, [int64]$B) $st[$From].Free += $B; if ($To) { $st[$To].Free -= $B } }
    $why3 = { param($W, $Wo, $Was) "$W`nWohin: $Wo`nWas passiert: $Was" }
    $ids = New-Object System.Collections.Generic.List[string]
    $kfp = @{}; foreach ($kf in @(Get-KnownFolders)) { $kfp[$kf.Name] = $kf.Path.TrimEnd('\') }

    # 1) Spiele: selten gespielt → deinstallieren empfohlen; aktiv → aufs schnellste Nicht-System-Laufwerk
    foreach ($gm in @($Sync.Data.Games | Sort-Object Bytes -Descending)) {
        $from = $gm.Drive
        if (-not $st.ContainsKey($from) -or $gm.Bytes -lt 1GB) { continue }
        $days = if ($gm.LastPlayed) { [int]((Get-Date) - $gm.LastPlayed).TotalDays } else { $null }
        $instDays = if ($gm.Installed) { [int]((Get-Date) - $gm.Installed).TotalDays } else { 0 }
        $old = ($null -ne $days -and $days -gt $script:OldGameDays) -or ($null -eq $days -and $gm.Never -and $instDays -gt $script:OldGameDays)
        $rm = Get-GameRemoveFix $gm
        $open = New-Fix "open:$($gm.Path)" 'Spielordner öffnen'
        $size = Format-Bytes $gm.Bytes
        $when = if ($null -ne $days) { 'zuletzt gespielt vor {0} Tagen ({1:dd.MM.yyyy})' -f $days, $gm.LastPlayed } elseif ($gm.Never) { 'auf diesem PC noch nie gestartet' } else { 'wann zuletzt gespielt, ließ sich nicht ermitteln' }
        $curTxt = '{0}: ({1}{2})' -f $from, $kn[$st[$from].Rank], $(if ($from -eq $sys) { ', Windows-Laufwerk' } else { '' })
        $det = "{0}`n{1}, {2}, {3}`nLiegt auf {4}" -f $gm.Path, $size, $gm.Launcher, $when, $curTxt
        if ($old -and $rm) {
            $mvTo = $null
            # zweite Wahl »behalten, aber verschieben«: vom Windows-Laufwerk aufs schnellste freie, von der HDD auf SSD, von einer SSD ins Archiv (HDD)
            if ($hasData) { $mvTo = & $target $from $gm.Bytes $(if ($from -eq $sys) { $fast } elseif ($st[$from].Rank -eq 1) { @(3, 2) } else { @(1) }) }
            $fx = @($rm); if ($mvTo) { $fx += New-MoveGameFix $gm $mvTo }; $fx += $open
            $id = "game-old-$($gm.Name)"; $ids.Add($id)
            & $move $from $null $gm.Bytes
            $title = if ($null -ne $days) { '»{0}« seit {1} Tagen nicht gespielt ({2})' -f $gm.Name, $days, $size } else { '»{0}« seit der Installation vor {1} Tagen nie gespielt ({2})' -f $gm.Name, $instDays, $size }
            $alt = if ($mvTo) { " Lieber behalten? Dann statt »Deinstallieren« »Nach $($mvTo):\Spiele verschieben« wählen." } else { '' }
            Add-Finding storage $id $title 'low' $det (& $why3 ('Seit über 3 Monaten nicht gespielt, belegt aber {0} auf {1}.' -f $size, $curTxt) 'nirgendwohin – das Spiel wird entfernt.' ('Spielordner und Launcher-Eintrag werden gelöscht, ohne weitere Fenster. Neu herunterladen geht jederzeit; Spielstände liegen meist in der Cloud.' + $alt)) $fx $gm.Bytes -Icon $gm.Icon
            continue
        }
        if (-not $hasData -or -not ($from -eq $sys -or $st[$from].Rank -eq 1)) { continue }
        $to = & $target $from $gm.Bytes $(if ($from -eq $sys) { $fast } else { @(3, 2) })   # von der Festplatte nur auf etwas Schnelleres
        if (-not $to) { continue }
        & $move $from $to $gm.Bytes
        $id = "plan-game-$($gm.Name)"; $ids.Add($id)
        $w = if ($from -eq $sys) { 'Spiele gehören nicht aufs Windows-Laufwerk {0}: – dort fehlt sonst Platz für Updates und Auslagerungsdatei, und große Spiel-Updates füllen es schnell ({1}).' -f $sys, $when } else { 'Das Spiel liegt auf einer Festplatte ({0}:) und lädt dort langsam ({1}).' -f $from, $when }
        $wo = switch ($st[$to].Rank) {
            3 { '{0}: (NVMe-SSD) – das schnellste Laufwerk, kurze Ladezeiten.' -f $to }
            2 { '{0}: (SSD) – schnell, kurze Ladezeiten.' -f $to }
            1 { '{0}: (Festplatte) – nur als Notlösung, weil keine andere SSD Platz hat. Lädt langsamer, ist aber voll spielbar.' -f $to }
            default { '{0}: – ein weiteres Laufwerk mit genug Platz.' -f $to }
        }
        $was = 'Das Tool kopiert das Spiel, prüft die Kopie und legt am alten Ort eine Verknüpfung an – der Launcher merkt keinen Unterschied. Über »Rückgängig« zurückholbar.'
        if ($rm) { $was += ' Spielst du es nicht mehr? Dann statt »Verschieben« »Deinstallieren« wählen.' }
        $fx = @(New-MoveGameFix $gm $to); if ($rm) { $fx += $rm }; $fx += $open
        $sev = if ($from -eq $sys -and $sysTight) { 'medium' } else { 'low' }
        Add-Finding storage $id ('»{0}« ({1}) von {2}: nach {3}: verschieben' -f $gm.Name, $size, $from, $to) $sev $det (& $why3 $w $wo $was) $fx $gm.Bytes -Icon $gm.Icon
    }

    # 2) Hängende Steam-Downloads
    $names = @{}; foreach ($g in @($Sync.Data.Games)) { if ($g.AppId) { $names["$($g.AppId)"] = $g.Name } }
    $libs = @($Sync.Data.Games | Where-Object Launcher -eq 'Steam' | ForEach-Object { $_.Path -replace '\\steamapps\\common\\.*$', '' } | Select-Object -Unique)
    foreach ($lib in $libs) {
        foreach ($d in @(Get-ChildItem (Join-Path $lib 'steamapps\downloading') -Directory -ErrorAction SilentlyContinue)) {
            $s = Get-DirStats $d.FullName
            $last = (Get-ChildItem -LiteralPath $d.FullName -Recurse -File -ErrorAction SilentlyContinue | Measure-Object LastWriteTime -Maximum).Maximum
            if ($s.Bytes -lt 1GB -or ($last -and $last -gt (Get-Date).AddDays(-3))) { continue }
            $n = if ($names[$d.Name]) { $names[$d.Name] } else { "App $($d.Name)" }
            $id = "plan-dl-$($d.Name)"; $ids.Add($id)
            $dl = $lib.Substring(0, 1).ToUpper(); if ($st.ContainsKey($dl)) { $st[$dl].Free += $s.Bytes }
            Add-Finding storage $id ("Abgebrochener Steam-Download »{0}« ({1})" -f $n, (Format-Bytes $s.Bytes)) 'low' ("{0}`nZuletzt geändert: {1:dd.MM.yyyy}" -f $d.FullName, $last) 'Ein Update, das seit Tagen nicht weiterläuft. Löschen ist sicher – Steam lädt es bei Bedarf neu.' @(New-Fix "steam-dl-clean:$($d.FullName)" 'Download-Reste löschen' -Note 'Entfernt nur den halbfertigen Download, das Spiel bleibt.') $s.Bytes -Icon $d.FullName
        }
    }

    # 3) Große Einzelstücke (auch auf Desktop und in Downloads) statt ganzer Benutzerordner – bis das Ziel erreicht ist,
    #    sehr große Brocken (ab 10 GB) immer: große Datenmengen gehören nicht aufs Windows-Laufwerk
    if ($hasData) {
        $prof = "$env:USERPROFILE".TrimEnd('\')
        $gameRoots = @($Sync.Data.Games | ForEach-Object { $_.Path.ToLower() + '\' })
        $extKind = @{}
        foreach ($e in '.mp4', '.mkv', '.mov', '.avi', '.wmv', '.m2ts', '.mts', '.ts', '.webm', '.flv') { $extKind[$e] = 'Video' }
        foreach ($e in '.zip', '.rar', '.7z', '.tar', '.gz', '.bz2', '.xz') { $extKind[$e] = 'Archiv' }
        foreach ($e in '.iso', '.img', '.vhd', '.vhdx', '.vmdk', '.wim', '.esd', '.dmg') { $extKind[$e] = 'Abbild' }
        foreach ($e in '.exe', '.msi') { $extKind[$e] = 'Installer' }
        $cand = New-Object System.Collections.Generic.List[object]
        foreach ($b in @($Sync.Data.BigFiles)) {
            $p = "$($b.Path)"
            if (-not $p -or $p.Substring(0, 1).ToUpper() -ne $sys -or -not $p.StartsWith($prof + '\', [StringComparison]::OrdinalIgnoreCase)) { continue }
            if ($p -match '(?i)\\AppData\\|\\OneDrive[^\\]*\\|\\\.') { continue }   # Programmdaten, Cloud-Ordner, Werkzeug-Ordner (.android, .gradle …)
            $pl = $p.ToLower(); if (@($gameRoots | Where-Object { $pl.StartsWith($_) }).Count) { continue }
            $ext = [IO.Path]::GetExtension($p).ToLower(); $k = $extKind[$ext]
            if (-not $k) { continue }
            if ($k -eq 'Installer' -and $b.Date -gt (Get-Date).AddDays(-30)) { continue }
            # Auf dem Desktop liegt, woran man gerade arbeitet: in den letzten 30 Tagen Geändertes bleibt dort
            if ($kfp.Desktop -and $p.StartsWith($kfp.Desktop + '\', [StringComparison]::OrdinalIgnoreCase) -and $b.Date -gt (Get-Date).AddDays(-30)) { continue }
            # Alte Installer/Archive direkt in Downloads bietet »Downloads aufräumen« zum Löschen an – nicht doppelt
            if ($kfp.Downloads -and $p.StartsWith($kfp.Downloads + '\', [StringComparison]::OrdinalIgnoreCase) -and $p.Substring($kfp.Downloads.Length + 1) -notmatch '\\' -and $ext -in '.exe', '.msi', '.iso', '.zip', '.rar', '.7z' -and $b.Date -lt (Get-Date).AddDays(-30)) { continue }
            $cand.Add([pscustomobject]@{ Path = $p; Bytes = [int64]$b.Bytes; Kind = $k; Dir = $false })
        }
        if ($kfp.Desktop -and $kfp.Desktop.Substring(0, 1).ToUpper() -eq $sys) {
            foreach ($d in @(Get-ChildItem -LiteralPath $kfp.Desktop -Directory -Force -ErrorAction SilentlyContinue | Where-Object { -not ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) })) {
                if ($gameRoots -contains ($d.FullName.ToLower() + '\')) { continue }
                if ($d.LastWriteTime -gt (Get-Date).AddDays(-30)) { continue }   # gerade in Benutzung
                $s = Get-DirStats $d.FullName
                if ($s.Bytes -ge 2GB) { $cand.Add([pscustomobject]@{ Path = $d.FullName; Bytes = [int64]$s.Bytes; Kind = 'Ordner'; Dir = $true }) }
            }
        }
        $what = @{ Video = 'Ein großes Video'; Archiv = 'Ein großes Archiv'; Abbild = 'Ein Datenträger-Abbild (ISO/VM)'; Installer = 'Ein alter Installer'; Ordner = 'Ein großer Ordner' }
        $n = 0
        foreach ($c in @($cand | Sort-Object Bytes -Descending)) {
            if ($n -ge 12) { break }
            if (-not (& $need) -and $c.Bytes -lt $script:BigAlwaysMove) { continue }   # Ziel erreicht: nur noch sehr große Brocken vorschlagen
            $cp = $c.Path
            if (@($cand | Where-Object { $_.Dir -and $cp.StartsWith($_.Path + '\', [StringComparison]::OrdinalIgnoreCase) }).Count) { continue }
            $to = & $target $sys $c.Bytes $(if ($c.Kind -eq 'Ordner') { @(2, 0, 1, 3) } else { $archive })
            if (-not $to) { continue }
            & $move $sys $to $c.Bytes
            $origin = 'Sonstiges'; foreach ($k in $kfp.Keys) { if ($cp.StartsWith($kfp[$k] + '\', [StringComparison]::OrdinalIgnoreCase)) { $origin = $k } }
            $destDir = "$($to):\Ausgelagert\$origin"
            $id = 'big-' + (Get-ShortHash $cp); $ids.Add($id)
            # Verknüpfung nur, wenn die Quelle auf dem Desktop liegt (dort sucht man das Element sichtbar) – sonst keine
            $leaf = Split-Path $cp -Leaf
            $onDesk = $origin -eq 'Desktop' -and (Split-Path $cp -Parent).TrimEnd('\') -ieq $kfp.Desktop   # wie Move-DataItem: nur direkt auf dem Desktop
            $lnkTxt = if ($onDesk) { "Ja – »$leaf« bleibt als Verknüpfung auf dem Desktop, damit du es dort weiter findest." } else { "Nein – nicht nötig, außerhalb des Desktops sucht man es nicht per Blick. Du findest es unter $destDir." }
            $was = 'Das Tool kopiert {0}, prüft die Kopie und löscht erst dann das Original. Verknüpfung: {1} Über »Rückgängig« zurückholbar.' -f $(if ($c.Dir) { 'den Ordner' } else { 'die Datei' }), $lnkTxt
            $wo = if ($st[$to].Rank -eq 1) { '{0} ({1}) – für Dinge, die man selten öffnet, reicht eine Festplatte.' -f $destDir, $kn[1] } else { '{0} ({1}).' -f $destDir, $kn[$st[$to].Rank] }
            $w = '{0} belegt Platz auf dem vollen Windows-Laufwerk {1}:.' -f $what[$c.Kind], $sys
            $vonNach = "Von: {0}`nNach: {1}\{2}`nVerknüpfung: {3}" -f (Get-FriendlyPath $cp), $destDir, $leaf, $(if ($onDesk) { 'ja, auf dem Desktop' } else { 'keine' })
            Add-Finding storage $id ('»{0}« ({1}) → {2}:' -f $leaf, (Format-Bytes $c.Bytes), $to) 'low' $vonNach (& $why3 $w $wo $was) @(
                (New-Fix "move-item:$cp|$destDir" "Nach $destDir verschieben" -Risk medium -Note ('Von {0} nach {1}. {2}' -f (Get-FriendlyPath (Split-Path $cp)), $destDir, $(if ($onDesk) { 'Auf dem Desktop bleibt eine Verknüpfung.' } else { 'Keine Verknüpfung.' }))),
                (New-Fix "open:$(Split-Path $cp)" 'Ordner öffnen')) $c.Bytes -Icon $cp
            $n++
        }
    }

    # 4) Ganze persönliche Ordner (Dokumente/Bilder/Videos/Musik) – nur, wenn Spiele und Einzelstücke für das Ziel nicht reichen
    $kfPref = [ordered]@{ Videos = $archive; Musik = $archive; Bilder = $archive; Dokumente = @(2, 3, 0, 1) }
    if ($hasData -and (& $need)) {
        foreach ($kf in @(Get-KnownFolders | Where-Object { $kfPref.Contains($_.Name) -and $_.Path.Substring(0, 1).ToUpper() -eq $sys })) {
            if (-not (& $need)) { break }
            $s = Get-DirStats $kf.Path
            if ($s.Bytes -lt 1GB) { continue }
            $to = & $target $sys $s.Bytes $kfPref[$kf.Name]
            if (-not $to) { continue }
            & $move $sys $to $s.Bytes
            $id = "plan-kf-$($kf.Name)"; $ids.Add($id)
            $dest = "$($to):\$env:USERNAME"
            $wo = if ($st[$to].Rank -eq 1) { '{0}: ({1}) – für Fotos, Videos und Musik reicht eine Festplatte völlig.' -f $to, $kn[1] } else { '{0}: ({1}) – genauso schnell wie bisher.' -f $to, $kn[$st[$to].Rank] }
            Add-Finding storage $id ("»{0}« ({1}) nach {2}: verschieben" -f $kf.Name, (Format-Bytes $s.Bytes), $to) 'low' ("Pfad: {0}`n{1:N0} Dateien" -f $kf.Path, $s.Files) `
            (& $why3 ('Das Windows-Laufwerk {0}: ist knapp ({1} frei) und sollte Windows und Programmen vorbehalten sein.' -f $sys, $sysFree) $wo 'Das Tool kopiert den Ordner, prüft die Kopie und stellt Windows um. Explorer, Speichern-Dialoge und Programme finden ihn danach automatisch am neuen Ort.') @(
                New-Fix "move-folder:$($kf.Name)|$dest" ("Nach $dest\$($kf.Name) verschieben") -Risk medium -Note 'Kopiert alles, prüft die Kopie und stellt Windows um. Der Explorer startet dabei kurz neu.') $s.Bytes -Icon $kf.Path
        }
    }

    # Ziel-Bilanz für das Windows-Laufwerk
    $sz = $st[$sys].Size; $p0 = [math]::Round(100 * $st[$sys].Start / $sz); $p1 = [math]::Round(100 * $st[$sys].Free / $sz)
    $goalTxt = 'Ziel für {0}: mindestens {1} frei ({2} % – darunter werden SSDs langsamer und Windows-Updates können scheitern).' -f $sys, (Format-Bytes $goal), [math]::Round(100 * $goal / $sz)
    $short = $goal - $st[$sys].Free
    $more = 'Weitere Möglichkeiten: Datenmüll löschen, ungenutzte Programme deinstallieren, selten gespielte Spiele entfernen, Ruhezustand ausschalten (spart so viel wie der Arbeitsspeicher groß ist)' + $(if ($hasData) { '.' } else { ' – oder ein zweites Laufwerk einbauen, auf das Spiele und große Daten umziehen können.' })
    if (-not $ids.Count) {
        if ($short -le 0) { return }
        Add-Finding storage plan ('{0}: hat nur {1} % frei – Ziel sind {2} %' -f $sys, $p0, [math]::Round(100 * $goal / $sz)) $(if ($p0 -lt 10) { 'high' } else { 'medium' }) ("{0}`nJetzt: {1} frei ({2} %). Es fehlen {3}." -f $goalTxt, (Format-Bytes $st[$sys].Start), $p0, (Format-Bytes $short)) $more
        return
    }
    $Sync.Data.PlanIds = @($ids)
    $lines = foreach ($k in ($st.Keys | Sort-Object)) {
        '{0}:  {1,-16} {2,9} frei  →  {3,9} frei{4}' -f $k, $kn[$st[$k].Rank], (Format-Bytes $st[$k].Start), (Format-Bytes $st[$k].Free), $(if ($k -eq $sys) { '  (Windows)' } else { '' })
    }
    $gain = (($st.Values | Where-Object { $_.Free -gt $_.Start } | ForEach-Object { $_.Free - $_.Start }) | Measure-Object -Sum).Sum
    $reach = if ($short -le 0) { 'Mit allen Schritten ist das Ziel erreicht.' } else { 'Mit allen Schritten fehlen noch {0}. {1}' -f (Format-Bytes $short), $more }
    $det = "{0}`n{1}: jetzt {2} frei ({3} %) → nach dem Plan {4} frei ({5} %). {6}`n`n{7}" -f $goalTxt, $sys, (Format-Bytes $st[$sys].Start), $p0, (Format-Bytes $st[$sys].Free), $p1, $reach, ($lines -join "`n")
    Add-Finding storage plan ("Speicher-Plan: {0} Schritte, {1} frei geräumt – {2}: kommt auf {3} % frei (Ziel {4} %)" -f $ids.Count, (Format-Bytes $gain), $sys, $p1, [math]::Round(100 * $goal / $sz)) 'info' $det 'Reihenfolge: zuerst Spiele vom Windows-Laufwerk, dann große Einzeldateien, ganze Ordner nur, wenn es sonst nicht reicht. Windows und normale Programme bleiben auf C: – dort sind sie am schnellsten und Updates funktionieren zuverlässig.'
}
