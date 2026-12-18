# Alle Prüfungen. Jede Funktion meldet Ergebnisse über Add-Finding.

# ---------------------------------------------------------------- Browser-Ziele
# Pro Browser getrennte Datenarten. Passwörter, Cookies, Lesezeichen, Autofill, Tabs und
# Website-Speicher (Local Storage/IndexedDB) stehen absichtlich NICHT in dieser Liste – sie werden nie gelöscht.
$script:Browsers = @(
    @{ key = 'chrome';  name = 'Chrome';   data = "$L\Google\Chrome\User Data";           prof = '*'; proc = 'chrome' }
    @{ key = 'edge';    name = 'Edge';     data = "$L\Microsoft\Edge\User Data";          prof = '*'; proc = 'msedge' }
    @{ key = 'brave';   name = 'Brave';    data = "$L\BraveSoftware\Brave-Browser\User Data"; prof = '*'; proc = 'brave' }
    @{ key = 'vivaldi'; name = 'Vivaldi';  data = "$L\Vivaldi\User Data";                 prof = '*'; proc = 'vivaldi' }
    @{ key = 'opera';   name = 'Opera';    data = "$A\Opera Software\Opera Stable";       prof = '';  cache = "$L\Opera Software\Opera Stable"; proc = 'opera' }
    @{ key = 'operagx'; name = 'Opera GX'; data = "$A\Opera Software\Opera GX Stable";    prof = '';  cache = "$L\Opera Software\Opera GX Stable"; proc = 'opera' }
)
function Get-BrowserTargets {
    foreach ($b in $script:Browsers) {
        if (-not (Test-Path -LiteralPath $b.data)) { continue }
        $p = if ($b.prof) { "$($b.data)\$($b.prof)" } else { $b.data }
        $c = if ($b.cache) { $b.cache } else { $p }
        @{ id = "br-$($b.key)-cache"; browser = $b.name; bkind = 'cache'; label = "$($b.name): Cache"; min = 20MB; proc = $b.proc
           paths = @("$c\Cache", "$c\Code Cache", "$c\GPUCache", "$c\DawnGraphiteCache", "$c\DawnWebGPUCache", "$($b.data)\GrShaderCache", "$($b.data)\ShaderCache", "$($b.data)\GraphiteDawnCache")
           note = 'Seiten laden beim ersten Besuch kurz langsamer. Logins bleiben.' }
        @{ id = "br-$($b.key)-sw"; browser = $b.name; bkind = 'sw'; label = "$($b.name): Website-Offline-Daten"; min = 20MB; proc = $b.proc
           paths = @("$p\Service Worker\CacheStorage", "$p\Service Worker\ScriptCache")
           note = 'Zwischengespeicherte Web-Apps (z. B. YouTube, Discord im Browser). Laden sich neu, Logins bleiben.' }
        @{ id = "br-$($b.key)-history"; browser = $b.name; bkind = 'history'; label = "$($b.name): Verlauf & Download-Liste"; min = 1MB; proc = $b.proc; files = $true; defoff = $true
           paths = @("$p\History", "$p\History-journal", "$p\Visited Links", "$p\Top Sites", "$p\Top Sites-journal", "$p\Shortcuts", "$p\Shortcuts-journal")
           note = 'Besuchte Seiten und die Liste der Downloads (nicht die Dateien selbst). Lesezeichen, Passwörter und Cookies bleiben.' }
        # Cookies: nur auf Wunsch (standardmäßig aus) – danach ist man auf allen Webseiten abgemeldet
        @{ id = "br-$($b.key)-cookies"; browser = $b.name; bkind = 'cookies'; label = "$($b.name): Cookies"; min = 1KB; proc = $b.proc; files = $true; defoff = $true
           paths = @("$p\Network\Cookies", "$p\Network\Cookies-journal", "$p\Cookies", "$p\Cookies-journal")
           note = 'Standardmäßig aus. Löscht die Anmeldungen und Einstellungen aller Webseiten – du musst dich danach überall neu einloggen. Gespeicherte Passwörter und Lesezeichen bleiben.' }
    }
    if (Test-Path "$L\Mozilla\Firefox\Profiles") {
        @{ id = 'br-firefox-cache'; browser = 'Firefox'; bkind = 'cache'; label = 'Firefox: Cache'; min = 20MB; proc = 'firefox'
           paths = @("$L\Mozilla\Firefox\Profiles\*\cache2", "$L\Mozilla\Firefox\Profiles\*\startupCache", "$L\Mozilla\Firefox\Profiles\*\jumpListCache")
           note = 'Logins, Cookies und Lesezeichen bleiben.' }
        @{ id = 'br-firefox-cookies'; browser = 'Firefox'; bkind = 'cookies'; label = 'Firefox: Cookies'; min = 1KB; proc = 'firefox'; files = $true; defoff = $true
           paths = @("$A\Mozilla\Firefox\Profiles\*\cookies.sqlite", "$A\Mozilla\Firefox\Profiles\*\cookies.sqlite-wal")
           note = 'Standardmäßig aus. Löscht die Anmeldungen und Einstellungen aller Webseiten – du musst dich danach überall neu einloggen. Gespeicherte Passwörter und Lesezeichen bleiben.' }
    }
}

# ---------------------------------------------------------------- Aufräum-Ziele
function Get-CleanTargets {
    $W = $env:windir; $P = $env:ProgramData
    @(
        @{ id = 'temp-user';   label = 'Temporäre Dateien (Benutzer)'; paths = @($env:TEMP); age = 1 }
        @{ id = 'temp-win';    label = 'Temporäre Dateien (Windows)'; paths = @("$W\Temp"); age = 1; admin = $true }
        @{ id = 'shader-nv';   label = 'NVIDIA Shader-Cache'; paths = @("$L\NVIDIA\DXCache", "$L\NVIDIA\GLCache", "$P\NVIDIA Corporation\NV_Cache", "$env:USERPROFILE\AppData\LocalLow\NVIDIA\PerDriverVersion\DXCache"); note = 'Wird automatisch neu aufgebaut, erste Spielstarts können kurz ruckeln.' }
        @{ id = 'shader-amd';  label = 'AMD Shader-Cache'; paths = @("$L\AMD\DxCache", "$L\AMD\DxcCache", "$L\AMD\GLCache", "$L\AMD\VkCache"); note = 'Wird automatisch neu aufgebaut.' }
        @{ id = 'shader-d3d';  label = 'DirectX Shader-Cache'; paths = @("$L\D3DSCache"); note = 'Wird automatisch neu aufgebaut.' }
        @{ id = 'app-discord'; label = 'Discord-Cache'; paths = @("$A\discord\Cache", "$A\discord\Code Cache", "$A\discord\GPUCache"); proc = 'Discord' }
        @{ id = 'app-spotify'; label = 'Spotify-Cache'; paths = @("$L\Spotify\Data", "$L\Packages\SpotifyAB.SpotifyMusic_*\LocalCache\Spotify\Data"); proc = 'Spotify' }
        @{ id = 'app-teams';   label = 'Teams-Cache'; paths = @("$A\Microsoft\Teams\Cache", "$A\Microsoft\Teams\Service Worker\CacheStorage", "$L\Packages\MSTeams_*\LocalCache\Microsoft\MSTeams\EBWebView\Default\Cache"); proc = 'Teams', 'ms-teams' }
        @{ id = 'app-steam';   label = 'Steam-Webcache'; paths = @("$L\Steam\htmlcache"); proc = 'steam', 'steamwebhelper' }
        @{ id = 'inetcache';   label = 'Windows-Internetcache'; paths = @("$L\Microsoft\Windows\INetCache") }
        @{ id = 'crashdumps';  label = 'Absturzberichte (Dumps)'; paths = @("$L\CrashDumps"); note = 'Nur nötig, wenn du einen Absturz analysieren willst.' }
        @{ id = 'minidump';    label = 'Bluescreen-Dumps'; paths = @("$W\Minidump", "$W\LiveKernelReports"); admin = $true; note = 'Für Bluescreen-Analyse. Erst löschen, wenn das Problem gelöst ist.' }
        @{ id = 'wer';         label = 'Windows-Fehlerberichte'; paths = @("$P\Microsoft\Windows\WER\ReportArchive", "$P\Microsoft\Windows\WER\ReportQueue", "$L\Microsoft\Windows\WER"); admin = $true }
        @{ id = 'wu-cache';    label = 'Windows-Update-Downloadcache'; paths = @("$W\SoftwareDistribution\Download"); admin = $true; note = 'Update-Dienst wird kurz angehalten.' }
        @{ id = 'do-cache';    label = 'Übermittlungsoptimierung (Update-Cache)'; paths = @("$W\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache"); admin = $true }
        @{ id = 'thumbs';      label = 'Miniaturansichten-Cache'; paths = @("$L\Microsoft\Windows\Explorer"); filter = 'thumbcache_*.db'; note = 'Gesperrte Dateien bleiben, Rest wird neu erzeugt.' }
        @{ id = 'dev-npm';     label = 'npm-Cache'; paths = @("$L\npm-cache\_cacache") }
        @{ id = 'dev-pip';     label = 'pip-Cache'; paths = @("$L\pip\cache", "$L\pip\Cache") }
        @{ id = 'dev-yarn';    label = 'Yarn-Cache'; paths = @("$L\Yarn\Cache") }
        Get-BrowserTargets
        @{ id = 'logs-win';    label = 'Alte Windows-Logs (> 30 Tage)'; paths = @("$W\Logs\CBS", "$W\Logs\DISM", "$W\Panther"); age = 30; admin = $true; filter = '*.log' }
    )
}

# ---------------------------------------------------------------- Systemübersicht
function Get-SystemSummary {
    $os = Get-CimInstance Win32_OperatingSystem
    $cs = Get-CimInstance Win32_ComputerSystem
    $cpu = Get-CpuCached
    $gpu = @(Get-CimInstance Win32_VideoController | Where-Object { $_.Name -notmatch 'Basic|Remote|Virtual|Parsec|Meta' } | ForEach-Object Name) -join ', '
    $bb = Get-CimInstance Win32_BaseBoard
    $up = (Get-Date) - $os.LastBootUpTime
    $Sync.System = [ordered]@{
        computer = $env:COMPUTERNAME
        os       = "$($os.Caption) (Build $($os.BuildNumber))"
        cpu      = $cpu.Name.Trim()
        ram      = '{0:N0} GB' -f ($cs.TotalPhysicalMemory / 1GB)
        gpu      = $gpu
        board    = "$($bb.Manufacturer) $($bb.Product)"
        uptime   = $(if ($up.TotalDays -ge 1) { '{0} Tagen {1} Std' -f $up.Days, $up.Hours } elseif ($up.TotalHours -ge 1) { '{0} Std' -f [int][math]::Floor($up.TotalHours) } else { '{0} Min' -f [int]$up.TotalMinutes })
        admin    = $script:IsAdmin
        laptop   = [bool](Get-CimInstance Win32_Battery -ErrorAction SilentlyContinue)
    }
}

# ================================================================ HARDWARE
function Test-Cpu {
    $c = Get-CpuCached
    $samples = 1..3 | ForEach-Object {
        (Get-CimInstance Win32_PerfFormattedData_PerfOS_Processor -Filter "Name='_Total'").PercentProcessorTime
        Start-Sleep -Milliseconds 700
    }
    $load = [math]::Round(($samples | Measure-Object -Average).Average)
    $Sync.Data.CpuLoad = $load
    $sev = 'ok'; $rec = ''
    if ($load -ge 85) { $sev = 'medium'; $rec = 'Hohe Dauerlast im Leerlauf. Unter »Leistung« die Prozesse mit der meisten CPU-Zeit prüfen.' }
    Add-Finding hardware cpu "Prozessor: $($c.Name.Trim())" $sev ("{0} Kerne / {1} Threads, Basistakt {2} MHz, aktuelle Last {3} %" -f $c.NumberOfCores, $c.NumberOfLogicalProcessors, $c.MaxClockSpeed, $load) $rec

}

function Test-Memory {
    $mods = @(Get-CimInstance Win32_PhysicalMemory)
    $os = Get-CimInstance Win32_OperatingSystem
    $total = ($mods | Measure-Object Capacity -Sum).Sum
    $used = [math]::Round((1 - $os.FreePhysicalMemory / $os.TotalVisibleMemorySize) * 100)
    $lines = $mods | ForEach-Object { '{0}: {1} GB {2} – Nenn {3} MT/s, läuft mit {4} MT/s' -f $_.DeviceLocator, ($_.Capacity / 1GB), ($_.PartNumber -replace '\s+$', ''), $_.Speed, $_.ConfiguredClockSpeed }
    $sev = 'ok'; $rec = ''
    if ($total -lt 8GB) { $sev = 'high'; $rec = 'Weniger als 8 GB RAM – Aufrüsten bringt am meisten.' }
    elseif ($total -lt 16GB) { $sev = 'low'; $rec = '16 GB sind heute für Spiele empfehlenswert.' }
    Add-Finding hardware ram ('Arbeitsspeicher: {0:N0} GB, {1} % belegt' -f ($total / 1GB), $used) $sev ($lines -join "`n") $rec

    if ($used -ge 90) { Add-Finding hardware ram-use "RAM fast voll ($used %)" 'high' '' 'Programme schließen oder Autostarts reduzieren.' }
    elseif ($used -ge 80) { Add-Finding hardware ram-use "RAM stark ausgelastet ($used %)" 'medium' '' 'Speicherfresser unter »Leistung« ansehen.' }

    $slow = @($mods | Where-Object { $_.ConfiguredClockSpeed -and $_.Speed -and $_.ConfiguredClockSpeed -lt $_.Speed })
    if ($slow.Count) {
        Add-Finding hardware ram-xmp 'RAM läuft unter Nenntakt (XMP/EXPO aus)' 'low' ("Nenntakt {0} MT/s, aktuell {1} MT/s." -f $slow[0].Speed, $slow[0].ConfiguredClockSpeed) 'Im BIOS XMP/EXPO aktivieren – außer du hast es wegen Instabilität bewusst abgeschaltet.'
    }

    $ev = Get-RecentEvents -Log System -Days 3650 -Provider 'Microsoft-Windows-MemoryDiagnostics-Results' -Max 1
    if ($ev.Count) {
        $m = $ev[0].Message
        # Ereignis-ID statt Text (sprachunabhängig): 1101/1201 = keine Fehler, 1102/1202 = Fehler gefunden
        if ($ev[0].Id -in 1101, 1201 -or ($ev[0].Id -notin 1102, 1202 -and $m -match 'keine Fehler|no errors')) {
            Add-Finding hardware ram-test ('Letzter Windows-Speichertest ohne Fehler ({0:dd.MM.yyyy})' -f $ev[0].TimeCreated) 'ok' 'Hinweis: Der Windows-Test findet grobe Defekte, aber kaum XMP-Instabilität unter Last.'
        } else {
            Add-Finding hardware ram-test ('Windows-Speichertest hat FEHLER gefunden ({0:dd.MM.yyyy})' -f $ev[0].TimeCreated) 'critical' $m 'XMP ausschalten, Module einzeln testen (MemTest86), defektes Modul tauschen.'
        }
    } else {
        Add-Finding hardware ram-test 'Noch nie einen Speichertest gemacht' 'info' '' 'Windows-Speicherdiagnose starten (Neustart, ca. 20 Min).' @(New-Fix 'run:mdsched' 'Speicherdiagnose starten (Neustart!)' -Confirm -Note 'Der PC startet sofort neu.')
    }
}

