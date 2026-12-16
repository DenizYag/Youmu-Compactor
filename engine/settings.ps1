# Windows-Einstellungen, Treiber, Sensoren, Rückgängig-Protokoll

# ---------------------------------------------------------------- Einstellungs-Regeln
# grp: privacy | security | comfort ; missing: so gilt ein fehlender Wert (bad = Windows-Standard ist »an«)
$script:CDM = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager'
$script:Tweaks = @(
    @{ id = 'file-ext'; grp = 'security'; sev = 'medium'; path = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced'; name = 'HideFileExt'; good = 0; missing = 'bad'
        bad = 'Dateiendungen sind ausgeblendet'; ok = 'Dateiendungen werden angezeigt'; why = 'Schadsoftware tarnt sich gern als »Rechnung.pdf.exe«. Mit sichtbaren Endungen erkennst du das sofort.'; label = 'Dateiendungen anzeigen'; explorer = $true }
    @{ id = 'autoplay'; grp = 'security'; sev = 'low'; path = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\AutoplayHandlers'; name = 'DisableAutoplay'; good = 1; missing = 'bad'
        bad = 'Automatische Wiedergabe für USB-Sticks/Datenträger ist an'; ok = 'Automatische Wiedergabe ist aus'; why = 'Fremde USB-Sticks können sonst direkt Aktionen auslösen.'; label = 'Automatische Wiedergabe abschalten' }
    @{ id = 'smartscreen'; grp = 'security'; sev = 'high'; admin = $true; path = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer'; name = 'SmartScreenEnabled'; good = 'Warn'; type = 'String'; badValues = @('Off')
        bad = 'SmartScreen (Schutz vor gefährlichen Downloads) ist AUS'; ok = 'SmartScreen ist aktiv'; why = 'SmartScreen warnt vor unbekannten und gefährlichen Programmen.'; label = 'SmartScreen einschalten' }
    @{ id = 'ad-id'; grp = 'privacy'; sev = 'low'; path = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo'; name = 'Enabled'; good = 0; missing = 'bad'
        bad = 'Werbe-ID ist aktiv'; ok = 'Werbe-ID ist aus'; why = 'Apps können dich über diese ID für personalisierte Werbung verfolgen.'; label = 'Werbe-ID abschalten' }
    @{ id = 'tailored'; grp = 'privacy'; sev = 'low'; path = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Privacy'; name = 'TailoredExperiencesWithDiagnosticDataEnabled'; good = 0; missing = 'bad'
        bad = 'Maßgeschneiderte Werbung aus Diagnosedaten ist an'; ok = 'Keine maßgeschneiderten Angebote aus Diagnosedaten'; why = 'Microsoft nutzt deine Diagnosedaten für Tipps und Werbung.'; label = 'Abschalten' }
    @{ id = 'start-ads'; grp = 'privacy'; sev = 'low'; path = $script:CDM; name = 'SubscribedContent-338388Enabled'; good = 0; missing = 'bad'
        bad = 'Werbung/Vorschläge im Startmenü'; ok = 'Keine Vorschläge im Startmenü'; why = 'Zeigt App-Werbung im Startmenü an.'; label = 'Vorschläge abschalten' }
    @{ id = 'tips'; grp = 'privacy'; sev = 'low'; path = $script:CDM; name = 'SubscribedContent-338389Enabled'; good = 0; missing = 'bad'
        bad = '»Tipps und Vorschläge«-Benachrichtigungen sind an'; ok = 'Keine Tipp-Benachrichtigungen'; why = 'Unterbricht mit Werbe-Tipps.'; label = 'Tipps abschalten' }
    @{ id = 'settings-ads'; grp = 'privacy'; sev = 'low'; path = $script:CDM; name = 'SubscribedContent-338393Enabled'; good = 0; missing = 'bad'
        bad = 'Vorgeschlagene Inhalte in den Einstellungen'; ok = 'Keine Vorschläge in den Einstellungen'; why = 'Werbung in der Einstellungen-App.'; label = 'Abschalten' }
    @{ id = 'lock-ads'; grp = 'privacy'; sev = 'low'; path = $script:CDM; name = 'RotatingLockScreenOverlayEnabled'; good = 0; missing = 'bad'
        bad = 'Werbung/»Wissenswertes« auf dem Sperrbildschirm'; ok = 'Keine Werbung auf dem Sperrbildschirm'; why = 'Blendet Tipps und Werbung auf dem Sperrbildschirm ein.'; label = 'Abschalten' }
    @{ id = 'silent-apps'; grp = 'privacy'; sev = 'medium'; path = $script:CDM; name = 'SilentInstalledAppsEnabled'; good = 0; missing = 'bad'
        bad = 'Windows darf ungefragt Werbe-Apps installieren'; ok = 'Keine automatisch installierten Werbe-Apps'; why = 'So landen z. B. TikTok, Disney+ oder Candy Crush ungefragt auf dem PC.'; label = 'Abschalten' }
    @{ id = 'oobe-nag'; grp = 'privacy'; sev = 'low'; path = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement'; name = 'ScoobeSystemSettingEnabled'; good = 0; missing = 'bad'
        bad = '»Gerät fertig einrichten«-Erinnerungen sind an'; ok = 'Keine Einrichtungs-Erinnerungen'; why = 'Drängt nach Updates zu Microsoft-Konto, OneDrive und Game Pass.'; label = 'Abschalten' }
    @{ id = 'bing'; grp = 'privacy'; sev = 'low'; path = 'HKCU:\Software\Policies\Microsoft\Windows\Explorer'; name = 'DisableSearchBoxSuggestions'; good = 1; missing = 'bad'
        bad = 'Startmenü-Suche schickt Eingaben an Bing'; ok = 'Startmenü-Suche bleibt lokal'; why = 'Jede Suche im Startmenü geht ins Internet – langsamer und weniger privat. Wirkt nach Neuanmeldung.'; label = 'Websuche im Startmenü abschalten' }
    @{ id = 'activity'; grp = 'privacy'; sev = 'low'; admin = $true; path = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System'; name = 'PublishUserActivities'; good = 0; missing = 'bad'
        bad = 'Aktivitätsverlauf wird aufgezeichnet'; ok = 'Kein Aktivitätsverlauf'; why = 'Windows protokolliert geöffnete Dateien und Apps.'; label = 'Aktivitätsverlauf abschalten' }
    @{ id = 'telemetry'; grp = 'privacy'; sev = 'low'; admin = $true; path = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection'; name = 'AllowTelemetry'; good = 1; badValues = @(3, 2)
        bad = 'Optionale Diagnosedaten werden an Microsoft gesendet'; ok = 'Nur erforderliche Diagnosedaten'; why = 'Optionale Diagnosedaten enthalten u. a. Browser- und App-Nutzung.'; label = 'Nur erforderliche Diagnosedaten senden' }
    @{ id = 'do-p2p'; grp = 'privacy'; sev = 'low'; admin = $true; path = 'Registry::HKEY_USERS\S-1-5-20\Software\Microsoft\Windows\CurrentVersion\DeliveryOptimization\Settings'; name = 'DownloadMode'; good = 1; badValues = @(3)
        bad = 'Dein PC verteilt Updates an fremde PCs im Internet'; ok = 'Update-Verteilung nur im Heimnetz'; why = 'Kostet Upload-Bandbreite (Lags beim Zocken möglich).'; label = 'Nur noch im Heimnetz teilen' }
    @{ id = 'edge-bg'; grp = 'comfort'; sev = 'low'; admin = $true; path = 'HKLM:\SOFTWARE\Policies\Microsoft\Edge'; name = 'BackgroundModeEnabled'; good = 0; missing = 'bad'; onlyIf = { Test-Path "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe" }
        bad = 'Microsoft Edge läuft auch geschlossen im Hintergrund'; ok = 'Edge läuft nicht im Hintergrund'; why = 'Spart RAM und Hintergrundlast, wenn du Edge nicht als Hauptbrowser nutzt.'; label = 'Edge-Hintergrundmodus abschalten' }
    @{ id = 'edge-boost'; grp = 'comfort'; sev = 'low'; admin = $true; path = 'HKLM:\SOFTWARE\Policies\Microsoft\Edge'; name = 'StartupBoostEnabled'; good = 0; missing = 'bad'; onlyIf = { Test-Path "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe" }
        bad = 'Edge-Startup-Boost lädt Edge schon beim Windows-Start'; ok = 'Edge-Startup-Boost ist aus'; why = 'Lädt Edge vor, auch wenn du ihn nie öffnest.'; label = 'Startup-Boost abschalten' }
    @{ id = 'storage-sense'; grp = 'comfort'; sev = 'low'; path = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy'; name = '01'; good = 1; missing = 'bad'
        bad = 'Speicheroptimierung (automatisches Aufräumen) ist aus'; ok = 'Speicheroptimierung ist an'; why = 'Windows leert dann regelmäßig Temp-Dateien und den Papierkorb (Standard: Papierkorb nach 30 Tagen).'; label = 'Speicheroptimierung einschalten' }
)

