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
        # Filter auf die Windows-ApplicationID statt »Name LIKE« (gemessen 21 s → 0,1 s, gleiches Ergebnis)
        $lic = Get-CimInstance SoftwareLicensingProduct -Filter "ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL" -Property LicenseStatus -ErrorAction Stop | Select-Object -First 1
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
                'moved' { Undo-DataMove $e.path $e.name }
                'task' { Enable-ScheduledTask -TaskPath $e.path -TaskName $e.name -ErrorAction Stop | Out-Null }
                'feature' { if ($null -eq (Invoke-NativeTimeout 'dism.exe' "/Online /Enable-Feature /FeatureName:$($e.name) /NoRestart /English" 300)) { throw 'Windows-Wartung hat nicht rechtzeitig geantwortet' } }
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
    # Vollständige Sensor-Diagnose im Scan: alles, was der Tab »Sensoren« zeigt, wird gemessen und bewertet
    if (-not ('PcOpt.Sensors' -as [type])) { Add-Type -Path (Join-Path $PSScriptRoot 'sensors.cs') -ReferencedAssemblies System.Core }
    $l = @(); try { $l = @([PcOpt.Sensors]::Read()) } catch {}
    $rows = New-Object System.Collections.Generic.List[string]
    # Zeile im Format wie die BIOS-Übersicht: Name|Wert|optimal/gut/optimierbar/schlecht/info|Tipp
    $row = { param($k, $v, $r, $tip) $rows.Add(('{0}|{1}|{2}|{3}' -f $k, $v, $r, ($tip -replace "`n", ' ¶ '))) }
    $rate = { param([double]$v, [double]$a, [double]$b, [double]$c) if ($v -lt $a) { 'optimal' } elseif ($v -lt $b) { 'gut' } elseif ($v -lt $c) { 'optimierbar' } else { 'schlecht' } }

    # ---- CPU
    $cpu = [PcOpt.Sensors]::Find($l, 'cputemp')
    if ($cpu) {
        $t = [math]::Round($cpu.Value)
        $r = & $rate $t 60 75 85
        & $row 'CPU-Temperatur' "$t °C" $r $(if ($r -in 'optimierbar', 'schlecht') { 'Ohne Volllast zu warm: Staub, Lüfterkurve und Wärmeleitpaste prüfen.' } else { '' })
        $sev = 'ok'; $rec = 'Im Leerlauf/Alltag gut. Für eine echte Bewertung der Kühlung den Belastungstest im Tab »Sensoren« starten.'
        if ($t -ge 85) { $sev = 'high'; $rec = 'Sehr heiß ohne Volllast. Kühler-Montage, Lüfter, Staub und Wärmeleitpaste prüfen.' }
        elseif ($t -ge 70) { $sev = 'medium'; $rec = 'Recht warm. Wenn der PC gerade nichts tut: Lüfterkurve, Staub und Gehäusebelüftung prüfen.' }
        Add-Finding hardware cpu-temp ("CPU-Temperatur: {0} °C" -f $t) $sev ("Quelle: {0} ({1})`nMax. seit Start der Messung: {2:N0} °C" -f $cpu.Source, $cpu.Label, $cpu.Max) $rec
        $fan = [PcOpt.Sensors]::Find($l, 'cpufan')
        if ($fan -and $fan.Value -lt 100 -and $t -gt 60) { Add-Finding hardware cpu-fan ("CPU-Lüfter dreht kaum ({0:N0} U/min) bei {1} °C" -f $fan.Value, $t) 'high' '' 'Lüfterkabel am CPU_FAN-Anschluss prüfen, Lüfterkurve im BIOS kontrollieren.' }
    } else {
        & $row 'CPU-Temperatur' 'nicht lesbar' 'optimierbar' 'Windows liefert für viele CPUs keine Temperatur. Core Temp oder HWiNFO64 (mit »Shared Memory Support«) starten, dann neu scannen.'
        $fx = @()
        $ct = "$env:ProgramFiles\Core Temp\Core Temp.exe"; $hw = "$env:ProgramFiles\HWiNFO64\HWiNFO64.EXE"
        if (Test-Path $hw) { $fx += New-Fix "start-app:$hw" 'HWiNFO64 starten' -Note 'In HWiNFO: Einstellungen → »Shared Memory Support« anhaken, dann »Nur Sensoren«.' }
        if (Test-Path $ct) { $fx += New-Fix "start-app:$ct" 'Core Temp starten' }
        Add-Finding hardware cpu-temp 'CPU-Temperatur nicht verfügbar' 'info' 'Windows selbst liefert für viele Prozessoren keine Temperatur.' 'Starte HWiNFO64 (mit »Shared Memory Support«) oder Core Temp, dann liest der Youmu Compactor die Werte mit aus – auch im Tab »Sensoren« und im Belastungstest.' $fx
    }
    if ($null -ne $Sync.Data.CpuLoad) { $ld = [int]$Sync.Data.CpuLoad; & $row 'CPU-Auslastung (Leerlauf)' "$ld %" (& $rate $ld 15 40 85) $(if ($ld -ge 40) { 'Hohe Grundlast: unter Aufgaben → Autostart und Dienste aufräumen, Prozesse mit viel CPU-Zeit prüfen.' } else { '' }) }
    $clk = [PcOpt.Sensors]::Find($l, 'cpuclock'); if ($clk) { & $row 'CPU-Takt' ('{0:N0} MHz' -f $clk.Value) 'info' '' }
    $pw = [PcOpt.Sensors]::Find($l, 'cpupower'); if ($pw) { & $row 'CPU-Leistung' ('{0:N1} W' -f $pw.Value) 'info' '' }
    $fan = [PcOpt.Sensors]::Find($l, 'cpufan'); if ($fan) { & $row 'CPU-Lüfter' ('{0:N0} U/min' -f $fan.Value) $(if ($fan.Value -lt 100) { 'schlecht' } else { 'gut' }) $(if ($fan.Value -lt 100) { 'Lüfter steht: Kabel am CPU_FAN-Anschluss und Lüfterkurve im BIOS prüfen.' } else { '' }) }

    # ---- GPU (nvidia-smi bzw. HWiNFO)
    $gt = $null; $gpuRows = 0
    $smi = @("$env:windir\System32\nvidia-smi.exe", "$env:ProgramFiles\NVIDIA Corporation\NVSMI\nvidia-smi.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
    if ($smi) {
        $o = Invoke-NativeTimeout $smi '--query-gpu=name,temperature.gpu,utilization.gpu,clocks.gr,power.draw,fan.speed,memory.used,memory.total --format=csv,noheader,nounits' 8
        $v = @("$o".Split("`n")[0].Split(',') | ForEach-Object { $_.Trim() })
        $num = { param($s) $d = 0.0; if ([double]::TryParse($s, [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$d)) { $d } else { $null } }
        if ($v.Count -ge 8) {
            $gpuRows = 1
            $gt = & $num $v[1]; if ($null -ne $gt) { $gt = [math]::Round($gt) }
            if ($null -ne $gt) { & $row "GPU-Temperatur ($($v[0]))" "$gt °C" (& $rate $gt 55 70 83) $(if ($gt -ge 70) { 'Im Leerlauf zu warm: Lüfterkurve, Staub und Gehäuse-Luftstrom prüfen.' } else { '' }) }
            $gl = & $num $v[2]; if ($null -ne $gl) { & $row 'GPU-Auslastung' "$gl %" 'info' '' }
            $gc = & $num $v[3]; if ($null -ne $gc) { & $row 'GPU-Takt' "$gc MHz" 'info' '' }
            $gp = & $num $v[4]; if ($null -ne $gp) { & $row 'GPU-Leistung' ('{0:N0} W' -f $gp) 'info' '' }
            $gf = & $num $v[5]; if ($null -ne $gf) { & $row 'GPU-Lüfter' "$gf %" $(if ($gf -eq 0 -and $gt -ge 70) { 'schlecht' } elseif ($gf -eq 0) { 'optimal' } else { 'gut' }) $(if ($gf -eq 0 -and $gt -ge 70) { 'Lüfter steht trotz Wärme: Lüfterkurve in der Grafikkarten-Software prüfen.' } elseif ($gf -eq 0) { 'Lüfter steht im Leerlauf (Zero-Fan-Modus) – normal und leise.' } else { '' }) }
            $mu = & $num $v[6]; $mt = & $num $v[7]
            if ($mu -and $mt) { $pc = [math]::Round($mu / $mt * 100); & $row 'Grafikspeicher (VRAM)' ('{0:N1} / {1:N0} GB ({2} %)' -f ($mu / 1024), ($mt / 1024), $pc) (& $rate $pc 50 75 92) $(if ($pc -ge 75) { 'Viel VRAM schon im Leerlauf belegt: Browser mit Hardwarebeschleunigung oder Overlays schließen.' } else { '' }) }
        }
    }
    if (-not $gpuRows) {
        $g2 = [PcOpt.Sensors]::Find($l, 'gputemp')
        if ($g2) { $gt = [math]::Round($g2.Value); & $row 'GPU-Temperatur' "$gt °C" (& $rate $gt 55 70 83) '' }
        else { & $row 'GPU-Sensoren' 'nicht lesbar' 'info' 'Für AMD/Intel-Grafik liest HWiNFO64 (mit »Shared Memory Support«) die Werte aus.' }
    }
    if ($null -ne $gt -and $gt -ge 83) { Add-Finding hardware gpu-temp ("Grafikkarte im Leerlauf {0} °C warm" -f $gt) 'medium' '' 'Lüfterkurve, Staub und Gehäuse-Luftstrom prüfen; unter Last wird es sonst schnell zu heiß.' }
    $gh = [PcOpt.Sensors]::Find($l, 'gpuhotspot')
    if ($gh) {
        $h = [math]::Round($gh.Value); & $row 'GPU-Hotspot' "$h °C" (& $rate $h 75 85 95) ''
        if ($h -ge 95) { Add-Finding hardware gpu-hotspot ("GPU-Hotspot {0} °C" -f $h) 'medium' '' 'Hotspot über 95 °C: Wärmeleitpaste/Pads der Grafikkarte prüfen lassen.' }
    }

    # ---- Arbeitsspeicher
    try {
        $os = Get-CimInstance Win32_OperatingSystem -Property FreePhysicalMemory, TotalVisibleMemorySize
        $used = [math]::Round(100 - $os.FreePhysicalMemory / $os.TotalVisibleMemorySize * 100)
        & $row 'Arbeitsspeicher belegt' ('{0} % von {1:N0} GB' -f $used, ($os.TotalVisibleMemorySize / 1MB)) (& $rate $used 60 80 92) $(if ($used -ge 80) { 'Wenig freier RAM: Programme im Hintergrund schließen oder Autostart aufräumen; bei Spielen ggf. RAM aufrüsten.' } else { '' })
    } catch {}

    # ---- Laufwerke (SMART aus »Laufwerks-Gesundheit« und Sensoren)
    foreach ($d in @($Sync.Data.DiskTemps)) {
        if (-not $d) { continue }
        $ssd = $d.Media -match 'SSD'
        $r = if ($ssd) { & $rate $d.T 50 60 70 } else { & $rate $d.T 40 48 55 }
        & $row "Laufwerk $($d.Name)" "$($d.T) °C" $r $(if ($r -in 'optimierbar', 'schlecht') { $(if ($ssd) { 'M.2-SSD mit Kühlkörper betreiben, Luftstrom verbessern.' } else { 'Festplatte braucht Luftzug: Einbauplatz mit Lüfter wählen.' }) } else { '' })
    }
    foreach ($h in @($l | Where-Object { $_.Kind -eq 'disktemp' })) {
        if ($h.Value -ge 60) { Add-Finding hardware "disk-hot-$($h.Group)" ("Laufwerk heiß: {0} °C ({1})" -f [math]::Round($h.Value), $h.Group) 'medium' '' 'Für bessere Luftzufuhr sorgen, bei M.2-SSDs Kühlkörper nutzen.' }
        if (-not @($Sync.Data.DiskTemps).Count) { & $row "Laufwerk $($h.Group)" ('{0:N0} °C' -f $h.Value) (& $rate $h.Value 50 60 70) '' }
    }
    # ---- Gehäuselüfter
    foreach ($f in @($l | Where-Object { $_.Type -eq 'fan' -and $_.Kind -ne 'cpufan' -and $_.Value -gt 0 } | Select-Object -First 6)) { & $row "Lüfter $($f.Label)" ('{0:N0} U/min' -f $f.Value) 'info' '' }

    # ---- Letzter Belastungstest aus der App
    $sf = Join-Path $Sync.Root 'stress-last.json'
    if (Test-Path $sf) {
        try {
            $s = [IO.File]::ReadAllText($sf, [Text.Encoding]::UTF8) | ConvertFrom-Json
            $sev = switch ($s.rating) { 'sehr gut' { 'ok' } 'gut' { 'ok' } 'akzeptabel' { 'low' } 'schlecht' { 'high' } default { 'info' } }
            Add-Finding hardware stress ("Belastungstest vom {0:dd.MM.yyyy}: Kühlung {1}" -f [datetime]$s.time, $s.rating) $sev $s.summary $s.advice
            $rr = switch ($s.rating) { 'sehr gut' { 'optimal' } 'gut' { 'gut' } 'akzeptabel' { 'optimierbar' } 'schlecht' { 'schlecht' } default { 'info' } }
            & $row 'Kühlung unter Volllast' ("{0} ({1:dd.MM.yyyy})" -f $s.rating, [datetime]$s.time) $rr "$($s.advice)"
        } catch {}
    } else {
        Add-Finding hardware stress 'Noch kein CPU-Belastungstest gemacht' 'info' '' 'Im Tab »Sensoren« den 60-Sekunden-Test starten: bewertet Kühlung und erkennt Drosselung.'
        & $row 'Kühlung unter Volllast' 'noch nicht getestet' 'info' 'Im Tab »Sensoren« den 60-Sekunden-Belastungstest starten – erst dann ist die Kühlung wirklich bewertet.'
    }

    $nOpt = @($rows | Where-Object { $_.Split('|')[2] -eq 'optimal' }).Count
    $nBad = @($rows | Where-Object { $_.Split('|')[2] -in 'optimierbar', 'schlecht' }).Count
    $rated = @($rows | Where-Object { $_.Split('|')[2] -ne 'info' }).Count
    $src = @(@($l | ForEach-Object Source | Select-Object -Unique) + $(if ($smi) { 'nvidia-smi' }) + 'Windows' | Where-Object { $_ }) -join ', '
    Add-Finding hardware sensor-overview ("Sensor-Check: {0} von {1} optimal" -f $nOpt, $rated) 'info' ($rows -join "`n") $(if ($nBad) { "$nBad Werte sind verbesserungswürdig – Tipps stehen jeweils darunter. Quellen: $src." } else { "Alle gemessenen Werte sind im grünen Bereich. Quellen: $src." })
}

# ---------------------------------------------------------------- Treiber
# Herstellerseiten für Treiber (allgemeine Download-Seiten, keine Modellnamen). Ohne eigene Endkunden-Seite
# (Realtek, MediaTek, Qualcomm, Broadcom …) liefert der PC-/Mainboard-Hersteller die Treiber → Supportseite + Websuche.
$script:DriverVendors = @(
    @{ rx = 'NVIDIA'; name = 'NVIDIA'; url = 'https://www.nvidia.com/de-de/drivers/' }
    @{ rx = 'Advanced Micro Devices|\bAMD\b|ATI Technologies'; name = 'AMD'; url = 'https://www.amd.com/de/support/download/drivers.html' }
    @{ rx = 'Killer'; name = 'Killer (Intel)'; url = 'https://www.intel.de/content/www/de/de/support/detect.html' }
    @{ rx = 'Intel'; name = 'Intel'; url = 'https://www.intel.de/content/www/de/de/support/detect.html' }
    @{ rx = 'Marvell|Aquantia'; name = 'Marvell'; url = 'https://www.marvell.com/support/downloads.html' }
    @{ rx = 'Realtek'; name = 'Realtek'; url = '' }
    @{ rx = 'MediaTek|Ralink'; name = 'MediaTek'; url = '' }
    @{ rx = 'Qualcomm|Atheros'; name = 'Qualcomm'; url = '' }
    @{ rx = 'Broadcom'; name = 'Broadcom'; url = '' }
)

function Test-Drivers {
    Set-ScanProgress $Sync.Progress 'Treiber werden analysiert …'
    $now = Get-Date
    $cls = @{ DISPLAY = 'Grafik'; NET = 'Netzwerk'; MEDIA = 'Audio'; SYSTEM = 'Chipsatz'; BLUETOOTH = 'Bluetooth'; USB = 'USB'; HDC = 'Speicher'; SCSIADAPTER = 'Speicher' }
    $drv = @()
    try {
        $drv = @(Get-CimInstance Win32_PnPSignedDriver -Property DeviceName, DeviceClass, DeviceID, DriverVersion, DriverDate, DriverProviderName, Manufacturer -OperationTimeoutSec 45 -ErrorAction Stop |
                Where-Object { $_.DeviceName -and $cls.ContainsKey("$($_.DeviceClass)") })
    } catch {
        Add-Finding software drv-overview 'Treiberliste nicht lesbar' 'info' "$($_.Exception.Message)" 'Windows hat die Treiberliste nicht rechtzeitig geliefert. Nach einem Neustart erneut scannen.'
    }
    # Nur echte Hardware (PCI, USB, HD-Audio, ACPI, Bluetooth …), keine virtuellen Geräte (ROOT\, SWD\: virtuelle Soundkarten, VPN-Adapter …)
    $hw = @($drv | Where-Object { "$($_.DeviceID)" -notmatch '^(ROOT|SWD|SW)\\' })
    $vendorOf = {
        param($d)
        $s = "$($d.DriverProviderName) $($d.Manufacturer) $($d.DeviceName)"
        foreach ($v in $script:DriverVendors) { if ($s -match $v.rx) { return $v } }
        $null
    }
    $isMs = { param($d) "$($d.DriverProviderName)" -match '^Microsoft' }
    # Zeilen je Gerät (gleicher Name + Version zusammengefasst, z. B. mehrere Chipsatz-Geräte)
    $rows = New-Object System.Collections.Generic.List[object]
    foreach ($g in @($hw | Group-Object { "$($_.DeviceClass)|$($_.DeviceName)|$($_.DriverVersion)" })) {
        $d = $g.Group[0]
        $c = "$($d.DeviceClass)"
        # Microsoft-Standardtreiber für USB/Chipsatz/Speicher sind normal und tragen feste Altdaten (2006) → nicht auflisten
        if ((& $isMs $d) -and $c -in 'USB', 'SYSTEM', 'HDC', 'SCSIADAPTER') { continue }
        # HDMI-Audio der Grafikkarte gehört zum Grafiktreiber
        if ($c -eq 'MEDIA' -and "$($d.DeviceName)" -match '(?i)(NVIDIA|AMD|Intel).*(High Definition Audio|Display Audio)') { continue }
        $age = if ($d.DriverDate) { [int]($now - $d.DriverDate).TotalDays } else { -1 }
        $limit = if ($c -eq 'DISPLAY') { 183 } else { 365 }
        $v = & $vendorOf $d
        $old = (-not (& $isMs $d)) -and $age -gt $limit -and $c -notin 'HDC', 'SCSIADAPTER'
        $rows.Add([pscustomobject]@{ Grp = $cls[$c]; Class = $c; Name = "$($d.DeviceName)"; Count = $g.Count; Version = "$($d.DriverVersion)"; Date = $d.DriverDate; Age = $age; Provider = "$($d.DriverProviderName)"; Vendor = $v; Old = $old; Ms = [bool](& $isMs $d) })
    }
    $order = @{ 'Grafik' = 0; 'Chipsatz' = 1; 'Netzwerk' = 2; 'Audio' = 3; 'Bluetooth' = 4; 'USB' = 5; 'Speicher' = 6 }
    $rows = @($rows | Sort-Object { $order[$_.Grp] }, Name)
    $board = Get-PcVendor
    $hint = {
        param($r)
        if ($r.Ms) { return 'Windows-Standardtreiber' }
        if ($r.Class -in 'HDC', 'SCSIADAPTER') { return 'Herstellertreiber (nur zur Info)' }
        if (-not $r.Old) { return 'aktuell genug' }
        $where = if ($r.Vendor -and $r.Vendor.url) { "neuere Version bei $($r.Vendor.name) prüfen" } elseif ($board.Known) { "neuere Version beim PC-/Mainboard-Hersteller ($($board.Name)) prüfen" } else { 'neuere Version beim Hersteller suchen' }
        "{0:N1} Jahre alt – {1}" -f ($r.Age / 365), $where
    }
    $fmt = { param($r) '{0}: {1}{2} – {3} – {4} – {5}' -f $r.Grp, $r.Name, $(if ($r.Count -gt 1) { " ($($r.Count)×)" } else { '' }), $r.Version, $(if ($r.Date) { '{0:dd.MM.yyyy}' -f $r.Date } else { 'Datum unbekannt' }), (& $hint $r) }
    $oldRows = @($rows | Where-Object { $_.Old -and $_.Class -ne 'DISPLAY' })   # Grafik: eigener Fund »drv-gpu«
    if ($rows.Count) {
        Add-Finding software drv-overview ("Treiber-Analyse: {0} Geräte, {1} älter als ein Jahr" -f $rows.Count, $oldRows.Count) 'info' (($rows | ForEach-Object { & $fmt $_ }) -join "`n") 'Name – Version – Datum – Hinweis der Treiber für Grafik, Chipsatz, Netzwerk, Audio, Bluetooth und USB. »Windows-Standardtreiber« heißt: Treiber von Microsoft statt vom Gerätehersteller. Grafik gilt nach 6 Monaten als alt, alles andere nach einem Jahr.'
    }

    # Treiber automatisch über Windows Update: die Suche beim Scan (Test-Performance, Fund »drv-wu«) liefert die Liste.
    # Hat sie nicht geantwortet, trotzdem die Aktion anbieten – sie sucht dann selbst (mit Zeitlimit).
    $wuF = $Sync.Findings | Where-Object { $_.id -eq 'drv-wu' } | Select-Object -First 1
    $wuFix = $null
    if (-not $wuF) {
        Add-Finding software drv-wu 'Treiber über Windows Update suchen und installieren' 'low' '' 'Die Suche beim Scan hat nicht rechtzeitig geantwortet. Die Aktion sucht erneut, lädt passende Herstellertreiber von Microsoft und installiert sie.' @(New-Fix 'wu-install:drivers' 'Treiber-Updates suchen und installieren' -Admin -Risk medium -Note 'Still im Hintergrund, höchstens 20 Minuten. Vorher wird ein Wiederherstellungspunkt erstellt; evtl. Neustart nötig.')
        $wuFix = New-Fix 'wu-install:drivers' 'Treiber über Windows Update aktualisieren' -Admin -Risk medium -Note 'Still im Hintergrund, höchstens 20 Minuten.'
    } elseif ($wuF.sev -ne 'ok') { $wuFix = New-Fix 'wu-install:drivers' 'Treiber über Windows Update aktualisieren' -Admin -Risk medium -Note 'Still im Hintergrund, höchstens 20 Minuten.' }

    # Alte Herstellertreiber: ein Fund je Hersteller mit Liste und Link zur Herstellerseite (sonst Supportseite + Websuche)
    foreach ($g in @($oldRows | Group-Object { if ($_.Vendor) { $_.Vendor.name } else { $_.Provider } })) {
        $v = $g.Group[0].Vendor
        $key = ($g.Name -replace '[^\w]', '').ToLower()
        $fx = @(); if ($wuFix) { $fx += $wuFix }
        if ($v -and $v.url) { $fx += New-Fix "open:$($v.url)" ("Treiberseite von {0} öffnen" -f $v.name) }
        else {
            if ($board.Known) { $fx += New-Fix "open:$($board.Url)" ("Supportseite öffnen ({0})" -f $board.Name) }
            foreach ($r in ($g.Group | Select-Object -First 3)) { $fx += New-Fix ('open:https://www.bing.com/search?q=' + [uri]::EscapeDataString("$($r.Name) driver download")) ("Treiber suchen: {0}" -f $r.Name) }
        }
        $where = if ($v -and $v.url) { "Neuere Versionen gibt es auf der Treiberseite von $($v.name)." } else { "Diese Treiber liefert meist der PC- bzw. Mainboard-Hersteller (Supportseite, Bereich »Treiber«); sonst hilft die Websuche nach dem Gerätenamen." }
        Add-Finding software "drv-age-$key" ("{0} {1}-Treiber älter als ein Jahr" -f $g.Count, $g.Name) 'low' (($g.Group | ForEach-Object { & $fmt $_ }) -join "`n") ("Neuere Treiber beheben oft Fehler und Verbindungsabbrüche. $where" + $(if ($wuFix) { ' Bequemer Weg: Windows Update, das geprüfte Herstellertreiber mitbringt.' } else { '' })) $fx
    }

    # Generische Microsoft-Treiber für Hardware, die einen Herstellertreiber hat
    foreach ($r in @($rows | Where-Object { $_.Ms -and $_.Class -in 'NET', 'MEDIA' -and $_.Name -match 'Realtek|Intel|Killer|MediaTek|Qualcomm|Broadcom' })) {
        Add-Finding software "drv-generic-$($r.Name)" ("Windows-Standardtreiber für {0}" -f $r.Name) 'low' "Anbieter: $($r.Provider), $($r.Version)" 'Der Herstellertreiber bringt oft mehr Funktionen und bessere Stabilität.' (@($wuFix) + @(New-Fix "open:$($board.Url)" ("Supportseite öffnen ({0})" -f $board.Name)))
    }
    # Chipsatztreiber
    $cpu = (Get-CpuCached).Manufacturer
    $progs = @($Sync.Data.Programs)
    if ($cpu -match 'AMD') {
        $cs = $progs | Where-Object { $_.DisplayName -match 'AMD Chipset Software|AMD Chipsatz' } | Select-Object -First 1
        if (-not $cs) {
            Add-Finding software drv-chipset 'AMD-Chipsatztreiber nicht installiert' 'medium' '' 'Für AMD-Prozessoren wichtig: Energieverwaltung, Boost-Verhalten und Kernzuordnung. Direkt von AMD laden (»Chipsatz« + dein Mainboard-Chipsatz).' @(New-Fix 'open:https://www.amd.com/de/support/download/drivers.html' 'AMD-Treiberseite öffnen')
        } else {
            $d = $null; if ($cs.InstallDate -match '^\d{8}$') { $d = [datetime]::ParseExact($cs.InstallDate, 'yyyyMMdd', $null) }
            $sev = if ($d -and $d -lt $now.AddYears(-1)) { 'low' } else { 'ok' }
            Add-Finding software drv-chipset ("AMD-Chipsatztreiber {0}{1}" -f $cs.DisplayVersion, $(if ($d) { ' (installiert {0:dd.MM.yyyy})' -f $d })) $sev '' $(if ($sev -ne 'ok') { 'Über ein Jahr alt – neue Version bei AMD prüfen.' }) @(New-Fix 'open:https://www.amd.com/de/support/download/drivers.html' 'AMD-Treiberseite öffnen')
        }
    } elseif ($cpu -match 'Intel') {
        Add-Finding software drv-chipset 'Intel-Chipsatz: Treiber über Intel Driver & Support Assistant aktuell halten' 'info' '' '' @(New-Fix 'open:https://www.intel.de/content/www/de/de/support/detect.html' 'Intel-Assistent öffnen')
    }
    # Grafiktreiber-Empfehlung (ein winget-Treiberpaket des Herstellers hängt Test-ProgramUpdates als empfohlene Aktion vorne an)
    foreach ($g in @($hw | Where-Object { $_.DeviceClass -eq 'DISPLAY' -and $_.DeviceName -match 'NVIDIA|AMD|Radeon|Intel|Arc' } | Sort-Object DeviceName -Unique)) {
        $age = if ($g.DriverDate) { [int]($now - $g.DriverDate).TotalDays } else { 0 }
        $dt = if ($g.DriverDate) { ', vom {0:dd.MM.yyyy}' -f $g.DriverDate } else { '' }
        if ($g.DeviceName -match 'NVIDIA') { $Sync.Data.GpuVendor = 'NVIDIA' } elseif ($g.DeviceName -match 'AMD|Radeon') { $Sync.Data.GpuVendor = 'AMD' } elseif ($g.DeviceName -match 'Intel|Arc') { if (-not $Sync.Data.GpuVendor) { $Sync.Data.GpuVendor = 'Intel' } }
        $sev = if ($age -gt 183) { 'low' } else { 'ok' }
        if ($g.DeviceName -match 'NVIDIA') {
            $app = Test-Path "$env:ProgramFiles\NVIDIA Corporation\NVIDIA App\CEF\NVIDIA App.exe"
            $fx = @(if ($app) { New-Fix "start-app:$env:ProgramFiles\NVIDIA Corporation\NVIDIA App\CEF\NVIDIA App.exe" 'NVIDIA App öffnen (Treiber-Update)' } else { New-Fix 'open:https://www.nvidia.com/de-de/software/nvidia-app/' 'NVIDIA App herunterladen' })
            $fx += New-Fix 'open:https://www.nvidia.com/de-de/drivers/' 'NVIDIA-Treiberseite öffnen'
            Add-Finding software drv-gpu ("NVIDIA-Treiber {0} ({1} Tage alt{2})" -f $g.DriverVersion, $age, $dt) $sev "$($g.DeviceName)" $(if ($sev -ne 'ok') { 'Älter als 6 Monate. NVIDIA veröffentlicht etwa monatlich Treiber mit Spiele-Optimierungen. In der NVIDIA App »Game Ready«-Treiber installieren (Studio-Treiber nur für Kreativ-Apps).' } else { 'Aktuell genug.' }) $fx
        } elseif ($g.DeviceName -match 'AMD|Radeon') {
            Add-Finding software drv-gpu ("AMD-Grafiktreiber {0} ({1} Tage alt{2})" -f $g.DriverVersion, $age, $dt) $sev "$($g.DeviceName)" $(if ($sev -ne 'ok') { 'Älter als 6 Monate. In »AMD Software: Adrenalin Edition« unter »Treiber & Software« die empfohlene (nicht die optionale) Version installieren.' } else { 'Aktuell genug.' }) @(New-Fix 'open:https://www.amd.com/de/support/download/drivers.html' 'AMD-Treiberseite öffnen')
        } elseif (-not ($Sync.Findings | Where-Object { $_.id -eq 'drv-gpu' })) {
            Add-Finding software drv-gpu ("Intel-Grafiktreiber {0} ({1} Tage alt{2})" -f $g.DriverVersion, $age, $dt) $sev "$($g.DeviceName)" $(if ($sev -ne 'ok') { 'Älter als 6 Monate. Mit dem »Intel Driver & Support Assistant« die aktuelle Version installieren. Bei Notebooks liefert oft der PC-Hersteller angepasste Treiber.' } else { 'Aktuell genug.' }) @(New-Fix 'open:https://www.intel.de/content/www/de/de/support/detect.html' 'Intel-Assistent öffnen')
        }
    }
}

# Hersteller-Tabelle (allgemein, keine Modellnamen im Code): Supportseite, BIOS-Taste, Update-Werkzeug.
# oem = Komplett-PC/Notebook-Hersteller: dort zählt das PC-Modell (Win32_ComputerSystem), nicht das Mainboard.
$script:VendorTable = @(
    @{ rx = 'ASUS'; name = 'ASUS'; key = 'Entf oder F2'; flash = '»EZ Flash« (im BIOS unter »Tool«)'; url = 'https://www.asus.com/de/support/searchresult/?searchType=support&searchKey={0}' }
    @{ rx = 'Micro-Star|^MSI'; name = 'MSI'; key = 'Entf'; flash = '»M-Flash«'; url = 'https://de.msi.com/search/{0}' }
    @{ rx = 'Gigabyte'; name = 'Gigabyte'; key = 'Entf'; flash = '»Q-Flash«'; url = 'https://www.gigabyte.com/de/Support/Search?kw={0}' }
    @{ rx = 'ASRock'; name = 'ASRock'; key = 'F2 oder Entf'; flash = '»Instant Flash« (im BIOS unter »Tool«)'; url = 'https://www.asrock.com/support/index.de.asp?cat=Download&os=All&s={0}' }
    @{ rx = 'BIOSTAR'; name = 'Biostar'; key = 'Entf'; flash = '»BIO-Flasher«'; url = '' }
    @{ rx = 'Dell'; name = 'Dell'; key = 'F2'; flash = 'das BIOS-Update-Programm von der Dell-Supportseite (läuft direkt unter Windows)'; url = 'https://www.dell.com/support/home/de-de'; oem = $true }
    @{ rx = '^HP|Hewlett'; name = 'HP'; key = 'F10'; flash = 'HP Support Assistant oder das BIOS-Update-Programm von der HP-Seite'; url = 'https://support.hp.com/de-de/drivers'; oem = $true }
    @{ rx = 'Lenovo'; name = 'Lenovo'; key = 'F1 oder F2'; flash = 'Lenovo Vantage oder das BIOS-Update-Programm von der Lenovo-Seite'; url = 'https://pcsupport.lenovo.com/de/de/'; oem = $true }
    @{ rx = 'Acer'; name = 'Acer'; key = 'F2'; flash = 'das BIOS-Update-Programm von der Acer-Supportseite'; url = 'https://www.acer.com/de-de/support/drivers-and-manuals'; oem = $true }
    @{ rx = 'Medion'; name = 'Medion'; key = 'F2 oder Entf'; flash = 'das BIOS-Update-Programm von der Medion-Supportseite'; url = 'https://www.medion.com/de/service/start/'; oem = $true }
    @{ rx = 'Microsoft'; name = 'Microsoft Surface'; key = 'Lauter-Taste beim Einschalten gedrückt halten'; flash = 'Windows Update (Surface-Firmware kommt automatisch)'; url = 'https://support.microsoft.com/de-de/surface'; oem = $true }
)

# Hersteller/Modell aus WMI + passende Zeile der Tabelle (einmal pro Lauf)
function Get-PcVendor {
    if ($Sync.Data.Vendor) { return $Sync.Data.Vendor }
    $bb = Get-CimInstance Win32_BaseBoard -ErrorAction SilentlyContinue
    $cs = Get-CimInstance Win32_ComputerSystem -ErrorAction SilentlyContinue
    $man = "$($bb.Manufacturer)".Trim(); $prod = ("$($bb.Product)" -replace '\s*\(.*\)', '').Trim()
    $row = $script:VendorTable | Where-Object { $man -match $_.rx } | Select-Object -First 1
    $csRow = $script:VendorTable | Where-Object { "$($cs.Manufacturer)" -match $_.rx } | Select-Object -First 1
    if ($csRow -and ($csRow.oem -or -not $row)) { $row = $csRow; $man = "$($cs.Manufacturer)".Trim(); $prod = "$($cs.Model)".Trim() }
    $name = if ($row) { $row.name } elseif ($man -and $man -notmatch '(?i)to be filled|default|system manufacturer') { $man } else { 'Hersteller' }
    $url = if ($row -and $row.url) { $row.url -f [uri]::EscapeDataString($prod) } else { 'https://www.bing.com/search?q=' + [uri]::EscapeDataString(("$man $prod BIOS Treiber Support").Trim()) }
    $v = @{ Name = $name; Product = $prod; Key = $(if ($row) { $row.key } else { 'Entf oder F2' }); Flash = $(if ($row) { $row.flash } else { 'das Update-Werkzeug laut Handbuch' }); Url = $url; Known = [bool]$row }
    $Sync.Data.Vendor = $v
    $v
}

function Get-BoardSupportUrl { (Get-PcVendor).Url }