function Test-Disks {
    $disks = @(Get-PhysicalDisk)
    foreach ($pd in $disks) {
        $rc = $null
        try { $rc = $pd | Get-StorageReliabilityCounter -ErrorAction Stop } catch { Write-PcLog "checks.ps1 (Block 144): $($_.Exception.GetType().Name)" }
        $media = "$($pd.MediaType)"; if ($pd.BusType -eq 'NVMe') { $media = 'NVMe-SSD' } elseif ($media -eq 'Unspecified') { $media = "$($pd.BusType)" }
        $letters = (@(Get-Partition -DiskNumber $pd.DeviceId -ErrorAction SilentlyContinue | Where-Object DriveLetter | ForEach-Object { "$($_.DriveLetter):" }) -join ' ')
        $name = "$($pd.FriendlyName) ($media, $letters)"
        $issues = New-Object System.Collections.Generic.List[string]
        $sev = 'ok'
        $bump = { param($s) $order = 'ok', 'info', 'low', 'medium', 'high', 'critical'; if ($order.IndexOf($s) -gt $order.IndexOf($script:dsev)) { $script:dsev = $s } }
        $script:dsev = 'ok'
        if ($pd.HealthStatus -ne 'Healthy') { $issues.Add("Zustand: $($pd.HealthStatus)"); & $bump 'critical' }
        $det = @("Größe {0}, Zustand {1}" -f (Format-Bytes $pd.Size), $pd.HealthStatus)
        if ($rc) {
            if ($rc.Temperature) {
                $det += "Temperatur $($rc.Temperature) °C (max. bisher $($rc.TemperatureMax) °C)"
                $lim = 55; if ($media -match 'SSD') { $lim = 70 }
                $Sync.Data.DiskTemps = @($Sync.Data.DiskTemps | Where-Object { $_ }) + @(@{ Name = $name; T = [int]$rc.Temperature; Media = "$media" })
                if ($rc.Temperature -ge $lim) { $issues.Add("zu warm ($($rc.Temperature) °C)"); & $bump 'medium' }
            }
            if ($null -ne $rc.Wear) {
                $det += "Verschleiß $($rc.Wear) %"
                if ($rc.Wear -ge 90) { $issues.Add("fast verschlissen ($($rc.Wear) %)"); & $bump 'high' } elseif ($rc.Wear -ge 70) { $issues.Add("stark genutzt ($($rc.Wear) %)"); & $bump 'medium' }
            }
            if ($rc.PowerOnHours) {
                $det += ('{0:N0} Betriebsstunden (~{1:N1} Jahre Dauerbetrieb)' -f $rc.PowerOnHours, ($rc.PowerOnHours / 8760))
                if ($media -match 'HDD' -and $rc.PowerOnHours -gt 40000) { $issues.Add('alte Festplatte'); & $bump 'low' }
            }
            if ($rc.ReadErrorsUncorrected -gt 0) { $issues.Add("$($rc.ReadErrorsUncorrected) nicht korrigierbare Lesefehler"); & $bump 'high' }
            if ($rc.WriteErrorsUncorrected -gt 0) { $issues.Add("$($rc.WriteErrorsUncorrected) nicht korrigierbare Schreibfehler"); & $bump 'high' }
        } elseif (-not $script:IsAdmin) { $det += 'SMART-Details nur mit Adminrechten.' }
        $sev = $script:dsev
        $title = "Laufwerk $name"; if ($issues.Count) { $title += ': ' + ($issues -join ', ') } else { $title += ': in Ordnung' }
        $rec = ''
        if ($sev -in 'high', 'critical') { $rec = 'Wichtige Daten SOFORT sichern und Laufwerk ersetzen.' }
        elseif ($issues -contains 'alte Festplatte') { $rec = 'Nur noch für unwichtige Daten/Backups nutzen, Ersatz einplanen.' }
        Add-Finding hardware "disk-$($pd.DeviceId)" $title $sev ($det -join "`n") $rec
    }
    try {
        $fp = @(Get-CimInstance -Namespace root\wmi -ClassName MSStorageDriver_FailurePredictStatus -ErrorAction Stop | Where-Object PredictFailure)
        if ($fp.Count) { Add-Finding hardware disk-predict 'SMART sagt Ausfall eines Laufwerks voraus!' 'critical' (($fp | ForEach-Object InstanceName) -join "`n") 'Sofort Backup machen und Laufwerk tauschen.' }
    } catch { Write-PcLog "checks.ps1 (Block 182): $($_.Exception.GetType().Name)" }
}

function Test-Gpu {
    foreach ($g in @(Get-CimInstance Win32_VideoController | Where-Object { $_.Name -notmatch 'Basic|Remote|Virtual|Parsec|Meta' })) {
        $age = if ($g.DriverDate) { ((Get-Date) - $g.DriverDate).Days } else { 0 }
        $sev = 'ok'; $rec = ''
        if ($age -gt 365) { $sev = 'medium'; $rec = 'Grafiktreiber ist über ein Jahr alt – aktualisieren (NVIDIA App / AMD Adrenalin).' }
        elseif ($age -gt 180) { $sev = 'low'; $rec = 'Neuerer Grafiktreiber verfügbar? Für neue Spiele lohnt sich ein Update.' }
        $hz = ''; if ($g.CurrentRefreshRate) { $hz = ", $($g.CurrentHorizontalResolution)x$($g.CurrentVerticalResolution) @ $($g.CurrentRefreshRate) Hz" }
        Add-Finding hardware "gpu-$($g.DeviceID)" "Grafikkarte: $($g.Name)" $sev ("Treiber {0} vom {1:dd.MM.yyyy} ({2} Tage alt){3}" -f $g.DriverVersion, $g.DriverDate, $age, $hz) $rec
    }
    $smi = "$env:windir\System32\nvidia-smi.exe"
    if (-not (Test-Path $smi)) { $smi = (Get-Command nvidia-smi.exe -ErrorAction SilentlyContinue).Source }
    if ($smi) {
        try {
            $q = & $smi '--query-gpu=name,temperature.gpu,utilization.gpu,fan.speed,power.draw,pcie.link.gen.max,pcie.link.width.current,pcie.link.width.max,memory.used,memory.total' '--format=csv,noheader,nounits' 2>$null
            $v = ($q | Select-Object -First 1) -split ',\s*'
            if ($v.Count -ge 10) {
                $temp = [int]$v[1]; $sev = 'ok'; $rec = ''
                if ($temp -ge 85) { $sev = 'high'; $rec = 'GPU sehr heiß – Lüfter, Staub, Gehäusebelüftung prüfen.' } elseif ($temp -ge 78) { $sev = 'low'; $rec = 'GPU recht warm im aktuellen Zustand.' }
                Add-Finding hardware gpu-live ("GPU-Sensoren: {0} °C, Last {1} %, Lüfter {2} %" -f $v[1], $v[2], $v[3]) $sev ("Leistung {0} W, VRAM {1}/{2} MB, PCIe x{3} (max x{4})" -f $v[4], $v[8], $v[9], $v[6], $v[7]) $rec
            }
        } catch { Write-PcLog "checks.ps1 (Block 205): $($_.Exception.GetType().Name)" }
    }
}

function Test-HardwareEvents {
    $whea = Get-RecentEvents -Log System -Days 30 -Provider 'Microsoft-Windows-WHEA-Logger'
    if ($whea.Count) {
        Add-Finding hardware whea "$($whea.Count) Hardware-Fehler (WHEA) in 30 Tagen" 'high' ("Zuletzt {0:dd.MM. HH:mm}: {1}" -f $whea[0].TimeCreated, (($whea[0].Message -split "`n")[0])) 'Typisch bei instabilem RAM/CPU-Übertakt (XMP, PBO, Curve Optimizer) oder PCIe-Problemen. Übertaktung testweise zurücknehmen.'
    } else { Add-Finding hardware whea 'Keine Hardware-Fehler (WHEA) in 30 Tagen' 'ok' }

    $kp = Get-RecentEvents -Log System -Days 30 -Ids 41 -Provider 'Microsoft-Windows-Kernel-Power'
    if ($kp.Count) { Add-Finding hardware power-loss "$($kp.Count)× unerwartet ausgegangen (30 Tage)" 'medium' ("Zuletzt {0:dd.MM. HH:mm}" -f $kp[0].TimeCreated) 'Absturz, Stromausfall oder Ausschalten per Knopf. Häufig = Netzteil/Übertaktung/Überhitzung prüfen. Immer normal herunterfahren.' }

    $bc = Get-RecentEvents -Log System -Days 60 -Ids 1001 -Provider 'Microsoft-Windows-WER-SystemErrorReporting'
    if ($bc.Count) { Add-Finding hardware bsod "$($bc.Count) Bluescreen(s) in 60 Tagen" 'high' (($bc | Select-Object -First 3 | ForEach-Object { '{0:dd.MM. HH:mm}: {1}' -f $_.TimeCreated, (($_.Message -replace '\s+', ' ').Substring(0, [math]::Min(160, ($_.Message -replace '\s+', ' ').Length))) }) -join "`n") 'Bugcheck-Code googeln oder Minidump mit WhoCrashed/WinDbg auswerten.' }
}

function Test-Devices {
    $bad = @(Get-CimInstance Win32_PnPEntity | Where-Object { $_.ConfigManagerErrorCode -and $_.ConfigManagerErrorCode -notin 22, 45 })
    if ($bad.Count) {
        Add-Finding hardware devices "$($bad.Count) Gerät(e) mit Treiberproblem" 'medium' (($bad | Select-Object -First 12 | ForEach-Object { "$($_.Name) (Code $($_.ConfigManagerErrorCode))" }) -join "`n") 'Im Geräte-Manager Treiber neu installieren oder Gerät entfernen.' @(New-Fix 'open:devmgmt.msc' 'Geräte-Manager öffnen')
    } else { Add-Finding hardware devices 'Alle Geräte funktionieren' 'ok' }
}

function Test-Bios {
    $b = Get-CimInstance Win32_BIOS
    $bb = Get-CimInstance Win32_BaseBoard
    $age = ((Get-Date) - $b.ReleaseDate).Days
    $sev = 'ok'; $rec = ''
    $vd = Get-PcVendor
    $agesa = if ("$((Get-CpuCached).Manufacturer)" -match 'AMD') { ' (bei AMD-Prozessoren: neue AGESA-Version)' } else { '' }
    if ($age -gt 1460) { $sev = 'low'; $rec = "BIOS ist über 4 Jahre alt. Updates verbessern oft Stabilität und RAM-Kompatibilität$agesa. Nur mit stabiler Stromversorgung flashen!" }
    elseif ($age -gt 730) { $sev = 'info'; $rec = "Auf der Supportseite von $($vd.Name) nach einem BIOS-Update schauen." }
    Add-Finding hardware bios ("BIOS {0} vom {1:dd.MM.yyyy}" -f $b.SMBIOSBIOSVersion, $b.ReleaseDate) $sev "Mainboard: $($bb.Manufacturer) $($bb.Product)" $rec @(New-Fix "open:$($vd.Url)" ("Supportseite öffnen ({0})" -f $vd.Name))
}

function Test-Battery {
    if (-not (Get-CimInstance Win32_Battery -ErrorAction SilentlyContinue)) { return }
    try {
        $d = (Get-CimInstance -Namespace root\wmi -ClassName BatteryStaticData -ErrorAction Stop | Select-Object -First 1).DesignedCapacity
        $f = (Get-CimInstance -Namespace root\wmi -ClassName BatteryFullChargedCapacity -ErrorAction Stop | Select-Object -First 1).FullChargedCapacity
        $pct = [math]::Round($f / $d * 100)
        $sev = 'ok'; if ($pct -lt 50) { $sev = 'high' } elseif ($pct -lt 70) { $sev = 'medium' }
        Add-Finding hardware battery "Akku-Gesundheit: $pct %" $sev "Volle Ladung $f mWh von ursprünglich $d mWh" $(if ($sev -ne 'ok') { 'Akku tauschen lassen.' })
    } catch { Write-PcLog "checks.ps1 (Block 249): $($_.Exception.GetType().Name)" }
}