function Test-OsSettings {
    foreach ($t in $script:Tweaks) {
        if ($t.onlyIf -and -not (& $t.onlyIf)) { continue }
        $cur = Get-RegValue $t.path $t.name
        $isBad = $false
        if ($null -eq $cur) { $isBad = $t.missing -eq 'bad' }
        elseif ($t.badValues) { $isBad = @($t.badValues) -contains $cur }
        else { $isBad = "$cur" -ne "$($t.good)" }
        $fid = "tw-$($t.grp)-$($t.id)"
        if ($isBad) {
            $curTxt = if ($null -eq $cur) { 'nicht gesetzt (Windows-Standard)' } else { "aktuell: $cur" }
            Add-Finding windows $fid $t.bad $t.sev ("{0}`n{1} → {2}" -f $t.path, $t.name, $curTxt) $t.why @(New-Fix "tweak:$($t.id)" $t.label -Admin:([bool]$t.admin) -Note 'Kann im Tab »Rückgängig« jederzeit zurückgesetzt werden.')
        } else {
            Add-Finding windows $fid $t.ok 'ok'
        }
    }
    # Windows-Version / Support
    $os = Get-CimInstance Win32_OperatingSystem
    $dv = Get-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion' 'DisplayVersion'
    Add-Finding windows winver ("{0} {1} (Build {2})" -f $os.Caption, $dv, $os.BuildNumber) 'ok'
    # Aktivierung
    try {
        $lic = Get-CimInstance SoftwareLicensingProduct -Filter "PartialProductKey IS NOT NULL AND Name LIKE 'Windows%'" -ErrorAction Stop | Select-Object -First 1
        if ($lic.LicenseStatus -ne 1) { Add-Finding windows activation 'Windows ist nicht aktiviert' 'medium' '' 'Ohne Aktivierung sind Personalisierung und manche Funktionen gesperrt.' @(New-Fix 'open:ms-settings:activation' 'Aktivierung öffnen') }
        else { Add-Finding windows activation 'Windows ist aktiviert' 'ok' }
    } catch {}
    # Zeitsynchronisation
    $w32 = (w32tm /query /status 2>$null) -join "`n"
    if ($w32 -match '(Last Successful Sync Time|Letzte erfolgreiche Synchronisierungszeit)\s*:\s*(.+)') { Add-Finding windows timesync ("Uhrzeit-Synchronisierung: zuletzt {0}" -f $matches[2].Trim()) 'ok' }
    # PUA-Schutz (Defender)
    try {
        $mp = Get-MpPreference -ErrorAction Stop
        if ($mp.PUAProtection -ne 1) { Add-Finding windows tw-security-pua 'Schutz vor potenziell unerwünschten Apps (PUA) ist aus' 'medium' '' 'Blockt Adware, Toolbars, Krypto-Miner und Installer mit »Beipack«-Software.' @(New-Fix 'pua-on' 'PUA-Schutz einschalten' -Admin -Note 'Rückgängig in Windows-Sicherheit → App- & Browsersteuerung.') }
        else { Add-Finding windows tw-security-pua 'PUA-Schutz ist aktiv' 'ok' }
        if ($mp.MAPSReporting -eq 0) { Add-Finding windows tw-security-cloud 'Cloudbasierter Virenschutz ist aus' 'medium' '' 'Der Cloud-Schutz erkennt neue Bedrohungen viel schneller.' @(New-Fix 'open:windowsdefender://threatsettings' 'Einstellungen öffnen') }
    } catch {}
    # Benachrichtigungs-Flut
    $nt = Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\PushNotifications' 'ToastEnabled'
    if ($nt -eq 0) { Add-Finding windows toasts 'Alle Benachrichtigungen sind aus' 'info' '' 'Wichtige Hinweise (z. B. Virenfunde) siehst du dann nicht.' }
}

