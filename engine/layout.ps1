# Laufwerks-Aufteilung, Spiele, Programmnutzung, Updates

# 3 = NVMe, 2 = SSD, 1 = erkannte HDD, 0 = unbekannt (z. B. NVMe hinter RAID/RST – darf nicht als HDD gelten)
function Get-SpeedRank([string]$Letter) {
    $m = $Sync.Data.Media[$Letter]
    if (-not $m) { return 0 }
    switch ($m.kind) { 'NVMe-SSD' { 3 } 'SSD' { 2 } 'HDD' { 1 } default { 0 } }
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
    $since = $null
    if ($pf.Count) {
        $since = (Get-CimInstance Win32_OperatingSystem).InstallDate
        if ($pf.Count -ge 1000) { $since = ($pf | Measure-Object LastWriteTime -Minimum).Minimum }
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
    $exes = @(Get-ChildItem -LiteralPath $Path -Filter *.exe -Recurse -Depth 2 -File -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -notmatch '(?i)unins|setup|install|update|crash|report|redist|vc_|dxsetup|helper|elevat|service|cef|bugsplat|7z|ffmpeg' } | Select-Object -First 80)
    $last = $null
    foreach ($e in $exes) { $t = $Sync.Data.LastRun[$e.Name.ToLower()]; if ($t -and (-not $last -or $t -gt $last)) { $last = $t } }
    [pscustomobject]@{ Last = $last; ExeCount = $exes.Count }
}