# ================================================================ SPEICHER
# Laufwerksart je Buchstabe: NVMe-SSD / SSD / HDD / unbekannt. Quelle: MSFT_PhysicalDisk (Get-PhysicalDisk),
# MediaType 4 = SSD, 3 = HDD, BusType 17 = NVMe; fehlt MediaType, hilft SpindleSpeed (0 = SSD) bzw. der Gerätename.
function Get-VolumeMedia {
    $map = @{}
    $pds = @(try { Get-PhysicalDisk -ErrorAction Stop } catch { Get-CimInstance -Namespace root\Microsoft\Windows\Storage MSFT_PhysicalDisk -ErrorAction SilentlyContinue })
    foreach ($p in @(Get-Partition -ErrorAction SilentlyContinue | Where-Object DriveLetter)) {
        $pd = $pds | Where-Object { "$($_.DeviceId)" -eq "$($p.DiskNumber)" } | Select-Object -First 1
        $m = "$($pd.MediaType)"; $bus = "$($pd.BusType)"; $nm = "$($pd.FriendlyName)"
        if ($m -eq '4') { $m = 'SSD' } elseif ($m -eq '3') { $m = 'HDD' }
        if ($bus -eq '17') { $bus = 'NVMe' }
        if ($m -notin 'SSD', 'HDD') {
            if ($bus -eq 'NVMe' -or $nm -match '(?i)nvme|ssd') { $m = 'SSD' }
            elseif ($null -ne $pd.SpindleSpeed -and [uint32]$pd.SpindleSpeed -eq 0 -and $bus -notin 'USB', 'RAID', 'Spaces') { $m = 'SSD' }
            elseif ($pd.SpindleSpeed -and [uint32]$pd.SpindleSpeed -gt 0 -and [uint32]$pd.SpindleSpeed -lt [uint32]::MaxValue) { $m = 'HDD' }
        }
        $kind = if ($bus -eq 'NVMe' -or ($m -eq 'SSD' -and $nm -match '(?i)nvme')) { 'NVMe-SSD' } elseif ($m -eq 'SSD') { 'SSD' } elseif ($m -eq 'HDD') { 'HDD' } else { 'unbekannt' }
        $map["$($p.DriveLetter)".ToUpper()] = @{ media = $(if ($kind -eq 'NVMe-SSD') { 'SSD' } else { $m }); kind = $kind; name = $nm; bus = $bus }
    }
    $map
}
function Test-Volumes {
    $media = Get-VolumeMedia
    $Sync.Data.Media = $media
    foreach ($v in @(Get-VolumeCached | Where-Object { $_.DriveLetter -and $_.DriveType -eq 'Fixed' -and $_.Size -gt 1GB })) {
        $pct = [math]::Round($v.SizeRemaining / $v.Size * 100)
        $sev = 'ok'; $rec = ''
        if ($pct -lt 10) { $sev = 'critical' } elseif ($pct -lt 15) { $sev = 'high' } elseif ($pct -lt 20) { $sev = 'medium' }
        if ($sev -ne 'ok') { $rec = 'Unter 15–20 % frei werden SSDs langsamer und Windows-Updates können scheitern. Datenmüll löschen und Daten verschieben.' }
        $label = $v.FileSystemLabel; if ($label) { $label = " »$label«" }
        Add-Finding storage "vol-$($v.DriveLetter)" ("{0}:{1} – {2} frei von {3} ({4} %)" -f $v.DriveLetter, $label, (Format-Bytes $v.SizeRemaining), (Format-Bytes $v.Size), $pct) $sev ("Dateisystem {0}, Datenträger: {1}" -f $v.FileSystem, $media["$($v.DriveLetter)"].name) $rec
        if ($v.HealthStatus -ne 'Healthy') { Add-Finding storage "volh-$($v.DriveLetter)" "Dateisystem auf $($v.DriveLetter): meldet $($v.HealthStatus)" 'high' '' 'Dateisystem prüfen lassen.' @(New-Fix "chkdsk:$($v.DriveLetter)" "Dateisystem $($v.DriveLetter): online prüfen" -Admin) }
    }
}

function Test-FileSystems {
    if (-not $script:IsAdmin) { Add-Finding storage fscheck 'Dateisystem-Prüfung übersprungen' 'info' 'Braucht Adminrechte.'; return }
    foreach ($v in @(Get-VolumeCached | Where-Object { $_.DriveLetter -and $_.DriveType -eq 'Fixed' -and $_.FileSystem -eq 'NTFS' })) {
        Set-ScanProgress $Sync.Progress "Dateisystem $($v.DriveLetter): wird geprüft"
        try {
            $r = Repair-Volume -DriveLetter $v.DriveLetter -Scan -ErrorAction Stop
            if ("$r" -eq 'NoErrorsFound') { Add-Finding storage "fs-$($v.DriveLetter)" "Dateisystem $($v.DriveLetter): fehlerfrei" 'ok' }
            else { Add-Finding storage "fs-$($v.DriveLetter)" "Dateisystem $($v.DriveLetter): Fehler gefunden ($r)" 'high' '' 'Reparatur planen (läuft beim nächsten Neustart).' @(New-Fix "chkdsk-fix:$($v.DriveLetter)" "Reparatur von $($v.DriveLetter): beim Neustart" -Admin -Risk medium -Confirm) }
        } catch { Add-Finding storage "fs-$($v.DriveLetter)" "Dateisystem $($v.DriveLetter): Prüfung nicht möglich" 'info' $_.Exception.Message }
    }
}

function Test-Trim {
    $o = (fsutil behavior query DisableDeleteNotify 2>$null) -join "`n"
    if ($o -match 'NTFS DisableDeleteNotify\s*=\s*1') {
        Add-Finding storage trim 'TRIM für SSDs ist AUS' 'high' $o 'TRIM hält SSDs schnell und langlebig – einschalten.' @(New-Fix 'trim-on' 'TRIM einschalten' -Admin)
    } elseif ($o -match 'NTFS DisableDeleteNotify\s*=\s*0') { Add-Finding storage trim 'TRIM für SSDs ist aktiv' 'ok' }
    $t = Get-ScheduledTask -TaskPath '\Microsoft\Windows\Defrag\' -TaskName 'ScheduledDefrag' -ErrorAction SilentlyContinue
    if ($t -and $t.State -eq 'Disabled') {
        Add-Finding storage defrag 'Automatische Laufwerksoptimierung ist abgeschaltet' 'medium' '' 'Windows optimiert SSDs (TRIM) und HDDs (Defrag) automatisch – wieder einschalten.' @(New-Fix 'defrag-task-on' 'Automatische Optimierung einschalten' -Admin)
    }
}

function Get-KnownFolders {
    $usf = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders'
    $map = [ordered]@{ Desktop = 'Desktop'; Downloads = '{374DE290-123F-4565-9164-39C4925E467B}'; Dokumente = 'Personal'; Bilder = 'My Pictures'; Videos = 'My Video'; Musik = 'My Music' }
    $defaults = @{ Desktop = 'Desktop'; Downloads = 'Downloads'; Dokumente = 'Documents'; Bilder = 'Pictures'; Videos = 'Videos'; Musik = 'Music' }
    foreach ($k in $map.Keys) {
        $raw = Get-RegValue $usf $map[$k]
        if (-not $raw) { continue }
        [pscustomobject]@{ Name = $k; Key = $map[$k]; Path = [Environment]::ExpandEnvironmentVariables($raw); Default = Join-Path $env:USERPROFILE $defaults[$k] }
    }
}

# Umzüge ganzer Ordner schlägt der Speicher-Plan vor (layout.ps1: nur Dokumente/Bilder/Videos/Musik, nie Desktop/Downloads).
function Test-KnownFolders {
    foreach ($kf in @(Get-KnownFolders)) {
        # Alte Kopie nach Umzug
        if ($kf.Path -ne $kf.Default -and (Test-Path -LiteralPath $kf.Default)) {
            $old = Get-DirStats $kf.Default
            if ($old.Bytes -gt 50MB) {
                $Sync.Data["old-$($kf.Name)"] = @{ Old = $kf.Default; New = $kf.Path }
                Add-Finding storage "kfold-$($kf.Name)" ("Alte Kopie von »{0}« noch auf {1} ({2})" -f $kf.Name, $kf.Default.Substring(0, 2), (Format-Bytes $old.Bytes)) 'low' ("Alt: {0}`nNeu: {1}" -f $kf.Default, $kf.Path) 'Wird nur gelöscht, wenn jede Datei am neuen Ort vorhanden ist.' @(New-Fix "remove-oldcopy:$($kf.Name)" 'Alte Kopie löschen (nach Abgleich)' -Risk medium -Confirm) $old.Bytes -Icon $kf.Default
            }
        }
    }
}