# ---------------------------------------------------------------- Rückgängig-Protokoll
function Get-UndoList {
    $f = Join-Path $Sync.Root 'undo.json'
    if (-not (Test-Path $f)) { return @() }
    try { $j = [IO.File]::ReadAllText($f, [Text.Encoding]::UTF8) | ConvertFrom-Json; return @($j | ForEach-Object { $_ }) } catch { return @() }
}

function Save-UndoList($List) {
    $f = Join-Path $Sync.Root 'undo.json'
    [IO.File]::WriteAllText($f, (ConvertTo-Json -InputObject @($List) -Depth 5), (New-Object Text.UTF8Encoding $false))
}

function Add-Undo([hashtable]$Entry) {
    $list = [System.Collections.ArrayList]@(Get-UndoList)
    $Entry.uid = [guid]::NewGuid().ToString('N')
    $Entry.time = (Get-Date).ToString('s')
    $Entry.undone = $false
    [void]$list.Add([pscustomobject]$Entry)
    Save-UndoList $list
}

function Set-RegTracked([string]$Path, [string]$Name, $Value, [string]$Type, [string]$Label) {
    $existed = $false; $old = $null; $oldType = $null
    if (Test-Path -LiteralPath $Path) {
        $k = Get-Item -LiteralPath $Path
        if ($k.GetValueNames() -contains $Name) { $existed = $true; $old = $k.GetValue($Name); $oldType = "$($k.GetValueKind($Name))" }
    } else { New-Item -Path $Path -Force | Out-Null }
    if (-not $Type) { $Type = 'DWord' }
    New-ItemProperty -LiteralPath $Path -Name $Name -Value $Value -PropertyType $Type -Force | Out-Null
    Add-Undo @{ kind = 'reg'; label = $Label; path = $Path; name = $Name; existed = $existed; old = $old; oldType = $oldType; new = $Value }
}