# ---------------------------------------------------------------- Spiele finden
function Get-Games {
    $games = New-Object System.Collections.Generic.List[object]
    $seen = @{}
    $Sync.Data.SteamLast = @{}
    $add = {
        param($Name, $Launcher, $Path, [int64]$Bytes, $LastPlayed, $AppId = $null, [bool]$Never = $false)
        if (-not $Path -or -not (Test-Path -LiteralPath $Path)) { return }
        $key = $Path.TrimEnd('\').ToLower()
        if ($seen.ContainsKey($key)) { return }
        $seen[$key] = $true
        if ($Bytes -le 0) { $Bytes = (Get-DirStats $Path).Bytes }
        if ($Bytes -lt 500MB) { return }
        if (-not $LastPlayed) { $LastPlayed = (Get-FolderLastRun $Path).Last }
        $games.Add([pscustomobject]@{ Name = $Name; Launcher = $Launcher; Path = $Path; Drive = $Path.Substring(0, 1).ToUpper(); Bytes = $Bytes; LastPlayed = $LastPlayed; AppId = $AppId; Never = $Never })
    }
    # Steam
    $steam = Get-RegValue 'HKCU:\Software\Valve\Steam' 'SteamPath'
    if ($steam) {
        $steam = $steam -replace '/', '\'
        $libs = @($steam)
        $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
        if (Test-Path $vdf) { $libs += [regex]::Matches((Get-Content $vdf -Raw -Encoding UTF8), '"path"\s+"([^"]+)"') | ForEach-Object { $_.Groups[1].Value -replace '\\\\', '\' } }
        foreach ($lib in ($libs | Select-Object -Unique)) {
            foreach ($acf in @(Get-ChildItem (Join-Path $lib 'steamapps') -Filter 'appmanifest_*.acf' -ErrorAction SilentlyContinue)) {
                $t = Get-Content $acf.FullName -Raw -Encoding UTF8
                $v = @{}; foreach ($mm in [regex]::Matches($t, '"(\w+)"\s+"([^"]*)"')) { if (-not $v.ContainsKey($mm.Groups[1].Value)) { $v[$mm.Groups[1].Value] = $mm.Groups[2].Value } }
                if ($v.appid) { $Sync.Data.SteamLast["$($v.appid)"] = $(if ($v.LastPlayed -match '^\d+$') { [int64]$v.LastPlayed } else { 0 }) }
                if ($v.name -match 'Redistributable|Steam Linux Runtime|Proton|Steamworks|Wallpaper Engine|SteamVR|Source SDK|Dedicated Server|Soundtrack|Benchmark') { continue }
                $lp = $null; if ($v.LastPlayed -match '^\d+$' -and [int64]$v.LastPlayed -gt 0) { $lp = [DateTimeOffset]::FromUnixTimeSeconds([int64]$v.LastPlayed).LocalDateTime }
                $sz = 0; if ($v.SizeOnDisk -match '^\d+$') { $sz = [int64]$v.SizeOnDisk }
                & $add $v.name 'Steam' (Join-Path $lib "steamapps\common\$($v.installdir)") $sz $lp $v.appid (-not $lp)
            }
        }
    }
    # Epic
    foreach ($it in @(Get-ChildItem "$env:ProgramData\Epic\EpicGamesLauncher\Data\Manifests" -Filter *.item -ErrorAction SilentlyContinue)) {
        try { $j = Get-Content $it.FullName -Raw -Encoding UTF8 | ConvertFrom-Json; & $add $j.DisplayName 'Epic' $j.InstallLocation ([int64]$j.InstallSize) $null } catch {}
    }
    # Weitere Spiele über die Installationsliste
    $pub = 'Riot Games|Pearl Abyss|Blizzard|Ubisoft|Electronic Arts|Rockstar|CD PROJEKT|GOG|Bethesda|Square Enix|BANDAI|Kakao|Smilegate|Grinding Gear|Wargaming|HoYoverse|miHoYo|KRAFTON|Gaijin|Mojang|Activision|NCSOFT|Nexon|Gameforge|Valve|Digital Extremes|Amazon Games|Gearbox|2K|SEGA|Capcom|KONAMI|Paradox'
    $names = 'Black Desert|Fortnite|League of Legends|VALORANT|Minecraft|Genshin|Honkai|Zenless|Lost Ark|Path of Exile|Warframe|World of Warcraft|Diablo|Overwatch|Call of Duty|Battlefield|FIFA|EA SPORTS|GTA|Grand Theft Auto|Red Dead|Cyberpunk|Witcher|Elden Ring|Apex'
    foreach ($p in @($Sync.Data.Programs)) {
        if (-not $p.InstallLocation) { continue }
        if (($p.Publisher -match $pub -or $p.DisplayName -match $names) -and $p.DisplayName -notmatch '(?i)launcher|battle\.net$|^ea app|ubisoft connect|client$|anti-?cheat|vanguard|redistributable|update') {
            $sz = 0; if ($p.EstimatedSize) { $sz = [int64]$p.EstimatedSize * 1KB }
            & $add $p.DisplayName 'Installiert' ($p.InstallLocation.Trim('"')) $sz $null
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
    if ((Get-SpeedRank 'C') -eq 1 -and @($vols | Where-Object { (Get-SpeedRank "$($_.DriveLetter)") -ge 2 }).Count) {
        Add-Finding storage win-hdd 'Windows liegt auf einer Festplatte (HDD), obwohl eine SSD vorhanden ist' 'high' '' 'Größter Geschwindigkeitsgewinn überhaupt: Windows auf die SSD klonen (z. B. Macrium Reflect) oder neu installieren.'
    }

    # Regel 2/3/4: Spiele richtig platzieren
    $vinfo = @{}; foreach ($v in $vols) { $vinfo["$($v.DriveLetter)"] = @{ Free = [int64]$v.SizeRemaining; Size = [int64]$v.Size; Rank = (Get-SpeedRank "$($v.DriveLetter)") } }
    $cTight = ($vinfo['C'].Free / $vinfo['C'].Size) -lt 0.25
    foreach ($gm in ($games | Sort-Object Bytes -Descending)) {
        $cur = $vinfo[$gm.Drive]; if (-not $cur) { continue }
        $days = if ($gm.LastPlayed) { [int]((Get-Date) - $gm.LastPlayed).TotalDays } else { $null }
        $target = $vinfo.GetEnumerator() | Where-Object { $_.Key -ne $gm.Drive -and $_.Value.Free -gt ($gm.Bytes + 30GB) -and (($_.Value.Free - $gm.Bytes) / $_.Value.Size) -gt 0.15 } |
            Sort-Object @{ e = { $_.Value.Rank }; Descending = $true }, @{ e = { $_.Value.Free }; Descending = $true } | Select-Object -First 1
        $how = switch ($gm.Launcher) {
            'Steam' { 'Steam → Einstellungen → Speicher → Laufwerk hinzufügen, dann das Spiel auswählen → »Verschieben«.' }
            'Epic' { 'Epic kann nicht verschieben: Ordner manuell kopieren, Spiel deinstallieren, am neuen Ort »installieren« wählen und auf den kopierten Ordner zeigen (Epic prüft dann nur).' }
            'Xbox' { 'Einstellungen → Apps → Installierte Apps → Spiel → »Verschieben«.' }
            default { 'Über den Launcher des Spiels deinstallieren und auf dem Ziel-Laufwerk neu installieren (bei manchen Launchern: Ordner verschieben und im Launcher neu zuordnen).' }
        }
        $fx = @()
        if ($gm.Launcher -eq 'Steam') { $fx += New-Fix 'open:steam://open/console' 'Steam öffnen' }
        $fx += New-Fix "open:$($gm.Path)" 'Spielordner öffnen'
        $lp = if ($days -ne $null) { "zuletzt gespielt vor $days Tagen" } else { 'zuletzt gespielt: unbekannt' }
        $det = "{0}`n{1}, {2}, {3}" -f $gm.Path, (Format-Bytes $gm.Bytes), $gm.Launcher, $lp
        # Verschieben übernimmt das Tool selbst (Kopie + Verknüpfung, rückgängig machbar) statt nur Anleitung
        $mv = if ($target) { New-Fix "move-game:$($gm.Path)|$($target.Key):\Spiele" ("Nach $($target.Key):\Spiele verschieben") -Risk medium -Note 'Kopiert das Spiel, prüft die Kopie und legt am alten Ort eine Verknüpfung an – der Launcher merkt keinen Unterschied. Über »Rückgängig« zurückholbar.' }
        if ($gm.Drive -eq 'C' -and $cTight -and $target -and $target.Value.Rank -ge 2) {
            Add-Finding storage "game-c-$($gm.Name)" ("Spiel »{0}« ({1}) liegt auf C: – besser auf {2}:" -f $gm.Name, (Format-Bytes $gm.Bytes), $target.Key) 'medium' $det ("C: ist knapp und gehört Windows. Auf {0}: ({1}) ist Platz und es ist genauso schnell. {2}" -f $target.Key, $media[$target.Key].kind, $how) (@($mv) + $fx) $gm.Bytes
        }
        elseif ($cur.Rank -eq 1 -and $target -and $target.Value.Rank -ge 2) {
            $sev = if ($days -ne $null -and $days -le 60) { 'medium' } else { 'low' }
            Add-Finding storage "game-hdd-$($gm.Name)" ("Spiel »{0}« liegt auf der langsamen Festplatte {1}:" -f $gm.Name, $gm.Drive) $sev $det ("Auf der SSD {0}: lädt es deutlich schneller. {1}" -f $target.Key, $how) (@($mv) + $fx) $gm.Bytes
        }
        if ($days -ne $null -and $days -gt 180 -and $gm.Bytes -gt 10GB) {
            Add-Finding storage "game-old-$($gm.Name)" ("Spiel »{0}« seit {1} Tagen nicht gespielt ({2})" -f $gm.Name, $days, (Format-Bytes $gm.Bytes)) 'low' $det 'Deinstallieren (Spielstände liegen meist in der Cloud) oder auf die HDD auslagern, um SSD-Platz frei zu machen.' $fx $gm.Bytes
        }
    }

    # Regel 5: Mediendateien auf schneller SSD, während HDD leer ist
    $hdd = $vinfo.GetEnumerator() | Where-Object { $_.Value.Rank -eq 1 -and $_.Value.Free -gt 100GB } | Select-Object -First 1
    if ($hdd) {
        $media2 = 0; $where = @()
        foreach ($n in 'Videos', 'Bilder', 'Musik') { $p = $usr[$n]; if ($p -and (Get-SpeedRank $p.Substring(0, 1)) -ge 2) { $s = (Get-DirStats $p).Bytes; if ($s -gt 1GB) { $media2 += $s; $where += "$n ($(Format-Bytes $s)): $p" } } }
        if ($media2 -gt 10GB) {
            Add-Finding storage media-ssd ("Fotos/Videos/Musik ({0}) liegen auf der SSD" -f (Format-Bytes $media2)) 'low' ($where -join "`n") ("Für Medien reicht die HDD {0}: völlig – SSD-Platz ist für Spiele/Programme wertvoller. Ordner über Eigenschaften → Pfad verschieben." -f $hdd.Key)
        }
    }

    # Regel 6: Ungleich verteilt
    foreach ($e in $vinfo.GetEnumerator()) {
        $freePct = $e.Value.Free / $e.Value.Size
        if ($freePct -gt 0.8 -and $e.Value.Size -gt 200GB) {
            $tight = @($vinfo.GetEnumerator() | Where-Object { $_.Key -ne $e.Key -and ($_.Value.Free / $_.Value.Size) -lt 0.2 } | ForEach-Object { "$($_.Key):" })
            if ($tight.Count) {
                $note = if ($e.Value.Rank -eq 1) { ' Da es eine HDD ist: gut für Archiv, Fotos, Videos, Backups und selten gespielte Spiele.' } else { ' Ideal für Spiele.' }
                Add-Finding storage "unused-$($e.Key)" ("{0}: ist fast leer ({1} frei), während {2} knapp ist" -f $e.Key, (Format-Bytes $e.Value.Free), ($tight -join ', ')) 'medium' '' ("Platz besser verteilen.$note")
            }
        }
    }
    Test-StoragePlan
}

# ---------------------------------------------------------------- Ungenutzte Programme
function Test-ProgramUsage {
    Get-LastRunMap
    $since = $Sync.Data.LastRunSince
    $skip = '(?i)Visual C\+\+|Redistributable|Runtime|\.NET|SDK|Driver|Treiber|NVIDIA|AMD Software|Radeon|Intel|Realtek|Windows|Microsoft Update|WebView|Microsoft Edge|Office|Microsoft 365|Java|Python|Git$|Node\.js|PowerShell|Visual Studio|Steam$|Epic Games Launcher|DirectX|PhysX|Vulkan|OpenAL|Chipset|Bonjour|Anti-?Cheat|Vanguard|Kit|Tools for|Language|Sprach|Teams Machine|Update Health|Launcher Prerequisites|Click-to-Run'
    $gamePaths = @($Sync.Data.Games | ForEach-Object { $_.Path.ToLower().TrimEnd('\') })
    $unused = New-Object System.Collections.Generic.List[object]
    foreach ($p in @($Sync.Data.Programs)) {
        if (-not $p.InstallLocation -or $p.DisplayName -match $skip) { continue }
        $loc = $p.InstallLocation.Trim('"').TrimEnd('\')
        if (-not (Test-Path -LiteralPath $loc) -or $loc.Length -lt 6) { continue }
        if ($gamePaths -contains $loc.ToLower()) { continue }
        if ($loc -match '(?i)^[A-Z]:\\(Windows|Program Files( \(x86\))?|ProgramData)$') { continue }
        $inst = $null
        if ($p.InstallDate -match '^(\d{4})(\d{2})(\d{2})$') { try { $inst = Get-Date -Year $matches[1] -Month $matches[2] -Day $matches[3] } catch {} }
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
        if ($days -eq $null -and -not $since) { continue }
        $sz = if ($p.EstimatedSize) { [int64]$p.EstimatedSize * 1KB } else { (Get-DirStats $loc).Bytes }
        $unused.Add([pscustomobject]@{ P = $p; Days = $days; Bytes = $sz; Inst = $inst })
    }
    if (-not $unused.Count) {
        if ($since) { Add-Finding software unused 'Keine lange ungenutzten Programme gefunden' 'ok' } else { Add-Finding software unused 'Programmnutzung nur eingeschränkt prüfbar' 'info' '' 'Mit Adminrechten wertet das Tool die Windows-Startprotokolle (Prefetch) aus.' }
        return
    }
    $sinceTxt = if ($since) { 'seit {0:dd.MM.yyyy}' -f $since } else { 'im erfassten Zeitraum' }
    $sum = ($unused | Measure-Object Bytes -Sum).Sum
    Add-Finding software unused ("{0} Programme seit über 6 Monaten nicht benutzt ({1})" -f $unused.Count, (Format-Bytes $sum)) $(if ($unused.Count -gt 10) { 'medium' } else { 'low' }) (($unused | Sort-Object Bytes -Descending | ForEach-Object {
                $u = if ($_.Days -ne $null) { "zuletzt vor $($_.Days) Tagen" } else { "nie gestartet $sinceTxt" }
                '{0,9}  {1}  ({2})' -f (Format-Bytes $_.Bytes), $_.P.DisplayName, $u
            }) -join "`n") 'Ermittelt aus den Windows-Startprotokollen. Was du nicht mehr brauchst, deinstallieren – jedes Programm bringt Updater, Dienste und Sicherheitslücken mit.' $null $sum
    foreach ($u in ($unused | Sort-Object Bytes -Descending)) {
        $txt = if ($u.Days -ne $null) { "zuletzt vor $($u.Days) Tagen benutzt" } else { "nie gestartet $sinceTxt" }
        $fx = @(); if ($u.P.UninstallString) { $fx = @(New-Fix "uninstall:$($u.P.PSChildName)" 'Deinstallieren' -Confirm -Note 'Läuft still im Hintergrund, wenn das Programm es erlaubt – sonst öffnet sich sein Deinstallationsfenster.') }
        Add-Finding software "unused-$($u.P.PSChildName)" ("Ungenutzt: {0} – {1}" -f $u.P.DisplayName, $txt) $(if ($u.Bytes -gt 1GB) { 'low' } else { 'info' }) ("{0}`nInstalliert: {1:dd.MM.yyyy}, Größe {2}, Herausgeber: {3}" -f $u.P.InstallLocation, $u.Inst, (Format-Bytes $u.Bytes), $u.P.Publisher) '' $fx $u.Bytes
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

function Get-WingetUpgrades {
    $wg = Get-WingetPath
    if (-not $wg) { return $null }
    $raw = & $wg upgrade --include-unknown --accept-source-agreements --disable-interactivity 2>$null
    $lines = @($raw | ForEach-Object { ($_ -split "`r")[-1] } | Where-Object { $_.Trim() })
    $h = -1
    for ($i = 0; $i -lt $lines.Count - 1; $i++) { if ($lines[$i] -match '(?i)\bID\b' -and $lines[$i] -match '(?i)\bVersion\b' -and $lines[$i + 1] -match '^-{10,}') { $h = $i; break } }
    if ($h -lt 0) { return @() }
    $hdr = $lines[$h]
    $starts = @([regex]::Matches($hdr, '\S+') | ForEach-Object Index)
    $out = New-Object System.Collections.Generic.List[object]
    for ($i = $h + 2; $i -lt $lines.Count; $i++) {
        $l = $lines[$i]
        if ($l.Length -lt $starts[3] -or $l -match '^\d+\s' -or $l -match '^-{5,}') { break }
        $col = { param($n) $s = $starts[$n]; $e = if ($n + 1 -lt $starts.Count) { $starts[$n + 1] } else { $l.Length }; if ($s -ge $l.Length) { '' } else { $l.Substring($s, [math]::Min($e, $l.Length) - $s).Trim() } }
        $out.Add([pscustomobject]@{ Name = (& $col 0); Id = (& $col 1); Version = (& $col 2); Available = (& $col 3) })
    }
    $out
}

function Test-ProgramUpdates {
    Set-ScanProgress $Sync.Progress 'Suche nach Programm-Updates (winget) …'
    $u = Get-WingetUpgrades
    if ($null -eq $u) { Add-Finding software updates 'Programm-Updates nicht prüfbar (winget fehlt)' 'info' '' '»App-Installer« aus dem Microsoft Store installieren, dann kann das Tool Programme aktualisieren.'; return }
    $u = @($u | Where-Object { $_.Id })
    if (-not $u.Count) { Add-Finding software updates 'Alle Programme sind aktuell (laut winget)' 'ok'; return }
    $sev = if ($u.Count -gt 8) { 'medium' } else { 'low' }
    Add-Finding software updates "$($u.Count) Programme haben Updates" $sev (($u | ForEach-Object { '{0}  {1} → {2}' -f $_.Name, $_.Version, $_.Available }) -join "`n") 'Aktuelle Programme schließen Sicherheitslücken und Fehler. Einzeln unten oder alle auf einmal aktualisieren.' @(New-Fix 'winget-all' 'Alle Programme aktualisieren' -Risk medium -Confirm -Note 'Kann länger dauern. Offene Programme vorher schließen – manche Installer starten Programme neu.')
    foreach ($x in $u) {
        Add-Finding software "upd-$($x.Id)" ("Update: {0} {1} → {2}" -f $x.Name, $x.Version, $x.Available) 'info' "winget-ID: $($x.Id)" '' @(New-Fix "winget:$($x.Id)" 'Dieses Programm aktualisieren' -Note 'Programm vorher schließen.')
    }
}

# ---------------------------------------------------------------- Speicher-Plan
# Ziel: volle Laufwerke entlasten. Rollen: NVMe = Windows + aktive Spiele, SSD = persönliche Ordner + gelegentliche Spiele,
# HDD = Archiv (Downloads, Videos, lange nicht gespielte Spiele – alles, was man notfalls neu laden kann).
function Test-StoragePlan {
    $vols = @(Get-VolumeCached | Where-Object { $_.DriveLetter -and $_.DriveType -eq 'Fixed' -and $_.Size -gt 20GB })
    if ($vols.Count -lt 2) { return }
    $st = @{}
    foreach ($v in $vols) { $dl = "$($v.DriveLetter)"; $st[$dl] = @{ Free = [int64]$v.SizeRemaining; Size = [int64]$v.Size; Rank = (Get-SpeedRank $dl); Start = [int64]$v.SizeRemaining } }
    $kindName = @{ 3 = 'NVMe-SSD'; 2 = 'SSD'; 1 = 'Festplatte'; 0 = 'Laufwerk' }
    $pct = { param($d) $st[$d].Free / $st[$d].Size }
    $target = {
        param([string]$From, [int64]$Bytes, [int[]]$Ranks)
        foreach ($r in $Ranks) {
            $c = @($st.Keys | Where-Object { $_ -ne $From -and $st[$_].Rank -eq $r -and ($st[$_].Free - $Bytes) -gt [math]::Max(30GB, 0.2 * $st[$_].Size) -and (& $pct $_) -ge 0.3 } | Sort-Object { - $st[$_].Free })
            if ($c.Count) { return $c[0] }
        }
        $null
    }
    $move = { param($From, $To, [int64]$B) $st[$From].Free += $B; $st[$To].Free -= $B }
    $ids = New-Object System.Collections.Generic.List[string]

    # 1) Persönliche Ordner von C:
    if ($true) {   # C: soll nur Windows und Programme enthalten
        $pref = @{ Desktop = @(2, 3); Bilder = @(2, 3); Dokumente = @(2, 3); Downloads = @(1, 2); Videos = @(1, 2); Musik = @(1, 2) }
        foreach ($kf in @(Get-KnownFolders | Where-Object { $_.Path -like 'C:*' })) {
            $s = Get-DirStats $kf.Path
            if ($s.Bytes -lt 1GB) { continue }
            $to = & $target 'C' $s.Bytes $pref[$kf.Name]
            if (-not $to) { continue }
            & $move 'C' $to $s.Bytes
            $id = "plan-kf-$($kf.Name)"; $ids.Add($id)
            Add-Finding storage $id ("»{0}« ({1}) von C: nach {2}: ({3})" -f $kf.Name, (Format-Bytes $s.Bytes), $to, $kindName[$st[$to].Rank]) 'low' ("Pfad: {0}`n{1:N0} Dateien" -f $kf.Path, $s.Files) `
                ("C: gehört Windows. Der Ordner zieht um, Windows und alle Programme finden ihn danach automatisch am neuen Ort.") @(
                New-Fix "move-folder:$($kf.Name)|$($to):\$env:USERNAME" ("Nach $($to):\$env:USERNAME\$($kf.Name) verschieben") -Risk medium -Note 'Kopiert alles, prüft die Kopie und stellt Windows um. Der Explorer startet dabei kurz neu.') $s.Bytes
        }
    }

    # 2) Spiele von vollen Laufwerken
    foreach ($gm in @($Sync.Data.Games | Sort-Object Bytes -Descending)) {
        $from = $gm.Drive
        if (-not $st[$from] -or $gm.Bytes -lt 1GB -or ($from -ne 'C' -and (& $pct $from) -ge 0.4)) { continue }
        $days = if ($gm.LastPlayed) { [int]((Get-Date) - $gm.LastPlayed).TotalDays } elseif ($gm.Never) { 99999 } else { $null }
        if ($from -ne 'C' -and ($days -eq $null -or $days -le 60)) { continue }
        $ranks = if ($from -eq 'C' -and ($days -eq $null -or $days -le 365)) { @(3, 2, 1) } elseif ($days -gt 365) { @(1, 2) } else { @(2, 1) }
        $to = & $target $from $gm.Bytes $ranks
        if (-not $to) { continue }
        & $move $from $to $gm.Bytes
        $id = "plan-game-$($gm.Name)"; $ids.Add($id)
        $when = if ($days -eq $null) { 'liegt auf dem Windows-Laufwerk' } elseif ($days -ge 99999) { 'auf diesem PC noch nie gespielt' } else { "zuletzt vor $days Tagen gespielt" }
        $fx = @(New-Fix "move-game:$($gm.Path)|$($to):\Spiele" ("Nach $($to):\Spiele verschieben") -Risk medium -Note 'Kopiert das Spiel, prüft die Kopie und legt am alten Ort eine Verknüpfung an – der Launcher merkt keinen Unterschied. Über »Rückgängig« zurückholbar.')
        if ($gm.Launcher -eq 'Steam' -and $gm.AppId) { $fx += New-Fix "open:steam://uninstall/$($gm.AppId)" 'Stattdessen deinstallieren (Steam)' }
        $why = if ($st[$to].Rank -eq 1) { "Spiel ist $when. Auf der Festplatte lädt es etwas langsamer, ist aber jederzeit spielbar." } else { "Spiel ist $when. Auf der SSD $($to): lädt es weiterhin schnell." }
        Add-Finding storage $id ("»{0}« ({1}) von {2}: nach {3}: ({4})" -f $gm.Name, (Format-Bytes $gm.Bytes), $from, $to, $kindName[$st[$to].Rank]) 'low' ("{0}`n{1}, {2}" -f $gm.Path, $gm.Launcher, $when) $why $fx $gm.Bytes
    }

    # 3) Hängende Steam-Downloads
    $names = @{}; foreach ($g in @($Sync.Data.Games)) { if ($g.AppId) { $names["$($g.AppId)"] = $g.Name } }
    $libs = @($Sync.Data.Games | Where-Object Launcher -eq 'Steam' | ForEach-Object { $_.Path -replace '\\steamapps\\common\\.*$', '' } | Select-Object -Unique)
    foreach ($lib in $libs) {
        foreach ($d in @(Get-ChildItem (Join-Path $lib 'steamapps\downloading') -Directory -ErrorAction SilentlyContinue)) {
            $s = Get-DirStats $d.FullName
            $last = (Get-ChildItem -LiteralPath $d.FullName -Recurse -File -ErrorAction SilentlyContinue | Measure-Object LastWriteTime -Maximum).Maximum
            if ($s.Bytes -lt 1GB -or ($last -and $last -gt (Get-Date).AddDays(-3))) { continue }
            $n = if ($names[$d.Name]) { $names[$d.Name] } else { "App $($d.Name)" }
            $id = "plan-dl-$($d.Name)"; $ids.Add($id)
            $st[$lib.Substring(0, 1).ToUpper()].Free += $s.Bytes
            Add-Finding storage $id ("Abgebrochener Steam-Download »{0}« ({1})" -f $n, (Format-Bytes $s.Bytes)) 'low' ("{0}`nZuletzt geändert: {1:dd.MM.yyyy}" -f $d.FullName, $last) 'Ein Update, das seit Tagen nicht weiterläuft. Löschen ist sicher – Steam lädt es bei Bedarf neu.' @(New-Fix "steam-dl-clean:$($d.FullName)" 'Download-Reste löschen') $s.Bytes
        }
    }

    if (-not $ids.Count) { return }
    $Sync.Data.PlanIds = @($ids)
    $lines = foreach ($k in ($st.Keys | Sort-Object)) {
        '{0}:  {1,-10} {2,9} frei  →  {3,9} frei' -f $k, $kindName[$st[$k].Rank], (Format-Bytes $st[$k].Start), (Format-Bytes $st[$k].Free)
    }
    $gain = (($st.Values | Where-Object { $_.Free -gt $_.Start } | ForEach-Object { $_.Free - $_.Start }) | Measure-Object -Sum).Sum
    Add-Finding storage plan ("Speicher-Plan: {0} Schritte, {1} umverteilt" -f $ids.Count, (Format-Bytes $gain)) 'info' ($lines -join "`n") 'Volle Laufwerke werden entlastet, leere sinnvoll genutzt.'
}