function Test-Duplicates {
    $roots = @(@(Get-KnownFolders | ForEach-Object Path) + @("$env:USERPROFILE\OneDrive") | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -Unique)
    # Zusätzlich Datenordner auf den anderen Laufwerken (ohne Spiele-/Systemordner)
    foreach ($v in @(Get-VolumeCached | Where-Object { $_.DriveLetter -and "$($_.DriveLetter)" -ne (Get-SysLetter) -and $_.DriveType -eq 'Fixed' })) {
        foreach ($d in @(Get-ChildItem "$($v.DriveLetter):\" -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -notmatch '(?i)steam|games|spiele|epic|riot|xbox|blackdesert|origin|ubisoft|battle\.net|program|windows|\$|system volume|recovery|msocache|config\.msi|overwolf|curseforge|modrinth|minecraft|launcher|driver|amd|nvidia|intel' })) { $roots += $d.FullName }
    }
    $groups = [PcOpt.Fs]::Duplicates([string[]]$roots, 5MB)
    $dupes = New-Object System.Collections.Generic.List[object]
    $waste = [int64]0
    foreach ($g in $groups) {
        $sorted = @($g.Paths | Sort-Object { [IO.File]::GetCreationTime($_) })
        $dupes.Add([pscustomobject]@{ Keep = $sorted[0]; Remove = @($sorted | Select-Object -Skip 1); Bytes = $g.Bytes })
        $waste += $g.Bytes * ($sorted.Count - 1)
    }
    $Sync.Data.Dupes = $dupes
    if ($dupes.Count) {
        $sev = 'info'; if ($waste -gt 5GB) { $sev = 'medium' } elseif ($waste -gt 1GB) { $sev = 'low' }
        $det = ($dupes | Sort-Object Bytes -Descending | Select-Object -First 20 | ForEach-Object { "{0,9}  behalten: {1}`n           doppelt:  {2}" -f (Format-Bytes $_.Bytes), $_.Keep, ($_.Remove -join ' | ') }) -join "`n"
        Add-Finding storage dupes ("{0} doppelte Dateien ({1} verschwendet)" -f $dupes.Count, (Format-Bytes $waste)) $sev $det 'Gleicher Inhalt (per Prüfsumme bestätigt; Dateien über 2 GB per Stichprobe an Anfang, Mitte und Ende). Die älteste Kopie bleibt, die anderen gehen in den Papierkorb.' @(New-Fix 'dupes-recycle' 'Duplikate in den Papierkorb' -Risk medium -Confirm -Note 'Landet im Papierkorb – wiederherstellbar.') $waste
    } else { Add-Finding storage dupes 'Keine doppelten großen Dateien in deinen Daten' 'ok' }
    $wo = "$env:SystemDrive\Windows.old"
    if (Test-Path $wo) {
        $s = (Get-DirStats $wo).Bytes
        Add-Finding cleanup windows-old ("Alte Windows-Installation (Windows.old, {0})" -f (Format-Bytes $s)) 'low' '' 'Über Einstellungen → System → Speicher → Temporäre Dateien → »Vorherige Windows-Installation« löschen.' @(New-Fix 'open:ms-settings:storagepolicies' 'Speichereinstellungen öffnen') $s
    }
}

function Test-Downloads {
    $dl = (Get-KnownFolders | Where-Object Name -eq 'Downloads').Path
    if (-not $dl) { return }
    $old = Get-DirStats $dl -MinAgeDays 180
    $inst = @(Get-ChildItem -LiteralPath $dl -File -Force -ErrorAction SilentlyContinue | Where-Object { $_.Extension -in '.exe', '.msi', '.iso', '.zip', '.rar', '.7z' -and $_.LastWriteTime -lt (Get-Date).AddDays(-30) })
    $Sync.Data.OldInstallers = @($inst | ForEach-Object FullName)
    $ib = ($inst | Measure-Object Length -Sum).Sum
    if ($inst.Count) {
        $sev = 'info'; if ($ib -gt 2GB) { $sev = 'low' }
        Add-Finding cleanup dl-installers ("{0} alte Installer/Archive in Downloads ({1})" -f $inst.Count, (Format-Bytes $ib)) $sev (($inst | Sort-Object Length -Descending | Select-Object -First 15 | ForEach-Object { '{0,9}  {1}' -f (Format-Bytes $_.Length), $_.Name }) -join "`n") 'Setup-Dateien und Archive älter als 30 Tage braucht man meist nicht mehr.' @(New-Fix 'installers-recycle' 'In den Papierkorb verschieben' -Confirm -Note 'Wiederherstellbar aus dem Papierkorb.') $ib -Icon $dl
    }
    if ($old.Bytes -gt 1GB) {
        Add-Finding cleanup dl-old ("Downloads: {0} in Dateien älter als 6 Monate" -f (Format-Bytes $old.Bytes)) 'info' "$($old.Files) Dateien in $dl" 'Einmal durchsehen und Unnötiges löschen oder archivieren.' @(New-Fix "open:$dl" 'Downloads-Ordner öffnen') -Icon $dl
    }
}

# ================================================================ DATENMÜLL
function Test-Cleanup {
    $all = [int64]0
    foreach ($t in Get-CleanTargets) {
        $paths = Resolve-Paths $t.paths
        $b = [int64]0; $n = 0
        if ($t.files) { foreach ($p in $paths) { try { $b += (Get-Item -LiteralPath $p -Force).Length; $n++ } catch { Write-PcLog "checks.ps1 (Block 384): $($_.Exception.GetType().Name)" } }; $paths = @() }
        foreach ($p in $paths) {
            $flt = '*'; if ($t.filter) { $flt = $t.filter }
            $age = 0; if ($t.age) { $age = $t.age }
            $s = Get-DirStats $p -MinAgeDays $age -Filter $flt
            $b += $s.Bytes; $n += $s.Files
        }
        $min = 50MB; if ($t.min) { $min = $t.min }
        if ($b -lt $min) { continue }
        if ($t.files) { $paths = Resolve-Paths $t.paths }
        $all += $b
        $sev = 'info'; if ($b -gt 5GB) { $sev = 'medium' } elseif ($b -gt 1GB) { $sev = 'low' }
        $note = "$($t.note)"
        if ($t.proc) { $note = ($note + ' Das Programm muss dafür geschlossen sein, sonst wird es übersprungen.').Trim() }
        Add-Finding cleanup "clean-$($t.id)" ("{0}: {1}" -f $t.label, (Format-Bytes $b)) $sev ("{0:N0} Dateien in`n{1}" -f $n, ($paths -join "`n")) '' @(New-Fix "clean:$($t.id)" "$($t.label) leeren" -Admin:([bool]$t.admin) -Note $note) $b
        if ($t.browser) { $fd = $Sync.Findings[$Sync.Findings.Count - 1]; $fd.browser = $t.browser; $fd.bkind = $t.bkind; $fd.defoff = [bool]$t.defoff; $fd.note = $note }
    }
    # Papierkorb
    try {
        $sh = New-Object -ComObject Shell.Application
        $items = @($sh.NameSpace(10).Items())
        $rb = [int64]0; foreach ($i in $items) { $rb += [int64]$i.Size }
        if ($items.Count) {
            $sev = 'info'; if ($rb -gt 5GB) { $sev = 'low' }
            Add-Finding cleanup recycle ("Papierkorb: {0} Elemente, {1}" -f $items.Count, (Format-Bytes $rb)) $sev '' 'Vorher kurz reinschauen – danach ist es endgültig weg.' @(New-Fix 'recycle-empty' 'Papierkorb endgültig leeren' -Risk medium -Confirm -Note 'Nicht rückgängig zu machen.') $rb
            $all += $rb
        }
    } catch { Write-PcLog "checks.ps1 (Block 411): $($_.Exception.GetType().Name)" }
    # Ruhezustandsdatei
    $hib = Get-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\Power' 'HibernateEnabled'
    if ($hib -eq 1 -and -not $Sync.System.laptop) {
        $sz = (Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory * 0.4
        Add-Finding cleanup hiberfil ("Ruhezustand aktiv (hiberfil.sys ca. {0})" -f (Format-Bytes $sz)) 'low' 'Bei Desktop-PCs wird der Ruhezustand selten gebraucht.' 'Abschalten gibt Platz frei. Achtung: damit ist auch »Schnellstart« aus – Bootzeit leicht länger, dafür oft weniger Probleme.' @(New-Fix 'hibernate-off' 'Ruhezustand abschalten' -Admin -Risk medium -Confirm) ([int64]$sz)
    }
    # Komponentenspeicher (WinSxS)
    if ($script:IsAdmin) {
        $o = if (Test-ServicingBusy) { $null } else { Invoke-NativeTimeout 'dism.exe' '/Online /Cleanup-Image /AnalyzeComponentStore /English' 150 }
        if ($null -eq $o) { Add-Finding cleanup winsxs 'Komponentenspeicher-Analyse übersprungen' 'info' 'Windows-Wartung ist gerade blockiert (Neustart ausstehend).' 'Nach einem Neustart erneut scannen.'; $o = '' }
        $rec = [regex]::Match($o, 'Component Store Cleanup Recommended\s*:\s*(\w+)').Groups[1].Value
        $sz = [regex]::Match($o, 'Actual Size of Component Store\s*:\s*([\d\.,]+\s*\w+)').Groups[1].Value
        if ($rec -eq 'Yes') {
            Add-Finding cleanup winsxs "Windows-Komponentenspeicher kann bereinigt werden (Größe $sz)" 'low' (($o -split "`n" | Where-Object { $_ -match ':' } | Select-Object -Last 8) -join "`n") 'Entfernt alte Update-Versionen. Sicher, dauert einige Minuten.' @(New-Fix 'dism-cleanup' 'Komponentenspeicher bereinigen' -Admin)
        } elseif ($rec) { Add-Finding cleanup winsxs "Windows-Komponentenspeicher ist sauber ($sz)" 'ok' }
    }
    $Sync.Data.CleanTotal = $all
    Add-Finding cleanup clean-total ("Insgesamt freizugeben: ca. {0}" -f (Format-Bytes $all)) $(if ($all -gt 1GB) { 'info' } else { 'ok' }) 'Summe aller Datenmüll-Funde (inkl. Papierkorb).'
}

# ================================================================ LEISTUNG
function Test-Performance {
    # Energieplan
    $o = (powercfg /getactivescheme) -join ''
    $guid = [regex]::Match($o, '[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}').Value
    $name = [regex]::Match($o, '\((.+)\)').Groups[1].Value
    if ($guid -eq 'a1841308-3541-4fab-bc81-f71556f20b4a') {
        Add-Finding performance power "Energiesparplan »$name« bremst den PC" 'medium' '' 'Auf »Ausbalanciert« oder »Höchstleistung« wechseln.' @(New-Fix 'powerplan:balanced' 'Ausbalanciert aktivieren'), (New-Fix 'powerplan:high' 'Höchstleistung aktivieren')
    } else {
        $sev = 'ok'; $rec = ''; $fx = @()
        if ($guid -eq '381b4222-f694-41f0-9685-ff5bb260df2e' -and -not $Sync.System.laptop) { $sev = 'info'; $rec = 'Für Desktop-Gaming optional »Höchstleistung« (etwas mehr Stromverbrauch im Leerlauf).'; $fx = @(New-Fix 'powerplan:high' 'Höchstleistung aktivieren') }
        Add-Finding performance power "Energieplan: $name" $sev '' $rec $fx
    }

    # Laufzeit / Neustart fällig
    $os = Get-CimInstance Win32_OperatingSystem
    $up = (Get-Date) - $os.LastBootUpTime
    if ($up.TotalDays -gt 7) { Add-Finding performance uptime ("PC läuft seit {0} Tagen ohne Neustart" -f [int]$up.TotalDays) 'low' '' 'Ab und zu neu starten: räumt Speicher auf und schließt Updates ab.' }
    $pend = @()
    if (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending') { $pend += 'Windows-Komponenten' }
    if (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired') { $pend += 'Windows Update' }
    if (Get-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager' 'PendingFileRenameOperations') { $pend += 'Dateiersetzungen' }
    if ($pend.Count) { Add-Finding performance reboot 'Neustart ausstehend' 'medium' ($pend -join ', ') 'PC neu starten, damit Updates/Installationen fertig werden.' }

    # Auslagerungsdatei
    $cs = Get-CimInstance Win32_ComputerSystem
    $pf = @(Get-CimInstance Win32_PageFileUsage)
    if (-not $cs.AutomaticManagedPagefile -and -not $pf.Count) {
        Add-Finding performance pagefile 'Keine Auslagerungsdatei' 'high' '' 'Ohne Auslagerungsdatei stürzen Spiele bei vollem RAM ab. Auf »automatisch verwalten« stellen.' @(New-Fix 'pagefile-auto' 'Auslagerungsdatei automatisch verwalten' -Admin)
    } else {
        $det = ($pf | ForEach-Object { '{0}: {1} MB (Spitze {2} MB)' -f $_.Name, $_.AllocatedBaseSize, $_.PeakUsage }) -join "`n"
        Add-Finding performance pagefile ('Auslagerungsdatei: ' + $(if ($cs.AutomaticManagedPagefile) { 'automatisch' } else { 'manuell' })) 'ok' $det
    }


    # Visuelle Effekte
    $vfx = Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects' 'VisualFXSetting'
    if ($vfx -ne 2) { Add-Finding performance vfx 'Visuelle Effekte: Windows-Standard' 'info' '' 'Auf älterer Hardware »Für optimale Leistung anpassen« – bei deinem System kaum Unterschied.' @(New-Fix 'run:SystemPropertiesPerformance' 'Leistungsoptionen öffnen') }

    # Schnellstart
    if ((Get-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power' 'HiberbootEnabled') -eq 1) {
        Add-Finding performance faststart 'Schnellstart ist an' 'info' 'Beim »Herunterfahren« wird nicht wirklich neu gestartet – Treiberprobleme bleiben bestehen.' 'Bei seltsamen Fehlern lieber »Neu starten« statt Herunterfahren nutzen oder Schnellstart abschalten.' @(New-Fix 'faststart-off' 'Schnellstart abschalten' -Admin)
    }

    # Hintergrundlast: größte Prozesse
    $procs = Get-Process | Group-Object ProcessName | ForEach-Object { [pscustomobject]@{ N = $_.Name; MB = [math]::Round(($_.Group | Measure-Object WorkingSet64 -Sum).Sum / 1MB); CPU = [math]::Round(($_.Group | Measure-Object CPU -Sum).Sum) ; C = $_.Count } }
    Add-Finding performance procs 'Größte Speicherverbraucher gerade' 'info' (($procs | Sort-Object MB -Descending | Select-Object -First 12 | ForEach-Object { '{0,7} MB  {1} ({2}×), CPU-Zeit {3} s' -f $_.MB, $_.N, $_.C, $_.CPU }) -join "`n")

    # Windows-Updates
    try {
        # Suche läuft seit Scan-Start in eigenem Thread (Start-WuSearch); hier mit Restzeit des Limits einsammeln
        Start-WuSearch
        $wu = $Sync.Data.Wu; $ps = $wu.PS; $h = $wu.H
        $limit = if (Test-ServicingBusy) { 30000 } else { 120000 }
        $rest = [Math]::Max(0, $limit - [int]$wu.T.ElapsedMilliseconds)
        if (-not $h.AsyncWaitHandle.WaitOne($rest)) { try { $ps.BeginStop($null, $null) | Out-Null } catch { Write-PcLog "checks.ps1 (Block 487): $($_.Exception.GetType().Name)" }; throw 'Windows Update antwortet nicht (vermutlich Neustart ausstehend oder Update läuft gerade).' }
        $ups = @($ps.EndInvoke($h))
        if ($ps.HadErrors -and -not $ups.Count) { $e = $ps.Streams.Error | Select-Object -First 1; $ps.Dispose(); throw "Windows-Update-Suche fehlgeschlagen: $e" }
        $ps.Dispose()
        $sw = @($ups | Where-Object { $_.Type -eq 1 } | ForEach-Object Title)
        $dr = @($ups | Where-Object { $_.Type -eq 2 } | ForEach-Object Title)
        if ($sw.Count) {
            $sec = @($sw | Where-Object { $_ -match 'Sicherheit|Security|Kumulativ|Cumulative' }).Count
            Add-Finding performance winupdate "$($sw.Count) Windows-Update(s) verfügbar" $(if ($sec) { 'medium' } else { 'low' }) ($sw -join "`n") 'Updates schließen Sicherheitslücken. Danach ist meist ein Neustart nötig.' @((New-Fix 'wu-install:software' 'Windows-Updates jetzt installieren' -Admin -Risk medium -Confirm -Note 'Kann einige Minuten dauern, danach Neustart.'), (New-Fix 'open:ms-settings:windowsupdate' 'Windows Update öffnen'))
        } else { Add-Finding performance winupdate 'Windows ist aktuell' 'ok' }
        if ($dr.Count) {
            Add-Finding software drv-wu "$($dr.Count) Treiber-Update(s) über Windows Update" 'low' ($dr -join "`n") 'Von Microsoft geprüfte Herstellertreiber. Grafiktreiber besser über NVIDIA App/AMD Software aktualisieren.' @(New-Fix 'wu-install:drivers' 'Treiber-Updates installieren' -Admin -Risk medium -Confirm -Note 'Vorher wird ein Wiederherstellungspunkt erstellt. Evtl. Neustart nötig.')
        } else { Add-Finding software drv-wu 'Keine Treiber-Updates über Windows Update' 'ok' }
    } catch { Add-Finding performance winupdate 'Update-Suche nicht möglich' 'info' $_.Exception.Message }
}

# ================================================================ AUTOSTART & DIENSTE
$script:StartupSuggest = 'update|updater|helper|sync|icloud|apple|adobe|acrobat|teams|eadm|origin|epic|steam|discord|spotify|voicemod|gyazo|wallpaper|onedrive|skype|ccleaner|razer|logi|nzxt|cam|java|itunes|google|edge|opera|brave|battle\.net|ubisoft|uplay|gog|overwolf|cortana|lghub|icue|corsair|armoury|msi|dropbox|zoom|webex|anydesk|teamviewer|f\.lux|lightshot|sharex|obs|signal|whatsapp|telegram'
$script:StartupKeep = 'SecurityHealth|Rtk|Realtek|Windows Defender|nvidia|amd|igfx|Synaptics|Elan|ctfmon'

function Get-StartupItems {
    $out = New-Object System.Collections.Generic.List[object]
    $src = @(
        @{ Scope = 'HKCU-Run'; Key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'; Appr = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run' }
        @{ Scope = 'HKLM-Run'; Key = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run'; Appr = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run' }
        @{ Scope = 'HKLM-Run32'; Key = 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run'; Appr = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32' }
    )
    foreach ($s in $src) {
        $p = Get-ItemProperty -LiteralPath $s.Key -ErrorAction SilentlyContinue
        if (-not $p) { continue }
        foreach ($prop in $p.PSObject.Properties) {
            if ($prop.Name -like 'PS*') { continue }
            $ap = Get-RegValue $s.Appr $prop.Name
            $enabled = -not ($ap -and ($ap[0] -band 1))
            $out.Add([pscustomobject]@{ Name = $prop.Name; Cmd = "$($prop.Value)"; Scope = $s.Scope; Enabled = $enabled })
        }
    }
    $folders = @(
        @{ Scope = 'Folder-User'; Path = [Environment]::GetFolderPath('Startup'); Appr = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder' }
        @{ Scope = 'Folder-Common'; Path = [Environment]::GetFolderPath('CommonStartup'); Appr = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder' }
    )
    foreach ($f in $folders) {
        foreach ($i in @(Get-ChildItem -LiteralPath $f.Path -File -ErrorAction SilentlyContinue | Where-Object Name -ne 'desktop.ini')) {
            $ap = Get-RegValue $f.Appr $i.Name
            $cmd = $i.FullName
            if ($i.Extension -eq '.lnk') { try { $cmd = (New-Object -ComObject WScript.Shell).CreateShortcut($i.FullName).TargetPath } catch { Write-PcLog "checks.ps1 (Block 532): $($_.Exception.GetType().Name)" } }
            $out.Add([pscustomobject]@{ Name = $i.Name; Cmd = $cmd; Scope = $f.Scope; Enabled = -not ($ap -and ($ap[0] -band 1)) })
        }
    }
    $out
}

function Get-ExeFromCmd([string]$Cmd) {
    $c = [Environment]::ExpandEnvironmentVariables($Cmd.Trim())
    if ($c.StartsWith('"')) { return $c.Substring(1, $c.IndexOf('"', 1) - 1) }
    $m = [regex]::Match($c, '^(.+?\.(exe|cmd|bat|lnk|com))', 'IgnoreCase')
    if ($m.Success) { return $m.Groups[1].Value }
    return ($c -split ' ')[0]
}

function Test-Startup {
    $items = @(Get-StartupItems)
    $Sync.Data.Startup = $items
    $on = @($items | Where-Object Enabled)
    $sev = 'ok'; if ($on.Count -gt 20) { $sev = 'medium' } elseif ($on.Count -gt 12) { $sev = 'low' }
    Add-Finding startup startup-count "$($on.Count) Programme starten mit Windows" $sev (($on | ForEach-Object Name) -join ', ') 'Jedes Autostart-Programm verlängert den Start und frisst im Hintergrund RAM/CPU. Unten einzeln abschaltbar (rückgängig machbar).'
    foreach ($i in $on) {
        if ($i.Name -match $script:StartupKeep) { continue }
        $exe = Get-ExeFromCmd $i.Cmd
        $sigNote = ''; $isev = 'info'
        if ($i.Name -match $script:StartupSuggest -or $i.Cmd -match $script:StartupSuggest) { $isev = 'low' }
        if ($exe -and (Test-Path -LiteralPath $exe -ErrorAction SilentlyContinue)) {
            $sig = Get-AuthenticodeSignature -LiteralPath $exe -ErrorAction SilentlyContinue
            if ($sig -and $sig.Status -ne 'Valid') { $sigNote = "`nSignatur: $($sig.Status) – Herkunft prüfen!"; $isev = 'medium' }
            elseif ($sig.SignerCertificate) { $sigNote = "`nHerausgeber: " + ($sig.SignerCertificate.Subject -replace '^CN=("?)([^,"]+).*', '$2') }
        } elseif ($exe) { $sigNote = "`nDatei existiert nicht mehr – toter Eintrag."; $isev = 'low' }
        $admin = $i.Scope -like 'HKLM*' -or $i.Scope -eq 'Folder-Common'
        $key = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("$($i.Scope)|$($i.Name)"))
        $ico = ''; if ($exe -and $exe -match '(?i)\.(exe|lnk|ico)$' -and (Test-Path -LiteralPath $exe -ErrorAction SilentlyContinue)) { $ico = $exe }
        Add-Finding startup "st-$key" "Autostart: $($i.Name)" $isev ("{0}{1}" -f $i.Cmd, $sigNote) '' @(New-Fix "startup-off:$key" 'Autostart abschalten' -Admin:$admin -Note 'Wie im Task-Manager – jederzeit wieder einschaltbar.') -Icon $ico
    }
    $off = @($items | Where-Object { -not $_.Enabled })
    foreach ($i in $off) {
        $key = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("$($i.Scope)|$($i.Name)"))
        $admin = $i.Scope -like 'HKLM*' -or $i.Scope -eq 'Folder-Common'
        Add-Finding startup "st-$key" "Autostart (abgeschaltet): $($i.Name)" 'ok' $i.Cmd '' @(New-Fix "startup-on:$key" 'Wieder einschalten' -Admin:$admin)
    }
}

function Test-ScheduledTasks {
    $t = @(Get-ScheduledTask -ErrorAction SilentlyContinue | Where-Object { $_.TaskPath -notlike '\Microsoft\*' -and $_.State -ne 'Disabled' })
    $logon = @($t | Where-Object { $_.Triggers | Where-Object { $_.CimClass.CimClassName -in 'MSFT_TaskLogonTrigger', 'MSFT_TaskBootTrigger' } })
    $det = ($t | Sort-Object TaskName | ForEach-Object {
            $a = ($_.Actions | Select-Object -First 1).Execute
            '{0}{1}  →  {2}' -f $_.TaskPath, $_.TaskName, $a
        }) -join "`n"
    $sev = 'info'; if ($logon.Count -gt 10) { $sev = 'low' }
    Add-Finding startup tasks ("{0} Aufgaben von Drittanbietern geplant ({1} beim Anmelden/Start)" -f $t.Count, $logon.Count) $sev $det 'Updater verstecken sich oft hier. Unbekannte Einträge in der Aufgabenplanung prüfen.' @(New-Fix 'run:taskschd.msc' 'Aufgabenplanung öffnen')
}

$script:ServiceSuggest = 'GigabyteUpdateService|AdobeARMservice|AGSService|AGMService|Razer|RzActionSvc|CorsairService|LGHUB|NahimicService|ArmouryCrate|asus|MSI_|Killer|DtsApo|SteelSeries|NZXT|CAM|iCUE|SupportAssist|Dell|HP.*Analytics|Lenovo|Overwolf|BlueStacks|iMyFone|TeamViewer|AnyDesk|Origin|EABackgroundService|EpicOnlineServices|Wondershare|Glary|IObit|Bonjour|Apple Mobile|Skype'

function Test-Services {
    $svc = @(Get-CimInstance Win32_Service | Where-Object { $_.StartMode -eq 'Auto' -and $_.PathName -and $_.PathName -notmatch '\\Windows\\(system32|SysWOW64|servicing|Microsoft\.NET)\\' -and $_.PathName -notmatch 'Windows Defender|Microsoft\\Edge|MsMpEng' })
    Add-Finding startup svc-count "$($svc.Count) Dienste von Drittanbietern starten automatisch" 'info' (($svc | Sort-Object DisplayName | ForEach-Object { '{0} [{1}] – {2}' -f $_.DisplayName, $_.State, $_.Name }) -join "`n")
    foreach ($s in $svc) {
        if ($s.Name -match $script:ServiceSuggest -or $s.DisplayName -match $script:ServiceSuggest) {
            Add-Finding startup "svc-$($s.Name)" "Dienst: $($s.DisplayName)" 'low' "$($s.PathName)" 'Nicht nötig für den Betrieb – auf »Manuell« stellen (startet dann nur bei Bedarf).' @(New-Fix "svc-manual:$($s.Name)" 'Auf Manuell stellen' -Admin -Note 'Rückgängig: Dienste → Starttyp »Automatisch«.')
        }
    }
    $dead = @(Get-CimInstance Win32_Service | Where-Object { $_.StartMode -eq 'Auto' -and $_.State -ne 'Running' -and $_.ExitCode -ne 0 -and $_.Name -notmatch 'gupdate|edgeupdate|sppsvc|RemoteRegistry|MapsBroker|WbioSrvc|TrustedInstaller|BITS|wuauserv|GoogleUpdater' })
    if ($dead.Count) { Add-Finding startup svc-failed "$($dead.Count) automatische Dienste sind abgestürzt/nicht gestartet" 'low' (($dead | ForEach-Object { '{0} (Fehler {1})' -f $_.DisplayName, $_.ExitCode }) -join "`n") 'Zugehörige Programme reparieren oder deinstallieren.' }
}

# ================================================================ SICHERHEIT
function Test-Security {
    try {
        $mp = Get-MpComputerStatus -ErrorAction Stop
        if (-not $mp.AntivirusEnabled -or -not $mp.RealTimeProtectionEnabled) {
            $av = @(Get-CimInstance -Namespace root\SecurityCenter2 -ClassName AntiVirusProduct -ErrorAction SilentlyContinue | ForEach-Object displayName)
            $other = @($av | Where-Object { $_ -notmatch 'Defender' })
            if ($other.Count) { Add-Finding security av "Virenschutz: $($other -join ', ')" 'ok' 'Defender ist aus, weil ein anderer Virenschutz aktiv ist.' }
            else { Add-Finding security av 'Echtzeit-Virenschutz ist AUS' 'critical' '' 'Sofort einschalten!' @(New-Fix 'open:windowsdefender:' 'Windows-Sicherheit öffnen') }
        } else {
            $sev = 'ok'; $rec = ''; $fx = @()
            if ($mp.AntivirusSignatureAge -gt 3) { $sev = 'medium'; $rec = 'Virendefinitionen sind veraltet.'; $fx += New-Fix 'defender-update' 'Definitionen aktualisieren' }
            Add-Finding security av 'Microsoft Defender aktiv' $sev ("Definitionen {0} Tage alt, letzter Schnellscan vor {1} Tagen, letzter vollständiger Scan vor {2} Tagen" -f $mp.AntivirusSignatureAge, $mp.QuickScanAge, $(if ($mp.FullScanAge -gt 10000) { 'nie' } else { $mp.FullScanAge })) $rec $fx
            if ($mp.QuickScanAge -gt 7) { Add-Finding security av-scan 'Länger kein Virenscan' 'low' '' 'Schnellscan durchführen.' @(New-Fix 'defender-quickscan' 'Schnellscan starten (einige Minuten)') }
            if ($mp.FullScanAge -gt 180) { Add-Finding security av-full 'Noch nie / lange kein vollständiger Virenscan' 'info' '' 'Einmal einen vollständigen Scan laufen lassen (dauert 1–3 Std, läuft im Hintergrund).' @(New-Fix 'defender-fullscan' 'Vollständigen Scan starten' -Note 'Läuft im Hintergrund weiter, auch wenn das Tool fertig meldet.') }
        }
        try {
            $thr = @(Get-MpThreatDetection -ErrorAction Stop | Where-Object { $_.InitialDetectionTime -gt (Get-Date).AddDays(-60) })
            if ($thr.Count) {
                $names = @(Get-MpThreat -ErrorAction SilentlyContinue | ForEach-Object ThreatName)
                Add-Finding security threats "$($thr.Count) Bedrohung(en) in 60 Tagen erkannt" 'high' ($names -join "`n") 'In Windows-Sicherheit → Schutzverlauf prüfen, ob alles entfernt wurde.' @(New-Fix 'open:windowsdefender://threat' 'Schutzverlauf öffnen')
            }
        } catch { Write-PcLog "checks.ps1 (Block 623): $($_.Exception.GetType().Name)" }
        if ($script:IsAdmin) {
            $pref = Get-MpPreference
            $ex = @($pref.ExclusionPath) + @($pref.ExclusionProcess) | Where-Object { $_ -and $_ -notmatch 'N/A' }
            if ($ex.Count) { Add-Finding security av-excl "$($ex.Count) Ausnahmen im Virenschutz" 'low' ($ex -join "`n") 'Ausnahmen prüfen – Schadsoftware trägt sich hier gerne selbst ein.' @(New-Fix 'open:windowsdefender://threatsettings' 'Einstellungen öffnen') }
        }
    } catch { Add-Finding security av 'Defender-Status nicht lesbar' 'info' $_.Exception.Message }

    $avs = @(Get-CimInstance -Namespace root\SecurityCenter2 -ClassName AntiVirusProduct -ErrorAction SilentlyContinue | Where-Object { (([int]$_.productState -shr 12) -band 0xF) -eq 1 })
    if ($avs.Count -gt 1) { Add-Finding security av-multi "Mehrere aktive Virenscanner: $(($avs | ForEach-Object displayName) -join ', ')" 'high' '' 'Zwei Virenscanner bremsen sich gegenseitig aus. Nur einen behalten (Defender reicht).' }

    foreach ($fw in @(Get-NetFirewallProfile -ErrorAction SilentlyContinue)) {
        if (-not $fw.Enabled) { Add-Finding security "fw-$($fw.Name)" "Firewall ($($fw.Name)) ist AUS" 'high' '' 'Firewall einschalten.' @(New-Fix "firewall-on:$($fw.Name)" 'Firewall einschalten' -Admin) }
    }
    $lua = Get-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' 'EnableLUA'
    if ($lua -eq 0) { Add-Finding security uac 'Benutzerkontensteuerung (UAC) ist AUS' 'high' '' 'Jedes Programm hat volle Rechte. UAC wieder einschalten.' @(New-Fix 'uac-on' 'UAC einschalten (Neustart nötig)' -Admin) }
    elseif ((Get-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' 'ConsentPromptBehaviorAdmin') -eq 0) { Add-Finding security uac 'UAC fragt nie nach' 'medium' '' 'Benutzerkontensteuerung auf Standard stellen.' @(New-Fix 'uac-default' 'Auf Windows-Standard stellen' -Admin -Risk medium -Note 'Programme, die Adminrechte wollen, fragen danach wieder kurz nach.') }
    else { Add-Finding security uac 'Benutzerkontensteuerung aktiv' 'ok' }

    if ($script:IsAdmin) {
        try { $sb = Confirm-SecureBootUEFI -ErrorAction Stop; if ($sb) { Add-Finding security secureboot 'Secure Boot aktiv' 'ok' } else { Add-Finding security secureboot 'Secure Boot ist aus' 'low' '' 'Im BIOS einschalten (schützt vor Bootkits, manche Anti-Cheats verlangen es).' } } catch { Add-Finding security secureboot 'Secure Boot nicht verfügbar (Legacy-BIOS)' 'low' '' 'UEFI-Modus empfohlen.' }
        try { $tpm = Get-Tpm -ErrorAction Stop; if ($tpm.TpmReady) { Add-Finding security tpm 'TPM aktiv' 'ok' } else { Add-Finding security tpm 'TPM nicht bereit' 'low' '' 'Im BIOS fTPM/PTT einschalten.' } } catch { Write-PcLog "checks.ps1 (Block 644): $($_.Exception.GetType().Name)" }
        try {
            $smb = Get-SmbServerConfiguration -ErrorAction Stop
            if ($smb.EnableSMB1Protocol) { Add-Finding security smb1 'Veraltetes SMBv1 ist aktiv' 'high' 'Einfallstor für Würmer (WannaCry).' 'Abschalten.' @(New-Fix 'smb1-off' 'SMBv1 abschalten' -Admin) }
        } catch { Write-PcLog "checks.ps1 (Block 648): $($_.Exception.GetType().Name)" }
        try {
            $bl = @(Get-BitLockerVolume -ErrorAction Stop | Where-Object { $_.VolumeType -eq 'OperatingSystem' })
            if ($bl.Count) { Add-Finding security bitlocker ("BitLocker auf {1}: {0}" -f $bl[0].ProtectionStatus, $env:SystemDrive.TrimEnd(':')) 'info' '' $(if ("$($bl[0].ProtectionStatus)" -eq 'Off') { 'Optional: Laufwerk verschlüsseln, falls der PC gestohlen werden könnte. Wiederherstellungsschlüssel sicher aufbewahren!' }) }
        } catch { Write-PcLog "checks.ps1 (Block 652): $($_.Exception.GetType().Name)" }
    }
    $guest = Get-LocalUser -ErrorAction SilentlyContinue | Where-Object { $_.SID -like '*-501' -and $_.Enabled }
    if ($guest) { Add-Finding security guest 'Gastkonto ist aktiv' 'medium' '' 'Gastkonto deaktivieren.' @(New-Fix 'guest-off' 'Gastkonto deaktivieren' -Admin) }
    if ((Get-RegValue 'HKLM:\System\CurrentControlSet\Control\Terminal Server' 'fDenyTSConnections') -eq 0) { Add-Finding security rdp 'Remotedesktop ist eingeschaltet' 'low' '' 'Abschalten, wenn du ihn nicht nutzt.' @(New-Fix 'open:ms-settings:remotedesktop' 'Remotedesktop-Einstellungen') }
    $hosts = @(Get-Content "$env:windir\System32\drivers\etc\hosts" -ErrorAction SilentlyContinue | Where-Object { $_ -match '^\s*[^#\s]' })
    if ($hosts.Count) { Add-Finding security hosts "$($hosts.Count) Einträge in der hosts-Datei" 'low' (($hosts | Select-Object -First 15) -join "`n") 'Kann Werbeblocker sein – oder Schadsoftware, die Webseiten umleitet. Prüfen.' }
    if ((Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings' 'ProxyEnable') -eq 1) {
        Add-Finding security proxy 'Ein Proxy ist eingestellt' 'medium' (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings' 'ProxyServer') 'Wenn du ihn nicht selbst eingerichtet hast: Schadsoftware möglich.' @(New-Fix 'open:ms-settings:network-proxy' 'Proxy-Einstellungen öffnen')
    }
    $wu = Get-Service wuauserv -ErrorAction SilentlyContinue
    if ($wu -and $wu.StartType -eq 'Disabled') { Add-Finding security wu-off 'Windows Update ist deaktiviert' 'high' '' 'Ohne Updates bleiben Sicherheitslücken offen.' @(New-Fix 'wu-on' 'Windows Update wieder aktivieren' -Admin) }
}

# ================================================================ NETZWERK
function Test-Network {
    $ad = @(Get-NetAdapter -Physical -ErrorAction SilentlyContinue | Where-Object Status -eq 'Up')
    foreach ($a in $ad) {
        $sev = 'ok'; $rec = ''
        $wired = $a.MediaType -eq '802.3' -and $a.InterfaceDescription -notmatch 'Wi-?Fi|Wireless|WLAN|802\.11'
        if ($wired -and $a.ReceiveLinkSpeed -le 100000000) { $sev = 'medium'; $rec = 'Netzwerk läuft nur mit 100 Mbit/s. Meist defektes/altes LAN-Kabel (Cat5) oder Port – Kabel tauschen.' }
        Add-Finding network "nic-$($a.ifIndex)" ("{0}: {1}" -f $a.Name, $a.LinkSpeed) $sev "$($a.InterfaceDescription), Treiber $($a.DriverVersion) vom $($a.DriverDate)" $rec
    }
    $wl = (netsh wlan show interfaces 2>$null) -join "`n"
    $sig = [regex]::Match($wl, '(?m)^\s*[^:\r\n]+:\s*(\d+)\s*%').Groups[1].Value # einzige Prozentzeile = Signal (in jeder Sprache)
    if ($sig) {
        $s = [int]$sig; $sev = 'ok'; if ($s -lt 40) { $sev = 'high' } elseif ($s -lt 60) { $sev = 'medium' }
        Add-Finding network wifi "WLAN-Signal: $s %" $sev '' $(if ($sev -ne 'ok') { 'Für Spiele LAN-Kabel nutzen oder Router näher stellen.' })
    }
    $gw = (Get-NetRoute -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue | Sort-Object RouteMetric | Select-Object -First 1).NextHop
    # alle Ziele gleichzeitig, je 20 Pings im Abstand von 250 ms (vorher nacheinander mit 1 s Abstand: ~60 s)
    $targets = @(@(@{ N = 'Router'; H = $gw }, @{ N = 'Internet (1.1.1.1)'; H = '1.1.1.1' }, @{ N = 'Internet (8.8.8.8)'; H = '8.8.8.8' }) | Where-Object { $_.H })
    $pings = [PcOpt.Net]::PingMany([string[]]@($targets | ForEach-Object { [string]$_.H }), 20, 250, 1000)
    for ($ti = 0; $ti -lt $targets.Count; $ti++) {
        $t = $targets[$ti]
        $times = @($pings[$ti])
        $loss = [math]::Round((20 - $times.Count) / 20 * 100)
        if (-not $times.Count) { Add-Finding network "ping-$($t.H)" "$($t.N): nicht erreichbar" 'medium' ''; continue }
        $avg = [math]::Round(($times | Measure-Object -Average).Average)
        $jit = [math]::Round((($times | Select-Object -Skip 1 | ForEach-Object -Begin { $p = $times[0] } -Process { [math]::Abs($_ - $p); $p = $_ }) | Measure-Object -Average).Average)
        $sev = 'ok'; $rec = ''
        if ($loss -ge 5) { $sev = 'high'; $rec = 'Paketverlust führt zu Lags. Kabel/WLAN/Router prüfen.' } elseif ($loss -gt 0) { $sev = 'low'; $rec = 'Leichter Paketverlust.' }
        if ($t.N -eq 'Router' -and $avg -gt 10 -and $sev -eq 'ok') { $sev = 'low'; $rec = 'Router antwortet langsam – WLAN-Störung oder überlasteter Router.' }
        if ($t.N -ne 'Router' -and $avg -gt 60 -and $sev -eq 'ok') { $sev = 'low'; $rec = 'Hohe Latenz ins Internet.' }
        Add-Finding network "ping-$($t.H)" ("{0}: {1} ms, Schwankung {2} ms, Verlust {3} %" -f $t.N, $avg, $jit, $loss) $sev '' $rec
    }
    $dns = @(Get-DnsClientServerAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object ServerAddresses | ForEach-Object ServerAddresses | Select-Object -Unique)
    $sw = [Diagnostics.Stopwatch]::StartNew()
    try { $null = Resolve-DnsName ("example-{0}.com" -f (Get-Random)) -ErrorAction SilentlyContinue -DnsOnly } catch { Write-PcLog "checks.ps1 (Block 700): $($_.Exception.GetType().Name)" }
    $ms = $sw.ElapsedMilliseconds
    $sev = 'ok'; if ($ms -gt 300) { $sev = 'low' }
    Add-Finding network dns "DNS-Antwortzeit: $ms ms" $sev ("DNS-Server: " + ($dns -join ', ')) $(if ($sev -ne 'ok') { 'Schnelleren DNS nutzen (z. B. 1.1.1.1 oder 9.9.9.9).' }) @(New-Fix 'dns-flush' 'DNS-Cache leeren'), (New-Fix 'net-reset' 'Netzwerk komplett zurücksetzen' -Admin -Risk medium -Confirm -Note 'Setzt Winsock/TCP-IP zurück, Neustart nötig. Nur bei echten Verbindungsproblemen.')
}

# ================================================================ PROGRAMME & TREIBER
$script:Bloat = 'McAfee|Norton|Avast|AVG |Avira|WildTangent|CCleaner|Driver Booster|DriverPack|Driver Easy|DriverMax|IObit|Advanced SystemCare|PC Optimizer|Reimage|Restoro|Segurazo|ByteFence|Candy Crush|Booking\.com|Toolbar|Conduit|Babylon|Glary|Wise Care|Auslogics|WinOptimizer|Razer Cortex|Slimware|PC Cleaner|Opera Browser Assistant|Wondershare Helper|Hotspot Shield|Web Companion|Search Protect|MyPC Backup|Segurazo|OneLaunch|Wave Browser|Shift Browser|PDFsam'   # Bonjour nicht: braucht Apple-Gerätesupport (iPhone-Sync, AirPrint)

function Get-InstalledPrograms {
    $keys = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*'
    Get-ItemProperty $keys -ErrorAction SilentlyContinue | Where-Object { $_.DisplayName -and -not $_.SystemComponent -and -not $_.ParentKeyName } |
        Select-Object DisplayName, DisplayVersion, Publisher, InstallLocation, EstimatedSize, UninstallString, QuietUninstallString, PSChildName, InstallDate, DisplayIcon -Unique
}

function Test-Software {
    $progs = @($Sync.Data.Programs)
    if (-not $progs.Count) { $progs = @(Get-InstalledPrograms); $Sync.Data.Programs = $progs }
    $big = $progs | Where-Object EstimatedSize | Sort-Object EstimatedSize -Descending | Select-Object -First 15
    Add-Finding software progs "$($progs.Count) Programme installiert" 'info' (($big | ForEach-Object { '{0,9}  {1}{2}' -f (Format-Bytes ($_.EstimatedSize * 1KB)), $_.DisplayName, $(if ($_.InstallLocation) { "  ($($_.InstallLocation))" }) }) -join "`n") 'Die größten Programme. Was du nicht mehr nutzt, deinstallieren.' @(New-Fix 'open:ms-settings:appsfeatures' 'Apps-Einstellungen öffnen')
    foreach ($p in $progs | Where-Object { $_.DisplayName -match $script:Bloat }) {
        $fx = @(); if ($p.UninstallString) { $fx = @(New-Fix "uninstall:$($p.PSChildName)" 'Deinstallieren' -Confirm -Note 'Läuft still im Hintergrund, wenn das Programm es erlaubt – sonst öffnet sich sein Deinstallationsfenster.') }
        Add-Finding software "bloat-$($p.PSChildName)" "Unnötig/fragwürdig: $($p.DisplayName)" 'low' "$($p.Publisher) $($p.DisplayVersion)" 'Sogenannte »Optimierer«, Treiber-Updater, Fremd-Virenscanner und Toolbars schaden meist mehr als sie nützen.' $fx -Icon (Get-ProgramIcon $p)
    }
    $dups = @($progs | Group-Object { ($_.DisplayName -replace '[\d\.\(\)x\-]+', '' -replace '\s+', ' ').Trim() } | Where-Object { $_.Count -gt 1 -and $_.Name -notmatch 'Visual C\+\+|Redistributable|Runtime|SDK|Update|Language|Sprach|Microsoft \.NET|Windows Driver|Driver Package|AMD|NVIDIA|Intel' })
    if ($dups.Count) { Add-Finding software prog-dups "$($dups.Count) Programme mehrfach in verschiedenen Versionen" 'info' (($dups | Select-Object -First 15 | ForEach-Object { $_.Group.DisplayName -join ' | ' }) -join "`n") 'Alte Versionen deinstallieren, wenn nicht mehr gebraucht.' }

    # Vorinstallierte Store-Apps
    $appx = @(Get-AppxPackage -ErrorAction SilentlyContinue | Where-Object { $_.Name -match 'BingNews|BingWeather|BingSearch|GetHelp|Getstarted|SolitaireCollection|MicrosoftOfficeHub|People|WindowsFeedbackHub|ZuneVideo|Clipchamp|Todos|PowerAutomateDesktop|MixedReality|SkypeApp|king\.com|Disney|TikTok|Facebook|Instagram|AmazonVideo|BytedancePte|Microsoft\.549981C3F5F10|MicrosoftCorporationII\.QuickAssist|Microsoft\.Copilot|OutlookForWindows|Microsoft\.Windows\.DevHome|MicrosoftTeams' -and -not $_.IsFramework -and $_.SignatureKind -ne 'System' })
    foreach ($a in $appx) {
        Add-Finding software "appx-$($a.Name)" "Vorinstallierte App: $($a.Name)" 'low' "Version $($a.Version)" 'Wird von den meisten nie genutzt. Kann jederzeit wieder aus dem Store installiert werden.' @(New-Fix "appx-remove:$($a.PackageFullName)" 'Entfernen')
    }

    # Kaputte PATH-Einträge
    $bad = @(); foreach ($scope in 'User', 'Machine') {
        foreach ($p in ([Environment]::GetEnvironmentVariable('Path', $scope) -split ';' | Where-Object { $_ })) {
            if (-not (Test-Path -LiteralPath ([Environment]::ExpandEnvironmentVariables($p)) -ErrorAction SilentlyContinue)) { $bad += "[$scope] $p" }
        }
    }
    if ($bad.Count) {
        $fx = @(); if ($bad -match '^\[User\]') { $fx += New-Fix 'path-clean-user' 'Tote Einträge im Benutzer-PATH entfernen' }
        Add-Finding software path "$($bad.Count) tote Einträge in der PATH-Variable" 'low' ($bad -join "`n") 'Reste deinstallierter Programme.' $fx
    }

}

# ================================================================ STABILITÄT
function Test-Stability {
    try {
        $rel = Get-CimInstance Win32_ReliabilityStabilityMetrics -ErrorAction Stop | Sort-Object TimeGenerated -Descending | Select-Object -First 1
        if ($rel) {
            $v = [math]::Round($rel.SystemStabilityIndex, 1)
            $sev = 'ok'; if ($v -lt 3) { $sev = 'high' } elseif ($v -lt 6) { $sev = 'medium' } elseif ($v -lt 8) { $sev = 'low' }
            Add-Finding stability reliability "Windows-Zuverlässigkeitsindex: $v von 10" $sev '' 'Details im Zuverlässigkeitsverlauf.' @(New-Fix 'run:perfmon /rel' 'Zuverlässigkeitsverlauf öffnen')
        }
    } catch { Write-PcLog "checks.ps1 (Block 755): $($_.Exception.GetType().Name)" }
    $crash = Get-RecentEvents -Log Application -Days 14 -Ids 1000 -Provider 'Application Error'
    if ($crash.Count) {
        $g = $crash | Group-Object { $_.Properties[0].Value } | Sort-Object Count -Descending
        $sev = 'info'; if (($g | Select-Object -First 1).Count -ge 5) { $sev = 'medium' } elseif ($crash.Count -ge 3) { $sev = 'low' }
        Add-Finding stability app-crash "$($crash.Count) Programmabstürze in 14 Tagen" $sev (($g | Select-Object -First 10 | ForEach-Object { '{0,3}×  {1}' -f $_.Count, $_.Name }) -join "`n") 'Häufig abstürzende Programme neu installieren/aktualisieren. Viele verschiedene Abstürze → RAM/Übertaktung prüfen.'
    } else { Add-Finding stability app-crash 'Keine Programmabstürze in 14 Tagen' 'ok' }
    $hang = Get-RecentEvents -Log Application -Days 14 -Ids 1002 -Provider 'Application Hang'
    if ($hang.Count) { Add-Finding stability app-hang "$($hang.Count)× »Programm reagiert nicht« in 14 Tagen" 'info' (($hang | Group-Object { $_.Properties[0].Value } | Sort-Object Count -Descending | Select-Object -First 8 | ForEach-Object { '{0,3}×  {1}' -f $_.Count, $_.Name }) -join "`n") }

    $diskEv = @()
    foreach ($p in 'Ntfs', 'disk', 'stornvme', 'storahci', 'Microsoft-Windows-Ntfs') { $diskEv += Get-RecentEvents -Log System -Days 30 -Provider $p -Level 1, 2, 3 }
    $diskEv = @($diskEv | Where-Object { $_.Id -in 7, 11, 15, 50, 51, 55, 57, 98, 129, 140, 153 })
    if ($diskEv.Count) { Add-Finding stability disk-events "$($diskEv.Count) Laufwerks-/Dateisystemfehler in 30 Tagen" 'high' (($diskEv | Select-Object -First 8 | ForEach-Object { '{0:dd.MM. HH:mm}  {1} {2}: {3}' -f $_.TimeCreated, $_.ProviderName, $_.Id, (($_.Message -split "`n")[0]) }) -join "`n") 'Kabel (SATA) prüfen, SMART-Werte ansehen, Backup machen.' }
    else { Add-Finding stability disk-events 'Keine Laufwerksfehler im Systemprotokoll' 'ok' }

    $svcCrash = Get-RecentEvents -Log System -Days 14 -Ids 7031, 7034 -Provider 'Service Control Manager'
    if ($svcCrash.Count) { Add-Finding stability svc-crash "$($svcCrash.Count) Dienst-Abstürze in 14 Tagen" 'low' (($svcCrash | Group-Object { $_.Properties[0].Value } | Sort-Object Count -Descending | Select-Object -First 8 | ForEach-Object { '{0,3}×  {1}' -f $_.Count, $_.Name }) -join "`n") }

    $errs = Get-RecentEvents -Log System -Days 7 -Level 1, 2
    if ($errs.Count) {
        Add-Finding stability sys-errors "$($errs.Count) Systemfehler in 7 Tagen" $(if ($errs.Count -gt 100) { 'low' } else { 'info' }) (($errs | Group-Object ProviderName | Sort-Object Count -Descending | Select-Object -First 10 | ForEach-Object { '{0,4}×  {1}' -f $_.Count, $_.Name }) -join "`n") 'Einige Fehler sind normal. Auffällig sind viele gleiche Einträge.'
    }
    $md = @(Get-ChildItem "$env:windir\Minidump" -Filter *.dmp -ErrorAction SilentlyContinue)
    if ($md.Count) { Add-Finding stability minidumps "$($md.Count) Bluescreen-Dumps vorhanden" $(if ($md | Where-Object LastWriteTime -gt (Get-Date).AddDays(-30)) { 'high' } else { 'info' }) (($md | Sort-Object LastWriteTime -Descending | Select-Object -First 5 | ForEach-Object { '{0:dd.MM.yyyy HH:mm}  {1}' -f $_.LastWriteTime, $_.Name }) -join "`n") 'Mit WhoCrashed auswerten, um den Verursacher (Treiber) zu finden.' }

    # Systemdateien
    $fx = @((New-Fix 'sfc' 'Systemdateien prüfen & reparieren (SFC, ~10 Min)' -Admin), (New-Fix 'dism-restore' 'Windows-Abbild reparieren (DISM, ~15 Min)' -Admin))
    if ($script:IsAdmin) {
        $o = if (Test-ServicingBusy) { $null } else { Invoke-NativeTimeout 'dism.exe' '/Online /Cleanup-Image /ScanHealth /English' 240 }
        if ($null -eq $o) { Add-Finding stability dism 'Systemabbild-Prüfung übersprungen' 'info' 'Windows-Wartung ist gerade blockiert (Neustart ausstehend).' 'Nach einem Neustart erneut scannen.' $fx }
        elseif ($o -match 'No component store corruption detected') { Add-Finding stability dism 'Windows-Systemabbild ist intakt' 'ok' '' 'Optional trotzdem SFC laufen lassen.' $fx }
        elseif ($o -match 'repairable|corrupt') { Add-Finding stability dism 'Windows-Systemabbild ist BESCHÄDIGT' 'high' ($o -split "`n" | Select-Object -Last 4) 'Erst DISM-Reparatur, danach SFC ausführen.' $fx }
        else { Add-Finding stability dism 'Systemabbild-Prüfung ohne klares Ergebnis' 'info' ($o -split "`n" | Select-Object -Last 4) '' $fx }
    } else { Add-Finding stability dism 'Systemdateien-Prüfung braucht Adminrechte' 'info' '' '' $fx }

    # Wiederherstellungspunkte
    if ($script:IsAdmin) {
        $rp = @(Get-ComputerRestorePoint -ErrorAction SilentlyContinue)
        if (-not $rp.Count) { Add-Finding stability restore 'Keine Wiederherstellungspunkte' 'medium' '' "Computerschutz für $env:SystemDrive einschalten – rettet dich nach kaputten Treibern/Updates." @(New-Fix 'restore-enable' 'Computerschutz einschalten + Punkt erstellen' -Admin) }
        else { Add-Finding stability restore ("{0} Wiederherstellungspunkte, neuester vom {1:dd.MM.yyyy}" -f $rp.Count, ($rp | Sort-Object SequenceNumber | Select-Object -Last 1).ConvertToDateTime(($rp | Sort-Object SequenceNumber | Select-Object -Last 1).CreationTime)) 'ok' '' '' @(New-Fix 'restore-point' 'Jetzt Wiederherstellungspunkt erstellen' -Admin) }
    }
}

# ================================================================ GAMING
function Test-Gaming {
    $gm = Get-RegValue 'HKCU:\Software\Microsoft\GameBar' 'AutoGameModeEnabled'
    if ($gm -eq 0) { Add-Finding gaming gamemode 'Spielmodus ist aus' 'low' '' 'Spielmodus priorisiert Spiele und pausiert Updates beim Zocken.' @(New-Fix 'gamemode-on' 'Spielmodus einschalten') }
    else { Add-Finding gaming gamemode 'Spielmodus aktiv' 'ok' }

    $dvr = Get-RegValue 'HKCU:\System\GameConfigStore' 'GameDVR_Enabled'
    $cap = Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\GameDVR' 'AppCaptureEnabled'
    if ($dvr -eq 1 -or $cap -eq 1) { Add-Finding gaming gamedvr 'Xbox-Hintergrundaufnahme (Game DVR) ist an' 'low' '' 'Nimmt ständig im Hintergrund auf und kostet FPS. Abschalten, wenn du das nicht nutzt (NVIDIA ShadowPlay/OBS sind besser).' @(New-Fix 'gamedvr-off' 'Hintergrundaufnahme abschalten') }

    $hags = Get-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers' 'HwSchMode'
    if ($hags -eq 1) { Add-Finding gaming hags 'Hardwarebeschleunigte GPU-Planung ist aus' 'info' '' 'Bei RTX/RX-Karten meist leicht besser (nötig für DLSS Frame Generation). Neustart nötig.' @(New-Fix 'hags-on' 'GPU-Planung einschalten' -Admin) }
    elseif ($hags -eq 2) { Add-Finding gaming hags 'Hardwarebeschleunigte GPU-Planung aktiv' 'ok' }

    $ms = Get-RegValue 'HKCU:\Control Panel\Mouse' 'MouseSpeed'
    if ("$ms" -eq '1') { Add-Finding gaming mouse 'Mausbeschleunigung (»Zeigerpräzision verbessern«) ist an' 'low' '' 'Für Spiele aus: gleiche Handbewegung = gleiche Strecke.' @(New-Fix 'mouseaccel-off' 'Mausbeschleunigung abschalten') }

    # Bildwiederholrate
    foreach ($g in @(Get-CimInstance Win32_VideoController | Where-Object { $_.CurrentRefreshRate -and $_.MaxRefreshRate })) {
        if ($g.MaxRefreshRate -gt $g.CurrentRefreshRate + 5 -and $g.MaxRefreshRate -lt 400) {
            Add-Finding gaming refresh ("Monitor läuft mit {0} Hz, möglich wären bis {1} Hz" -f $g.CurrentRefreshRate, $g.MaxRefreshRate) 'medium' "$($g.Name)" 'In Anzeige → Erweiterte Anzeige die höchste Bildwiederholrate wählen. Bei DisplayPort/HDMI 2.0+ Kabel bleiben.' @(New-Fix 'open:ms-settings:display-advanced' 'Erweiterte Anzeige öffnen')
        }
    }

    # Anti-Cheat-Treiber
    Add-Type -AssemblyName System.ServiceProcess
    $drv = @([System.ServiceProcess.ServiceController]::GetDevices() | ForEach-Object ServiceName)  # statt Win32_SystemDriver (~6 s)
    $ac = @()
    if ($drv -match '^vgk$') { $ac += 'Riot Vanguard (läuft immer ab Systemstart)' }
    if ($drv -match '^xhunter1$|xigncode') { $ac += 'XIGNCODE3 (z. B. Black Desert)' }
    if ($drv -match 'EasyAntiCheat') { $ac += 'Easy Anti-Cheat' }
    if ($drv -match '^BEDaisy$') { $ac += 'BattlEye' }
    if ($drv -match 'FACEIT') { $ac += 'FACEIT' }
    if ($drv -match '^ACE-') { $ac += 'ACE (Tencent)' }
    if ($ac.Count -ge 2) { Add-Finding gaming anticheat "$($ac.Count) Kernel-Anti-Cheats installiert" 'low' ($ac -join "`n") 'Mehrere Anti-Cheats können sich stören (falsche »Datei beschädigt«-Meldungen, Abstürze). Vanguard nur aktiv lassen, wenn du Valorant/LoL spielst.' }

    $ov = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -match '^(RTSS|MSIAfterburner|Overwolf|Medal|FPSMonitor|GeForceExperience|NVIDIA Overlay|RazerCortex|Voicemod.*|NZXT CAM|wallpaper(32|64)|lively)$' } | ForEach-Object ProcessName | Select-Object -Unique)
    if ($ov.Count) { Add-Finding gaming overlays "Overlays/Hook-Programme laufen: $($ov -join ', ')" 'info' '' 'Overlays und Programme, die sich in Spiele einklinken, kosten FPS und können Anti-Cheat-Warnungen auslösen. Testweise schließen.' }

    # Black Desert: Dateiintegrität
    $bdo = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue | Where-Object DisplayName -match 'Black Desert' | Select-Object -First 1
    if ($bdo.InstallLocation) {
        $log = Join-Path $bdo.InstallLocation 'update.log'
        if (Test-Path $log) {
            $cut = (Get-Date).AddDays(-14).ToString('yyyy-MM-dd')
            $crc = @(Select-String -Path $log -Pattern 'failed to check crc' -ErrorAction SilentlyContinue | Where-Object { $_.Line.Substring(0, 10) -ge $cut })
            if ($crc.Count) { Add-Finding gaming bdo-crc "Black Desert: $($crc.Count) beschädigte Spieldateien in 14 Tagen repariert" 'medium' (($crc | Select-Object -Last 10 | ForEach-Object { $_.Line.Substring(0, [math]::Min(120, $_.Line.Length)) }) -join "`n") 'Dateien, die zwischen zwei Prüfungen kaputtgehen, deuten auf RAM-Instabilität (XMP) oder Laufwerksprobleme hin.' }
            else { Add-Finding gaming bdo-crc 'Black Desert: keine beschädigten Dateien in 14 Tagen' 'ok' }
        }
    }
}

# ================================================================ ABLAUF
# Zeitlimits je Schritt in Sekunden (Standard 90). Großzügig über den gemessenen Laufzeiten, aber nie unbegrenzt.
$script:StepLimits = @{ 'Dateisysteme' = 300; 'Datenmüll' = 240; 'Aufteilung' = 150; 'Duplikate' = 150; 'Updates' = 180; 'Systemdateien' = 300; 'Tiefenprüfung' = 120; 'Leistung & Updates' = 150 }

# Arbeits-Runspace mit allen Engine-Funktionen; $Sync ist dieselbe (synchronisierte) Tabelle wie im Hauptablauf
function New-StepWorker {
    $rs = [RunspaceFactory]::CreateRunspace()
    $rs.ApartmentState = 'STA'; $rs.ThreadOptions = 'ReuseThread'
    $rs.Open()
    $rs.SessionStateProxy.SetVariable('Sync', $Sync)
    $ps = [PowerShell]::Create(); $ps.Runspace = $rs
    $files = 'common.ps1', 'checks.ps1', 'layout.ps1', 'settings.ps1', 'debloat.ps1', 'hwdeep.ps1', 'fixes.ps1', 'plain.ps1'
    [void]$ps.AddScript('param($d, $f) $ErrorActionPreference = ''Continue''; $ProgressPreference = ''SilentlyContinue''; foreach ($x in $f) { . (Join-Path $d $x) }').AddArgument($Sync.EngineDir).AddArgument($files)
    $h = $ps.BeginInvoke()
    if (-not $h.AsyncWaitHandle.WaitOne(60000)) { try { [void]$ps.BeginStop($null, $null) } catch { Write-PcLog "checks.ps1 (Block 865): $($_.Exception.GetType().Name)" }; throw 'Engine-Dateien ließen sich nicht laden' }
    [void]$ps.EndInvoke($h); $ps.Dispose()
    @{ Runspace = $rs }
}

# Momentaufnahme der Aktivität: eigener Prozess (nur CPU), seine im Schritt gestarteten Unterprozesse (CPU + I/O)
# und auf Wunsch die Windows-Wartung (wuauserv-svchost, TiWorker, TrustedInstaller, MoUsoCoreWorker).
# Ergebnis: Tabelle PID -> [double] Aktivitätswert (CPU in ms + I/O in KB); eigener Prozess unter Schlüssel 'own'.
function Get-StepActivity([datetime]$Since, [int[]]$ExtraPids, [switch]$Servicing) {
    $all = @(Get-CimInstance Win32_Process -Property ProcessId, ParentProcessId, Name, KernelModeTime, UserModeTime, ReadTransferCount, WriteTransferCount, OtherTransferCount, CreationDate -OperationTimeoutSec 8 -ErrorAction Stop)
    $kids = @{}
    foreach ($p in $all) { $pp = [int]$p.ParentProcessId; if (-not $kids.ContainsKey($pp)) { $kids[$pp] = New-Object System.Collections.ArrayList }; [void]$kids[$pp].Add($p) }
    $snap = @{}
    $q = New-Object System.Collections.Queue; $q.Enqueue([int]$PID); $seen = @{ [int]$PID = $true }
    while ($q.Count) {
        $id = $q.Dequeue()
        if (-not $kids.ContainsKey($id)) { continue }
        foreach ($c in $kids[$id]) {
            $cid = [int]$c.ProcessId
            if ($seen.ContainsKey($cid) -or ($c.CreationDate -and $c.CreationDate -lt $Since.AddSeconds(-2))) { continue }
            $seen[$cid] = $true; $q.Enqueue($cid)
            $snap["$cid"] = ([double]$c.KernelModeTime + [double]$c.UserModeTime) / 10000 + ([double]$c.ReadTransferCount + [double]$c.WriteTransferCount + [double]$c.OtherTransferCount) / 1024
        }
    }
    foreach ($p in $all) {
        $isSvc = $Servicing -and ($p.Name -in 'TiWorker.exe', 'TrustedInstaller.exe', 'MoUsoCoreWorker.exe', 'msiexec.exe' -or @($ExtraPids) -contains [int]$p.ProcessId)
        if ($isSvc) { $snap["$([int]$p.ProcessId)"] = ([double]$p.KernelModeTime + [double]$p.UserModeTime) / 10000 + ([double]$p.ReadTransferCount + [double]$p.WriteTransferCount + [double]$p.OtherTransferCount) / 1024 }
        if ([int]$p.ProcessId -eq $PID) { $snap['own'] = ([double]$p.KernelModeTime + [double]$p.UserModeTime) / 10000 }
    }
    $snap
}

# Schritt im Arbeits-Runspace ausführen. Ergebnis @{ TimedOut; Skipped ('user'|'idle'|$null); IdleSec; Error }.
# Bei Zeitüberschreitung, Überspringen (Datei skip.flag mit Schrittindex) oder Leerlauf (keine CPU/I/O-Aktivität
# über -IdleSec) wird der Runspace aufgegeben und nicht abgewartet (ein hängender Systemaufruf lässt sich oft nicht sauber stoppen).
function Invoke-StepWorker($W, [scriptblock]$Step, [int]$Seconds, [int]$Index = -1, [int]$IdleSec = 0, [switch]$Servicing) {
    $ps = [PowerShell]::Create(); $ps.Runspace = $W.Runspace
    [void]$ps.AddScript('param($s) try { $null = & ([scriptblock]::Create($s)) } catch { "ERR|$($_.Exception.Message)`n$($_.InvocationInfo.PositionMessage)" }').AddArgument($Step.ToString())
    $t0 = Get-Date
    $flag = if ($Sync.Root) { Join-Path $Sync.Root 'skip.flag' } else { $null }
    $svcPids = @()
    if ($Servicing) { try { $svcPids = @(Get-CimInstance Win32_Service -Filter "Name='wuauserv' OR Name='UsoSvc' OR Name='BITS'" -OperationTimeoutSec 8 -ErrorAction Stop | Where-Object { $_.ProcessId } | ForEach-Object { [int]$_.ProcessId }) } catch { Write-PcLog "checks.ps1 (Block 906): $($_.Exception.GetType().Name)" } }
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $h = $ps.BeginInvoke()
    $why = $null; $lastAct = 0.0; $prev = $null; $nextPoll = 5.0; $noteMin = 0; $idle = 0.0
    while (-not $h.AsyncWaitHandle.WaitOne(1000)) {
        $el = $sw.Elapsed.TotalSeconds
        if ($el -ge $Seconds) { $why = 'timeout'; break }
        if ($flag -and [IO.File]::Exists($flag)) {
            $c = try { [IO.File]::ReadAllText($flag).Trim() } catch { '' }
            try { [IO.File]::Delete($flag) } catch { Write-PcLog "checks.ps1 (Block 915): $($_.Exception.GetType().Name)" }
            if ($c -eq '' -or $c -eq "$Index") { $why = 'user'; break }   # andere Zahl = veraltet, nur entfernen
        }
        if ($IdleSec -gt 0 -and $el -ge $nextPoll) {
            $nextPoll = $el + 5
            $snap = try { Get-StepActivity $t0 $svcPids -Servicing:$Servicing } catch { $null }
            if (-not $snap) { $lastAct = $el }   # Messung nicht möglich -> nicht als Leerlauf werten
            elseif ($prev) {
                $act = $false
                foreach ($k in $snap.Keys) {
                    $d = $snap[$k] - $(if ($prev.ContainsKey($k)) { $prev[$k] } else { 0 })
                    if (($k -eq 'own' -and $d -gt 150) -or ($k -ne 'own' -and ($d -gt 30 -or -not $prev.ContainsKey($k)))) { $act = $true; break }
                }
                if ($act) { $lastAct = $el }
            }
            if ($snap) { $prev = $snap }
            $idle = $el - $lastAct
            if ($idle -ge $IdleSec) { $why = 'idle'; break }
            $m = [int][math]::Floor($idle / 60)
            if ($m -lt 1) { $noteMin = 0 }
            elseif ($m -gt $noteMin) { $noteMin = $m; Send-StepNote ("Seit {0} min kein Rechen- oder Festplattenzugriff messbar – bei {1} min wird übersprungen" -f $m, [int][math]::Ceiling($IdleSec / 60)) }
        }
    }
    if ($why) {
        try { [void]$ps.BeginStop($null, $null) } catch { Write-PcLog "checks.ps1 (Block 939): $($_.Exception.GetType().Name)" }
        # Unterprozesse dieses Schritts (dism, winget, Installer …) mitbeenden, sonst laufen sie weiter
        try {
            foreach ($c in @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$PID" -OperationTimeoutSec 10 -ErrorAction Stop | Where-Object { $_.CreationDate -ge $t0.AddSeconds(-1) })) {
                & taskkill.exe /T /F /PID $c.ProcessId 2>$null | Out-Null
            }
        } catch { Write-PcLog "checks.ps1 (Block 945): $($_.Exception.GetType().Name)" }
        return @{ TimedOut = ($why -eq 'timeout'); Skipped = $(if ($why -ne 'timeout') { $why } else { $null }); IdleSec = [int]$idle; Error = $null }
    }
    $err = $null
    try { $err = (@($ps.EndInvoke($h)) | Where-Object { "$_" -like 'ERR|*' } | ForEach-Object { "$_".Substring(4) }) -join "`n" } catch { $err = $_.Exception.Message }
    $ps.Dispose()
    @{ TimedOut = $false; Skipped = $null; IdleSec = 0; Error = $(if ($err) { $err } else { $null }) }
}

# Grund für einen übersprungenen Schritt (für @E und Ergebnisse)
function Get-SkipReason($R) {
    if ($R.Skipped -eq 'user') { return 'Vom Nutzer übersprungen' }
    'Keine Aktivität seit {0} min – übersprungen' -f [int][math]::Max(1, [math]::Round($R.IdleSec / 60))
}

function Invoke-FullScan {
    $Sync.Findings.Clear(); $Sync.Data = @{}; $Sync.FixResults = @{}
    $Sync.State = 'scanning'
    $start = Get-Date
    Write-PcLog ("Scan gestartet{0}" -f $(if ($script:IsAdmin) { ' (Admin)' } else { ' (ohne Adminrechte – manche Prüfungen eingeschränkt)' }))
    $steps = @(
        @('Hardware>Systemübersicht', { Get-SystemSummary }),
        @('Hardware>Prozessor', { Test-Cpu }),
        @('Hardware>Arbeitsspeicher', { Test-Memory }),
        @('Hardware>Laufwerks-Gesundheit', { Test-Disks }),
        @('Hardware>Grafikkarte', { Test-Gpu }),
        @('Hardware>Sensoren', { Test-Sensors }),
        @('Hardware>Hardware-Fehler', { Test-HardwareEvents }),
        @('Hardware>Geräte', { Test-Devices }),
        @('Hardware>BIOS', { Test-Bios }),
        @('Hardware>Tiefenprüfung', { Test-DeepHardware }),
        @('Hardware>Akku', { Test-Battery }),
        @('Laufwerke>Speicherplatz', { Test-Volumes }),
        @('Laufwerke>TRIM', { Test-Trim }),
        @('Laufwerke>Dateisysteme', { Test-FileSystems }),
        @('Laufwerke>Benutzerordner', { Test-KnownFolders }),
        @('Laufwerke>Programmliste', { $Sync.Data.Programs = @(Get-InstalledPrograms) }),
        @('Laufwerke>Spiele', { Test-Games }),
        @('Laufwerke>Aufteilung', { Test-DriveLayout }),
        @('Laufwerke>Duplikate', { Test-Duplicates }),
        @('Laufwerke>Downloads', { Test-Downloads }),
        @('System>Datenmüll', { Test-Cleanup }),
        @('System>Leistung & Updates', { Test-Performance }),
        @('System>Autostart', { Test-Startup }),
        @('System>Aufgaben', { Test-ScheduledTasks }),
        @('System>Dienste', { Test-Services }),
        @('Sicherheit>Schutz', { Test-Security }),
        @('Sicherheit>Netzwerk', { Test-Network }),
        @('Sicherheit>Windows-Einstellungen', { Test-OsSettings }),
        @('System>Entschlacken', { Test-Debloat }),
        @('Software>Programme', { Test-Software }),
        @('Software>Treiber', { Test-Drivers }),
        @('Software>Ungenutzte Programme', { Test-ProgramUsage }),
        @('Software>Updates', { Test-ProgramUpdates }),
        @('Stabilität>Systemdateien', { Test-Stability }),
        @('Stabilität>Gaming', { Test-Gaming })
    )
    Send-EngineLine ("@T|" + (($steps | ForEach-Object { $_[0] }) -join ";"))
    try { Start-WuSearch } catch { Write-PcLog "Windows-Update-Suche: $($_.Exception.Message)" }
    # Jeder Schritt läuft in einem eigenen Arbeits-Runspace mit hartem Zeitlimit. Hängt ein Windows-Befehl
    # (DISM, WMI, Aufgabenplanung …), wird der Schritt abgebrochen und der Scan geht mit einem frischen Runspace weiter.
    $worker = $null
    for ($i = 0; $i -lt $steps.Count; $i++) {
        $name = $steps[$i][0]; $short = $name.Split('>')[-1]
        $limit = if ($script:StepLimits.ContainsKey($short)) { $script:StepLimits[$short] } else { 90 }
        $Sync.Progress = [int]($i / $steps.Count * 100)
        $Sync.CurStep = $i
        Send-EngineLine "@S|$i|$limit|0"
        $sw = [Diagnostics.Stopwatch]::StartNew(); $st = 'ok'; $why = ''
        if (-not $worker) { try { $worker = New-StepWorker } catch { Write-PcLog "Arbeits-Runspace: $($_.Exception.Message)" } }
        if ($worker) {
            # Leerlauf-Erkennung: Schritte, die auf Windows-Wartung warten (Windows Update, DISM-Komponentenspeicher in »Datenmüll«),
            # arbeiten in Systemdiensten (TiWorker/TrustedInstaller) → längere Grenze, diese Prozesse zählen als Aktivität
            $wu = $short -in 'Leistung & Updates', 'Treiber', 'Updates', 'Systemdateien', 'Datenmüll', 'Entschlacken'
            $r = Invoke-StepWorker $worker $steps[$i][1] $limit -Index $i -IdleSec $(if ($wu) { 300 } else { 180 }) -Servicing:$wu
            if ($r.Skipped) {
                $st = 'skip'; $worker = $null; $why = Get-SkipReason $r
                Add-Finding stability "skip-$i" "Prüfung »$short« übersprungen" 'info' "$why. Der Rest des Scans lief normal weiter."
                Write-PcLog "${short}: $why"
            } elseif ($r.TimedOut) {
                $st = 'timeout'; $worker = $null; $why = "Zeitlimit $limit s überschritten"
                Add-Finding stability "timeout-$i" "Prüfung »$short« abgebrochen (Zeitlimit $limit s)" 'info' 'Ein Windows-Befehl hat nicht rechtzeitig geantwortet. Diese Prüfung wurde übersprungen, der Rest des Scans lief normal weiter. Meist hilft ein Neustart des PCs.'
                Write-PcLog "${short}: nach $limit s abgebrochen – Windows hat nicht geantwortet"
            } elseif ($r.Error) {
                $st = 'err'; $why = Format-Reason $r.Error; Add-Finding stability "err-$i" "Prüfung »$short« fehlgeschlagen" 'info' $r.Error
            }
        } else {
            try { & $steps[$i][1] } catch { $st = 'err'; $why = Format-Reason $_.Exception.Message; Add-Finding stability "err-$i" "Prüfung »$short« fehlgeschlagen" 'info' "$($_.Exception.Message)`n$($_.InvocationInfo.PositionMessage)" }
        }
        Send-EngineLine ("@E|{0}|{1}|{2}|{3}" -f $i, [int]$sw.Elapsed.TotalMilliseconds, $st, (Format-Reason $why))
        Write-PcLog ('{0} – {1:N1} s' -f $short, $sw.Elapsed.TotalSeconds)
    }
    $Sync.CurStep = -1
    if ($worker) { try { $worker.Runspace.Dispose() } catch { Write-PcLog "checks.ps1 (Block 1038): $($_.Exception.GetType().Name)" } }
    try { Set-SimpleView } catch { Write-PcLog "Klartext-Schicht: $($_.Exception.Message)" }
    $scores = Get-Scores
    $report = [ordered]@{ time = (Get-Date).ToString('s'); duration = [int]((Get-Date) - $start).TotalSeconds; admin = [bool]$script:IsAdmin; system = $Sync.System; scores = $scores; groups = $Sync.GroupText; findings = @($Sync.Findings) }
    $Sync.Report = $report
    try {
        $dir = Join-Path $Sync.Root 'reports'
        if (-not (Test-Path $dir)) { New-Item -ItemType Directory $dir | Out-Null }
        $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $dir ('scan-{0:yyyyMMdd-HHmmss}.json' -f (Get-Date))) -Encoding UTF8
    } catch { Write-PcLog "checks.ps1 (Block 1047): $($_.Exception.GetType().Name)" }
    Set-ScanProgress 100 'Fertig'
    Write-PcLog ("Scan fertig: {0} Funde, Gesamtnote {1}/100" -f $Sync.Findings.Count, $scores.overall)
    $Sync.State = 'done'
}