function Invoke-Tweak([string]$Id) {
    $t = $script:Tweaks | Where-Object { $_.id -eq $Id } | Select-Object -First 1
    if (-not $t) { throw "Unbekannte Einstellung $Id" }
    Set-RegTracked $t.path $t.name $t.good $t.type $t.label
    if ($t.explorer) { Stop-Process -Name explorer -Force -ErrorAction SilentlyContinue; Start-Sleep 2; if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer.exe } }
    "$($t.label): erledigt"
}

function Invoke-Undo([string[]]$Uids) {
    $Sync.State = 'fixing'
    $list = @(Get-UndoList)
    foreach ($e in $list) {
        if ($Uids -notcontains $e.uid -or $e.undone) { continue }
        try {
            switch ($e.kind) {
                'reg' {
                    if ($e.existed) {
                        $val = $e.old
                        if ($e.oldType -eq 'Binary' -and $val -isnot [byte[]]) { $val = [byte[]]@($val | ForEach-Object { [byte]$_ }) }
                        New-ItemProperty -LiteralPath $e.path -Name $e.name -Value $val -PropertyType $e.oldType -Force | Out-Null
                    } else { Remove-ItemProperty -LiteralPath $e.path -Name $e.name -ErrorAction SilentlyContinue }
                }
                'service' { Set-Service -Name $e.name -StartupType $e.old }
                'junction' { Undo-GameMove $e.path $e.name }
                'task' { Enable-ScheduledTask -TaskPath $e.path -TaskName $e.name -ErrorAction Stop | Out-Null }
                'feature' { Enable-WindowsOptionalFeature -Online -FeatureName $e.name -NoRestart -ErrorAction Stop | Out-Null }
                default { throw "nicht rückgängig zu machen" }
            }
            $e.undone = $true
            Write-PcLog "Rückgängig: $($e.label)"
            $Sync.FixResults[$e.uid] = @{ ok = $true; msg = 'rückgängig gemacht' }
        } catch {
            Write-PcLog "FEHLER beim Rückgängigmachen von $($e.label): $($_.Exception.Message)"
            $Sync.FixResults[$e.uid] = @{ ok = $false; msg = $_.Exception.Message }
        }
    }
    Save-UndoList $list
    $Sync.State = 'fixed'
}

# ---------------------------------------------------------------- Sensoren
function Test-Sensors {
    if (-not ('PcOpt.Sensors' -as [type])) { Add-Type -Path (Join-Path $PSScriptRoot 'sensors.cs') -ReferencedAssemblies System.Core }
    $l = [PcOpt.Sensors]::Read()
    $cpu = [PcOpt.Sensors]::Find($l, 'cputemp')
    $Sync.Data.SensorSource = (@($l | ForEach-Object Source | Select-Object -Unique) -join ', ')
    if ($cpu) {
        $t = [math]::Round($cpu.Value)
        $sev = 'ok'; $rec = 'Im Leerlauf/Alltag gut. Für eine echte Bewertung der Kühlung den Belastungstest im Tab »Sensoren« starten.'
        if ($t -ge 85) { $sev = 'high'; $rec = 'Sehr heiß ohne Volllast. Kühler-Montage, Lüfter, Staub und Wärmeleitpaste prüfen.' }
        elseif ($t -ge 70) { $sev = 'medium'; $rec = 'Recht warm. Wenn der PC gerade nichts tut: Lüfterkurve, Staub und Gehäusebelüftung prüfen.' }
        Add-Finding hardware cpu-temp ("CPU-Temperatur: {0} °C" -f $t) $sev ("Quelle: {0} ({1})`nMax. seit Start der Messung: {2:N0} °C" -f $cpu.Source, $cpu.Label, $cpu.Max) $rec
        $fan = [PcOpt.Sensors]::Find($l, 'cpufan')
        if ($fan -and $fan.Value -lt 100 -and $t -gt 60) { Add-Finding hardware cpu-fan ("CPU-Lüfter dreht kaum ({0:N0} U/min) bei {1} °C" -f $fan.Value, $t) 'high' '' 'Lüfterkabel am CPU_FAN-Anschluss prüfen, Lüfterkurve im BIOS kontrollieren.' }
        $hot = @($l | Where-Object { $_.Kind -eq 'disktemp' -and $_.Value -ge 60 })
        foreach ($h in $hot) { Add-Finding hardware "disk-hot-$($h.Group)" ("Laufwerk heiß: {0} °C ({1})" -f [math]::Round($h.Value), $h.Group) 'medium' '' 'Für bessere Luftzufuhr sorgen, bei M.2-SSDs Kühlkörper nutzen.' }
        $gh = [PcOpt.Sensors]::Find($l, 'gpuhotspot')
        if ($gh -and $gh.Value -ge 95) { Add-Finding hardware gpu-hotspot ("GPU-Hotspot {0} °C" -f [math]::Round($gh.Value)) 'medium' '' 'Hotspot über 95 °C: Wärmeleitpaste/Pads der Grafikkarte prüfen lassen.' }
    } else {
        $fx = @()
        $ct = "$env:ProgramFiles\Core Temp\Core Temp.exe"; $hw = "$env:ProgramFiles\HWiNFO64\HWiNFO64.EXE"
        if (Test-Path $hw) { $fx += New-Fix "start-app:$hw" 'HWiNFO64 starten' -Note 'In HWiNFO: Einstellungen → »Shared Memory Support« anhaken, dann »Nur Sensoren«.' }
        if (Test-Path $ct) { $fx += New-Fix "start-app:$ct" 'Core Temp starten' }
        Add-Finding hardware cpu-temp 'CPU-Temperatur nicht verfügbar' 'info' 'Windows selbst liefert für AMD-Ryzen-CPUs keine Temperatur.' 'Starte HWiNFO64 (mit »Shared Memory Support«) oder Core Temp, dann liest der Youmu Compactor die Werte mit aus – auch im Tab »Sensoren« und im Belastungstest.' $fx
    }
    # Letzter Belastungstest aus der App
    $sf = Join-Path $Sync.Root 'stress-last.json'
    if (Test-Path $sf) {
        try {
            $s = [IO.File]::ReadAllText($sf, [Text.Encoding]::UTF8) | ConvertFrom-Json
            $sev = switch ($s.rating) { 'sehr gut' { 'ok' } 'gut' { 'ok' } 'akzeptabel' { 'low' } 'schlecht' { 'high' } default { 'info' } }
            Add-Finding hardware stress ("Belastungstest vom {0:dd.MM.yyyy}: Kühlung {1}" -f [datetime]$s.time, $s.rating) $sev $s.summary $s.advice
        } catch {}
    } else {
        Add-Finding hardware stress 'Noch kein CPU-Belastungstest gemacht' 'info' '' 'Im Tab »Sensoren« den 60-Sekunden-Test starten: bewertet Kühlung und erkennt Drosselung.'
    }
}

# ---------------------------------------------------------------- Treiber
function Test-Drivers {
    Set-ScanProgress $Sync.Progress 'Treiber werden analysiert …'
    $drv = @(Get-CimInstance Win32_PnPSignedDriver -ErrorAction SilentlyContinue | Where-Object DeviceName)
    $now = Get-Date
    $pick = {
        param($cls, $rx)
        @($drv | Where-Object { $_.DeviceClass -in $cls -and (-not $rx -or $_.DeviceName -match $rx) } | Sort-Object DeviceName -Unique)
    }
    $groups = [ordered]@{
        'Grafik'      = & $pick @('DISPLAY') 'NVIDIA|AMD|Radeon|Intel|Arc'
        'Netzwerk'    = & $pick @('NET') 'Ethernet|Wi-?Fi|Wireless|WLAN|Realtek|Intel|Killer|MediaTek|Qualcomm|Broadcom|Gigabit|2\.5G'
        'Audio'       = & $pick @('MEDIA') 'Realtek|High Definition Audio|Nahimic|SteelSeries|Creative|NVIDIA'
        'Speicher'    = & $pick @('SCSIADAPTER', 'HDC') 'NVM|SATA|AHCI|RAID|Storage'
        'Chipsatz'    = & $pick @('SYSTEM') 'SMBus|PSP|GPIO|AMD.*(PCI|Chipset|I2C|Ryzen)|Intel.*(Management|Serial IO|Chipset|SMBus)|PCI Express Root'
        'Bluetooth'   = & $pick @('BLUETOOTH') ''
    }
    $lines = foreach ($g in $groups.Keys) {
        foreach ($d in ($groups[$g] | Select-Object -First 6)) {
            $age = if ($d.DriverDate) { [int]($now - $d.DriverDate).TotalDays } else { -1 }
            '{0,-10} {1:yyyy-MM-dd}  {2,-16} {3}  [{4}]' -f $g, $d.DriverDate, $d.DriverVersion, $d.DeviceName, $d.DriverProviderName
        }
    }
    Add-Finding software drv-overview 'Treiber-Übersicht (wichtige Komponenten)' 'info' ($lines -join "`n") 'Datum, Version und Anbieter der wichtigsten Treiber. »Microsoft« als Anbieter heißt: Windows-Standardtreiber statt Herstellertreiber.'

    # Generische Microsoft-Treiber für Hardware, die einen Herstellertreiber hat
    foreach ($g in 'Netzwerk', 'Audio') {
        foreach ($d in $groups[$g]) {
            if ($d.DriverProviderName -match 'Microsoft' -and $d.DeviceName -match 'Realtek|Intel|Killer|MediaTek') {
                Add-Finding software "drv-generic-$($d.DeviceName)" ("Windows-Standardtreiber für {0}" -f $d.DeviceName) 'low' "Anbieter: $($d.DriverProviderName), $($d.DriverVersion)" 'Der Herstellertreiber (von der Mainboard-Seite) bringt oft mehr Funktionen und bessere Stabilität.' @(New-Fix "open:$(Get-BoardSupportUrl)" 'Mainboard-Supportseite öffnen')
            }
        }
    }
    # Chipsatztreiber
    $cpu = (Get-CimInstance Win32_Processor | Select-Object -First 1).Manufacturer
    $progs = @($Sync.Data.Programs)
    if ($cpu -match 'AMD') {
        $cs = $progs | Where-Object { $_.DisplayName -match 'AMD Chipset Software|AMD Chipsatz' } | Select-Object -First 1
        if (-not $cs) {
            Add-Finding software drv-chipset 'AMD-Chipsatztreiber nicht installiert' 'medium' '' 'Für Ryzen wichtig: Energieverwaltung, Boost-Verhalten und Kernzuordnung. Direkt von AMD laden (»Chipsatz« + dein Mainboard-Chipsatz).' @(New-Fix 'open:https://www.amd.com/de/support/download/drivers.html' 'AMD-Treiberseite öffnen')
        } else {
            $d = $null; if ($cs.InstallDate -match '^\d{8}$') { $d = [datetime]::ParseExact($cs.InstallDate, 'yyyyMMdd', $null) }
            $sev = if ($d -and $d -lt $now.AddYears(-1)) { 'low' } else { 'ok' }
            Add-Finding software drv-chipset ("AMD-Chipsatztreiber {0}{1}" -f $cs.DisplayVersion, $(if ($d) { ' (installiert {0:dd.MM.yyyy})' -f $d })) $sev '' $(if ($sev -ne 'ok') { 'Über ein Jahr alt – neue Version bei AMD prüfen.' }) @(New-Fix 'open:https://www.amd.com/de/support/download/drivers.html' 'AMD-Treiberseite öffnen')
        }
    } elseif ($cpu -match 'Intel') {
        Add-Finding software drv-chipset 'Intel-Chipsatz: Treiber über Intel Driver & Support Assistant aktuell halten' 'info' '' '' @(New-Fix 'open:https://www.intel.de/content/www/de/de/support/detect.html' 'Intel-Assistent öffnen')
    }
    # Grafiktreiber-Empfehlung
    foreach ($g in $groups['Grafik']) {
        $age = if ($g.DriverDate) { [int]($now - $g.DriverDate).TotalDays } else { 0 }
        if ($g.DeviceName -match 'NVIDIA') {
            $app = Test-Path "$env:ProgramFiles\NVIDIA Corporation\NVIDIA App\CEF\NVIDIA App.exe"
            $fx = if ($app) { @(New-Fix "start-app:$env:ProgramFiles\NVIDIA Corporation\NVIDIA App\CEF\NVIDIA App.exe" 'NVIDIA App öffnen (Treiber-Update)') } else { @(New-Fix 'open:https://www.nvidia.com/de-de/software/nvidia-app/' 'NVIDIA App herunterladen') }
            $sev = if ($age -gt 120) { 'low' } else { 'ok' }
            Add-Finding software drv-gpu ("NVIDIA-Treiber {0} ({1} Tage alt)" -f $g.DriverVersion, $age) $sev '' $(if ($sev -ne 'ok') { 'NVIDIA veröffentlicht etwa monatlich Treiber mit Spiele-Optimierungen. In der NVIDIA App »Game Ready«-Treiber installieren (Studio-Treiber nur für Kreativ-Apps).' } else { 'Aktuell genug.' }) $fx
        } elseif ($g.DeviceName -match 'AMD|Radeon') {
            $sev = if ($age -gt 120) { 'low' } else { 'ok' }
            Add-Finding software drv-gpu ("AMD-Grafiktreiber {0} ({1} Tage alt)" -f $g.DriverVersion, $age) $sev '' 'Über AMD Software: Adrenalin Edition aktualisieren (empfohlene, nicht optionale Version).' @(New-Fix 'open:https://www.amd.com/de/support/download/drivers.html' 'AMD-Treiberseite öffnen')
        }
    }
    # Uralte Drittanbieter-Treiber
    $old = @($drv | Where-Object { $_.DriverProviderName -and $_.DriverProviderName -notmatch 'Microsoft' -and $_.DriverDate -and $_.DriverDate -lt $now.AddYears(-5) -and $_.DeviceClass -in 'NET', 'DISPLAY', 'MEDIA', 'HDC', 'SCSIADAPTER', 'USB', 'BLUETOOTH', 'SYSTEM' } | Sort-Object DeviceName -Unique)
    if ($old.Count) { Add-Finding software drv-old "$($old.Count) Treiber älter als 5 Jahre" 'low' (($old | Select-Object -First 20 | ForEach-Object { '{0:yyyy}  {1}  ({2} {3})' -f $_.DriverDate, $_.DeviceName, $_.DriverProviderName, $_.DriverVersion }) -join "`n") 'Auf der Hersteller-/Mainboard-Seite nach neueren Versionen schauen.' @(New-Fix "open:$(Get-BoardSupportUrl)" 'Mainboard-Supportseite öffnen') }
}

function Get-BoardSupportUrl {
    $bb = Get-CimInstance Win32_BaseBoard
    $p = [uri]::EscapeDataString(($bb.Product -replace '\s*\(.*\)', '').Trim())
    switch -Regex ($bb.Manufacturer) {
        'Gigabyte' { "https://www.gigabyte.com/de/Support/Search?kw=$p" }
        'ASUS' { "https://www.asus.com/de/support/searchresult/?searchType=support&searchKey=$p" }
        'Micro-Star|MSI' { "https://de.msi.com/search/$p" }
        'ASRock' { "https://www.asrock.com/support/index.de.asp?cat=Download&os=All&s=$p" }
        default { "https://www.google.com/search?q=$p+support+download" }
    }
}
