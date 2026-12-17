# Umsetzung der Vorschläge. Jede Aktion gibt einen kurzen Ergebnistext zurück oder wirft einen Fehler.

function Get-StartupApprovedPath([string]$Scope) {
    switch ($Scope) {
        'HKCU-Run' { 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run' }
        'HKLM-Run' { 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run' }
        'HKLM-Run32' { 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32' }
        'Folder-User' { 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder' }
        'Folder-Common' { 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder' }
    }
}

function Set-StartupState([string]$Key, [bool]$Enable) {
    $scope, $name = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($Key)) -split '\|', 2
    $ap = Get-StartupApprovedPath $scope
    if (-not (Test-Path $ap)) { New-Item -Path $ap -Force | Out-Null }
    $first = if ($Enable) { 2 } else { 3 }
    $bytes = [byte[]](@($first, 0, 0, 0) + [BitConverter]::GetBytes((Get-Date).ToFileTime()))
    $lbl = if ($Enable) { "Autostart »$name« eingeschaltet" } else { "Autostart »$name« abgeschaltet" }
    Set-RegTracked $ap $name $bytes 'Binary' $lbl
    if ($Enable) { "Autostart »$name« eingeschaltet" } else { "Autostart »$name« abgeschaltet (rückgängig über erneuten Scan oder Task-Manager)" }
}

function Invoke-Clean([string]$Id) {
    $t = Get-CleanTargets | Where-Object { $_.id -eq $Id } | Select-Object -First 1
    if (-not $t) { throw "Unbekanntes Ziel $Id" }
    if ($t.proc) {
        $run = @(Get-Process -Name $t.proc -ErrorAction SilentlyContinue)
        if ($run.Count) { return "Übersprungen: $($run[0].ProcessName) läuft noch – erst schließen, dann erneut ausführen." }
    }
    $restart = @()
    if ($Id -eq 'wu-cache') { foreach ($s in 'wuauserv', 'bits', 'dosvc') { $sv = Get-Service $s -ErrorAction SilentlyContinue; if ($sv.Status -eq 'Running') { Stop-Service $s -Force -ErrorAction SilentlyContinue; $restart += $s } } }
    if ($Id -eq 'do-cache') { try { Delete-DeliveryOptimizationCache -Force -ErrorAction Stop | Out-Null } catch {} }
    $freed = [int64]0; $failed = 0
    $flt = '*'; if ($t.filter) { $flt = $t.filter }
    $age = 0; if ($t.age) { $age = $t.age }
    if ($t.files) {
        foreach ($p in (Resolve-Paths $t.paths)) { try { $sz = (Get-Item -LiteralPath $p -Force).Length; Remove-Item -LiteralPath $p -Force -ErrorAction Stop; $freed += $sz } catch { $failed++ } }
    }
    else { foreach ($p in (Resolve-Paths $t.paths)) {
        $r = Remove-DirContents $p -MinAgeDays $age -Filter $flt
        $freed += $r.Freed; $failed += $r.Failed
    } }
    foreach ($s in $restart) { Start-Service $s -ErrorAction SilentlyContinue }
    $Sync.Freed += $freed
    $msg = "$($t.label): $(Format-Bytes $freed) freigegeben"
    if ($failed) { $msg += " ($failed Dateien in Benutzung übersprungen)" }
    $msg
}

function Invoke-Native([string]$Exe, [string[]]$ArgList, [string]$What) {
    Write-PcLog "$What läuft …"
    $out = & $Exe @ArgList 2>&1 | Out-String
    $code = $LASTEXITCODE
    $tail = (($out -replace "`0", '') -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -Last 3) -join ' / '
    if ($code -ne 0) { throw "$What beendet mit Code $code. $tail" }
    "$What fertig. $tail"
}

function Invoke-Fix([string]$FixId) {
    $name, $arg = $FixId -split ':', 2
    switch ($name) {
        'clean' { return Invoke-Clean $arg }
        'recycle-empty' { Clear-RecycleBin -Force -ErrorAction Stop; return 'Papierkorb geleert' }
        'startup-off' { return Set-StartupState $arg $false }
        'startup-on' { return Set-StartupState $arg $true }
        'svc-manual' { $s = Get-Service $arg -ErrorAction Stop; $old = $s.StartType; Set-Service $arg -StartupType Manual -ErrorAction Stop; Add-Undo @{ kind = 'service'; label = "Dienst $($s.DisplayName) auf Manuell"; name = $arg; old = "$old" }; return "Dienst $($s.DisplayName): $old → Manuell" }
        'trim-on' { fsutil behavior set DisableDeleteNotify 0 | Out-Null; return 'TRIM eingeschaltet' }
        'defrag-task-on' { Enable-ScheduledTask -TaskPath '\Microsoft\Windows\Defrag\' -TaskName 'ScheduledDefrag' | Out-Null; return 'Automatische Laufwerksoptimierung eingeschaltet' }
        'hibernate-off' { powercfg /h off; return 'Ruhezustand abgeschaltet, hiberfil.sys entfernt' }
        'faststart-off' { Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power' HiberbootEnabled 0 -Type DWord; return 'Schnellstart abgeschaltet' }
        'powerplan' {
            $g = @{ balanced = '381b4222-f694-41f0-9685-ff5bb260df2e'; high = '8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c' }[$arg]
            $list = (powercfg /list) -join "`n"
            if ($list -notmatch $g) { powercfg -duplicatescheme $g | Out-Null }
            powercfg /setactive $g
            if ($LASTEXITCODE -ne 0) { throw 'Energieplan konnte nicht gesetzt werden' }
            return "Energieplan »$arg« aktiv"
        }
        'pagefile-auto' { $cs = Get-CimInstance Win32_ComputerSystem; Set-CimInstance -InputObject $cs -Property @{ AutomaticManagedPagefile = $true }; return 'Auslagerungsdatei automatisch – Neustart nötig' }
        'gamemode-on' { New-Item 'HKCU:\Software\Microsoft\GameBar' -Force -ErrorAction SilentlyContinue | Out-Null; Set-ItemProperty 'HKCU:\Software\Microsoft\GameBar' AutoGameModeEnabled 1 -Type DWord; return 'Spielmodus eingeschaltet' }
        'gamedvr-off' {
            Set-ItemProperty 'HKCU:\System\GameConfigStore' GameDVR_Enabled 0 -Type DWord
            New-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\GameDVR' -Force -ErrorAction SilentlyContinue | Out-Null
            Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\GameDVR' AppCaptureEnabled 0 -Type DWord
            return 'Hintergrundaufnahme abgeschaltet'
        }
        'hags-on' { Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers' HwSchMode 2 -Type DWord; return 'GPU-Planung eingeschaltet – wirkt nach Neustart' }
        'mouseaccel-off' {
            Set-ItemProperty 'HKCU:\Control Panel\Mouse' MouseSpeed '0'; Set-ItemProperty 'HKCU:\Control Panel\Mouse' MouseThreshold1 '0'; Set-ItemProperty 'HKCU:\Control Panel\Mouse' MouseThreshold2 '0'
            return 'Mausbeschleunigung aus – wirkt nach Ab-/Anmelden'
        }
        'smb1-off' { Set-SmbServerConfiguration -EnableSMB1Protocol $false -Force -Confirm:$false; return 'SMBv1 abgeschaltet' }
        'firewall-on' { Set-NetFirewallProfile -Name $arg -Enabled True; return "Firewall $arg eingeschaltet" }
        'uac-on' { Set-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' EnableLUA 1 -Type DWord; return 'UAC eingeschaltet – Neustart nötig' }
        'guest-off' { Get-LocalUser | Where-Object { $_.SID -like '*-501' } | Disable-LocalUser; return 'Gastkonto deaktiviert' }
        'wu-on' { Set-Service wuauserv -StartupType Manual; Start-Service wuauserv; return 'Windows Update aktiviert' }
        'defender-update' { Update-MpSignature -ErrorAction Stop; return 'Virendefinitionen aktualisiert' }
        'defender-quickscan' { Write-PcLog 'Defender-Schnellscan läuft …'; Start-MpScan -ScanType QuickScan -ErrorAction Stop; $t = @(Get-MpThreatDetection -ErrorAction SilentlyContinue | Where-Object { $_.InitialDetectionTime -gt (Get-Date).AddMinutes(-60) }).Count; return "Schnellscan fertig, $t Funde" }
        'defender-fullscan' { Start-MpScan -ScanType FullScan -AsJob | Out-Null; return 'Vollständiger Scan läuft im Hintergrund (Fortschritt in Windows-Sicherheit)' }
        'dns-flush' { Clear-DnsClientCache; return 'DNS-Cache geleert' }
        'net-reset' { netsh winsock reset | Out-Null; netsh int ip reset | Out-Null; return 'Netzwerk zurückgesetzt – bitte neu starten' }
        'appx-remove' { Remove-AppxPackage -Package $arg -ErrorAction Stop; return "App entfernt: $(($arg -split '_')[0])" }
        'uninstall' { return Invoke-Uninstall $arg }

        'path-clean-user' {
            $cur = [Environment]::GetEnvironmentVariable('Path', 'User')
            $keep = $cur -split ';' | Where-Object { $_ -and (Test-Path -LiteralPath ([Environment]::ExpandEnvironmentVariables($_)) -ErrorAction SilentlyContinue) }
            $bak = Join-Path $Sync.Root 'reports'; New-Item -ItemType Directory $bak -Force | Out-Null
            Set-Content -LiteralPath (Join-Path $bak ('path-backup-{0:yyyyMMdd-HHmmss}.txt' -f (Get-Date))) -Value $cur -Encoding UTF8
            [Environment]::SetEnvironmentVariable('Path', ($keep -join ';'), 'User')
            return "Benutzer-PATH bereinigt ($((($cur -split ';' | Where-Object { $_ }).Count) - $keep.Count) entfernt, Backup in reports\)"
        }
        'dupes-recycle' {
            $n = 0; $b = [int64]0
            foreach ($d in $Sync.Data.Dupes) {
                if (-not (Test-Path -LiteralPath $d.Keep)) { continue }
                foreach ($r in $d.Remove) { try { $len = (Get-Item -LiteralPath $r).Length; Move-ToRecycleBin $r; $n++; $b += $len } catch {} }
            }
            return "$n Duplikate ($(Format-Bytes $b)) in den Papierkorb verschoben"
        }
        'installers-recycle' {
            $n = 0; $b = [int64]0
            foreach ($f in $Sync.Data.OldInstallers) { try { $len = (Get-Item -LiteralPath $f).Length; Move-ToRecycleBin $f; $n++; $b += $len } catch {} }
            return "$n Dateien ($(Format-Bytes $b)) in den Papierkorb verschoben"
        }
        'winget' {
            $wg = Get-WingetPath; if (-not $wg) { throw 'winget nicht gefunden' }
            Write-PcLog "Aktualisiere $arg …"
            $o = & $wg upgrade --id $arg --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity 2>&1 | Out-String
            $code = $LASTEXITCODE
            if ($code -ne 0) { throw ("Update von {0} fehlgeschlagen (Code {1}): {2}" -f $arg, $code, ((($o -split "`r?`n") | Where-Object { $_.Trim() -and $_ -notmatch '^[\s\-\\|/█▒]+$' } | Select-Object -Last 2) -join ' ')) }
            return "$arg aktualisiert"
        }
        'winget-all' {
            $wg = Get-WingetPath; if (-not $wg) { throw 'winget nicht gefunden' }
            $list = @(Get-WingetUpgrades | Where-Object { $_.Id })
            $ok = 0; $bad = @()
            foreach ($x in $list) {
                Write-PcLog "Aktualisiere $($x.Name) …"
                & $wg upgrade --id $x.Id --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity 2>&1 | Out-Null
                if ($LASTEXITCODE -eq 0) { $ok++ } else { $bad += $x.Name }
            }
            $msg = "$ok von $($list.Count) Programmen aktualisiert"
            if ($bad.Count) { $msg += ". Nicht geklappt: " + ($bad -join ', ') + ' (manuell oder über das Programm selbst aktualisieren)' }
            return $msg
        }
        'tweak' { return Invoke-Tweak $arg }
        'pua-on' { Set-MpPreference -PUAProtection Enabled -ErrorAction Stop; return 'PUA-Schutz eingeschaltet' }
        'start-app' { if (-not (Test-Path -LiteralPath $arg)) { throw "Nicht gefunden: $arg" }; Start-Process -FilePath $arg; return "Gestartet: $([IO.Path]::GetFileName($arg))" }
        'wu-install' { return Install-WindowsUpdates $arg }
        'move-folder' { return Move-KnownFolder $arg }
        'move-game' { return Move-GameFolder $arg }
        'move-item' { return Move-DataItem $arg }
        'uninstall-game' { return Remove-Game $arg }   # Name beginnt mit »uninstall«: Zeitlimit 20 Min in Invoke-Fixes
        'hvci-off' { Set-RegTracked 'HKLM:\SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity' 'Enabled' 0 'DWord' 'Speicherintegrität'; return 'Speicherintegrität aus – wirkt nach dem Neustart' }
        'cpu-max-100' { powercfg /setacvalueindex scheme_current sub_processor PROCTHROTTLEMAX 100; powercfg /setdcvalueindex scheme_current sub_processor PROCTHROTTLEMAX 100; powercfg /setactive scheme_current; return 'CPU darf wieder voll takten' }
        'svc-disable' { return Disable-BloatService $arg }
        'task-off' { return Disable-BloatTask $arg }
        'feature-off' { return Disable-BloatFeature $arg }
        'steam-dl-clean' {
            if (-not (Test-Path -LiteralPath $arg) -or $arg -notmatch '\\steamapps\\downloading\\\d+$') { throw 'Ordner nicht gefunden' }
            $b = (Get-DirStats $arg).Bytes; cmd /c rd /s /q "`"$arg`"" | Out-Null; $Sync.Freed += $b
            return "Download-Reste gelöscht ($(Format-Bytes $b))"
        }
        'uac-default' {
            Set-RegTracked 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' 'ConsentPromptBehaviorAdmin' 5 'DWord' 'UAC: Nachfragen auf Standard'
            Set-RegTracked 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' 'PromptOnSecureDesktop' 1 'DWord' 'UAC: sicherer Desktop'
            return 'Benutzerkontensteuerung auf Windows-Standard'
        }
        'remove-oldcopy' { return Remove-OldFolderCopy $arg }
        'sfc' { Write-PcLog 'SFC läuft (ca. 10 Min) …'; $null = & sfc.exe /scannow 2>&1; $c = $LASTEXITCODE; return "SFC beendet (Code $c). Details: $env:windir\Logs\CBS\CBS.log" }
        'dism-restore' { return Invoke-Native 'dism.exe' @('/Online', '/Cleanup-Image', '/RestoreHealth', '/English') 'DISM-Reparatur' }
        'dism-cleanup' { return Invoke-Native 'dism.exe' @('/Online', '/Cleanup-Image', '/StartComponentCleanup', '/English') 'Komponentenspeicher-Bereinigung' }
        'chkdsk' { return Invoke-Native 'chkdsk.exe' @("$($arg):", '/scan') "Online-Prüfung $($arg):" }
        'chkdsk-fix' { Repair-Volume -DriveLetter $arg -OfflineScanAndFix -ErrorAction Stop | Out-Null; return "Reparatur von $($arg): beim nächsten Neustart geplant" }
        'restore-enable' { Enable-ComputerRestore -Drive "$env:SystemDrive\"; Checkpoint-Computer -Description 'Youmu Compactor' -RestorePointType MODIFY_SETTINGS; return 'Computerschutz an, Wiederherstellungspunkt erstellt' }
        'restore-point' { Checkpoint-Computer -Description 'Youmu Compactor' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop; return 'Wiederherstellungspunkt erstellt' }
        'run' {
            switch ($arg) {
                'mdsched' { Start-Process mdsched.exe; return 'Speicherdiagnose geöffnet – dort »Jetzt neu starten« wählen' }
                'perfmon /rel' { Start-Process perfmon.exe '/rel'; return 'Zuverlässigkeitsverlauf geöffnet' }
                default { Start-Process $arg; return "$arg geöffnet" }
            }
        }
        'open' { Start-Process $arg; return 'Geöffnet' }
        default { throw "Unbekannte Aktion $name" }
    }
}

function Move-KnownFolder([string]$Arg) {
    $name, $destRoot = $Arg -split '\|', 2
    $kf = Get-KnownFolders | Where-Object Name -eq $name | Select-Object -First 1
    if (-not $kf) { throw "Ordner $name unbekannt" }
    $src = $kf.Path; $dst = Join-Path $destRoot $name
    if ($src -eq $dst) { return 'Bereits verschoben' }
    Write-PcLog "Kopiere $src → $dst …"
    $null = robocopy $src $dst /E /COPY:DAT /DCOPY:DAT /R:1 /W:1 /XJ /NFL /NDL /NJH /NJS /NP
    if ($LASTEXITCODE -ge 8) { throw "Kopieren fehlgeschlagen (robocopy $LASTEXITCODE) – nichts umgestellt" }
    $a = Get-DirStats $src; $b = Get-DirStats $dst
    if ($b.Files -lt $a.Files) { throw "Kopie unvollständig ($($b.Files) von $($a.Files) Dateien) – nichts umgestellt" }
    $usf = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders'
    $sf = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Folders'
    Set-ItemProperty $usf $kf.Key $dst -Type ExpandString
    Set-ItemProperty $sf $kf.Key $dst -ErrorAction SilentlyContinue
    if ($name -eq 'Downloads' -and (Get-RegValue $usf '{7D83EE9B-2244-4E70-B1F5-5393042AF1E4}')) { Set-ItemProperty $usf '{7D83EE9B-2244-4E70-B1F5-5393042AF1E4}' $dst -Type ExpandString }
    Stop-Process -Name explorer -Force -ErrorAction SilentlyContinue
    Start-Sleep 2
    if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer.exe }
    "»$name« liegt jetzt in $dst ($($b.Files) Dateien, $(Format-Bytes $b.Bytes)). Die alte Kopie in $src wird beim nächsten Scan zum Löschen angeboten."
}

function Remove-OldFolderCopy([string]$Name) {
    $info = $Sync.Data["old-$Name"]
    if (-not $info) { throw 'Keine Daten – bitte neu scannen' }
    $old = $info.Old; $new = $info.New
    $missing = 0
    foreach ($f in Get-ChildItem -LiteralPath $old -Recurse -File -Force -ErrorAction SilentlyContinue) {
        $rel = $f.FullName.Substring($old.Length).TrimStart('\')
        $n = Join-Path $new $rel
        if (-not (Test-Path -LiteralPath $n) -or (Get-Item -LiteralPath $n -Force).Length -ne $f.Length) { $missing++ }
    }
    if ($missing) { throw "$missing Dateien fehlen am neuen Ort – nichts gelöscht. Erst kopieren/prüfen." }
    $r = Remove-DirContents $old
    $Sync.Freed += $r.Freed
    "Alte Kopie gelöscht: $(Format-Bytes $r.Freed)$(if ($r.Failed) { ", $($r.Failed) Dateien gesperrt" })"
}

function Invoke-Fixes([string[]]$Ids) {
    $Sync.State = 'fixing'; $Sync.Freed = [int64]0
    $before = (Get-Volume -DriveLetter C).SizeRemaining
    $sysFix = @($Ids | Where-Object { $_ -match '^(svc-manual|svc-disable|task-off|feature-off|uac-default|hvci-off|hibernate-off|faststart-off|pagefile-auto|hags-on|smb1-off|uac-on|net-reset|appx-remove|dism|chkdsk-fix|trim-on|startup-off|tweak|wu-install|pua-on)' })
    if ($sysFix.Count -and $script:IsAdmin) {
        try { Checkpoint-Computer -Description 'Youmu Compactor vor Änderungen' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop; Write-PcLog 'Wiederherstellungspunkt erstellt' }
        catch { Write-PcLog "Hinweis: kein Wiederherstellungspunkt ($($_.Exception.Message))" }
    }
    # Jede Aktion im Arbeits-Runspace mit Zeitlimit (siehe New-StepWorker). Umzüge laufen ohne Limit,
    # weil ein abgebrochener Umzug halb kopierte Ordner hinterlassen würde.
    $worker = $null
    for ($i = 0; $i -lt $Ids.Count; $i++) {
        $id = $Ids[$i]
        $limit = switch -Regex ($id) { '^move-' { 0 } '^(sfc|dism-|winget-all|wu-install)' { 3600 } '^(uninstall|winget|defender-quickscan|chkdsk)' { 1200 } '^feature-' { 240 } default { 300 } }
        Send-EngineLine "@S|$i|$limit"; $sw = [Diagnostics.Stopwatch]::StartNew(); $st = 'ok'
        if (-not $worker) { try { $worker = New-StepWorker } catch { Write-PcLog "Arbeits-Runspace: $($_.Exception.Message)" } }
        if ($worker) {
            $Sync.FixMsg = $null
            $r = Invoke-StepWorker $worker ([scriptblock]::Create("`$Sync.FixMsg = [string](Invoke-Fix '$($id -replace "'", "''")')")) $(if ($limit) { $limit } else { 86400 })
            if ($r.TimedOut) { $st = 'err'; $worker = $null; $err = "Nach $limit s abgebrochen – Windows hat nicht geantwortet" }
            elseif ($r.Error) { $st = 'err'; $err = ($r.Error -split "`n")[0] }
            else { $msg = $Sync.FixMsg }
        } else {
            try { $msg = Invoke-Fix $id } catch { $st = 'err'; $err = $_.Exception.Message }
        }
        if ($st -eq 'ok') { $Sync.FixResults[$id] = @{ ok = $true; msg = "$msg" }; Write-PcLog "OK  $msg" }
        else { $Sync.FixResults[$id] = @{ ok = $false; msg = $err }; Write-PcLog "FEHLER  $id – $err" }
        Send-EngineLine ("@E|{0}|{1}|{2}" -f $i, [int]$sw.Elapsed.TotalMilliseconds, $st)
    }
    if ($worker) { try { $worker.Runspace.Dispose() } catch {} }
    $gain = (Get-Volume -DriveLetter C).SizeRemaining - $before
    Write-PcLog ("Fertig. C: hat jetzt {0} mehr frei." -f (Format-Bytes ([math]::Max(0, $gain))))
    New-Item -ItemType Directory (Join-Path $Sync.Root "reports") -Force | Out-Null
    Add-Content -LiteralPath (Join-Path $Sync.Root "reports\aktionen.log") -Value ($Sync.Log | Select-Object -Last ($Ids.Count + 3)) -Encoding UTF8 -ErrorAction SilentlyContinue
    Set-ScanProgress 100 'Fertig'
    $Sync.State = 'fixed'
}

# Windows-/Treiber-Updates suchen, laden, installieren – still, in eigenem Thread mit hartem Zeitlimit
# (Treiber 20 Min, sonst 55 Min; das Limit der Aktionsschleife liegt mit 60 Min darüber, damit hier eine klare Meldung entsteht).
function Install-WindowsUpdates([string]$What) {
    $crit = if ($What -eq 'drivers') { "IsInstalled=0 and IsHidden=0 and Type='Driver'" } else { "IsInstalled=0 and IsHidden=0 and Type='Software'" }
    $minutes = if ($What -eq 'drivers') { 20 } else { 55 }
    $kind = if ($What -eq 'drivers') { 'Treiber-Update' } else { 'Update' }
    $ps = [PowerShell]::Create()
    [void]$ps.AddScript({
            param($Crit, $Emit, $Kind)
            function L([string]$m) { if ($Emit) { [Console]::Out.WriteLine(('@L|{0:HH:mm:ss}  {1}' -f (Get-Date), $m)); [Console]::Out.Flush() } }
            try {
                $s = New-Object -ComObject Microsoft.Update.Session
                $s.ClientApplicationID = 'Youmu Compactor'
                L "Suche $($Kind)s …"
                $res = $s.CreateUpdateSearcher().Search($Crit)
                $col = New-Object -ComObject Microsoft.Update.UpdateColl
                $skipped = 0; $names = @()
                foreach ($u in $res.Updates) { if ($u.EulaAccepted) { [void]$col.Add($u); $names += $u.Title } else { $skipped++ } }
                if ($col.Count -eq 0) { return "Keine installierbaren $($Kind)s gefunden" + $(if ($skipped) { " ($skipped brauchen eine Lizenzbestätigung – bitte über Windows Update installieren)" } else { '' }) }
                L "Lade $($col.Count) $Kind(s) herunter …"
                $dl = $s.CreateUpdateDownloader(); $dl.Updates = $col; [void]$dl.Download()
                L 'Installiere …'
                $in = $s.CreateUpdateInstaller(); $in.Updates = $col; $in.ForceQuiet = $true
                $r = $in.Install()
                $txt = @{ 2 = 'erfolgreich'; 3 = 'teilweise erfolgreich'; 4 = 'fehlgeschlagen'; 5 = 'abgebrochen' }[[int]$r.ResultCode]
                if ([int]$r.ResultCode -ge 4) { return "ERR|Installation $txt (Code $($r.ResultCode))" }
                "$($col.Count) $Kind(s) $txt" + $(if ($r.RebootRequired) { ' – NEUSTART nötig' } else { '' }) + $(if ($skipped) { ", $skipped übersprungen (Lizenzbestätigung über Windows Update)" } else { '' }) + ': ' + (($names | Select-Object -First 5) -join '; ')
            } catch { "ERR|$($_.Exception.Message)" }
        }).AddArgument($crit).AddArgument([bool]$Sync.Emit).AddArgument($kind)
    $h = $ps.BeginInvoke()
    if (-not $h.AsyncWaitHandle.WaitOne($minutes * 60000)) {
        try { [void]$ps.BeginStop($null, $null) } catch {}
        throw "Windows Update ist nach $minutes Minuten nicht fertig geworden. Eine angefangene Installation läuft ggf. im Hintergrund weiter – später unter Einstellungen → Windows Update nachsehen."
    }
    $out = "$(@($ps.EndInvoke($h)) | Select-Object -Last 1)"
    $ps.Dispose()
    if ($out -like 'ERR|*') { throw $out.Substring(4) }
    if (-not $out) { throw 'Windows Update hat kein Ergebnis geliefert' }
    $out
}

# Große Datei/Ordner auf ein Datenlaufwerk umziehen: kopieren, prüfen, erst dann Original löschen.
# Lag es auf dem Desktop, bleibt dort eine Verknüpfung. Rückgängig über Undo-DataMove.
function Move-DataItem([string]$Arg) {
    $src, $destDir = $Arg -split '\|', 2
    $src = $src.TrimEnd('\')
    if (-not (Test-Path -LiteralPath $src)) { throw "Nicht gefunden: $src" }
    $it = Get-Item -LiteralPath $src -Force
    if ($it.Attributes -band [IO.FileAttributes]::ReparsePoint) { return 'Bereits verschoben' }
    $dst = Join-Path $destDir $it.Name
    if (Test-Path -LiteralPath $dst) { throw "Am Ziel gibt es schon »$($it.Name)« – nichts verändert" }
    $isDir = $it.PSIsContainer
    $a = if ($isDir) { Get-DirStats $src } else { [pscustomobject]@{ Bytes = [int64]$it.Length; Files = 1 } }
    if ((Get-Volume -DriveLetter $destDir.Substring(0, 1)).SizeRemaining -lt $a.Bytes + 5GB) { throw "Zu wenig Platz auf $($destDir.Substring(0, 2))" }
    New-Item -ItemType Directory -Path $destDir -Force | Out-Null
    Write-PcLog "Kopiere $src → $dst ($(Format-Bytes $a.Bytes)) …"
    if ($isDir) { $null = robocopy $src $dst /E /COPY:DAT /DCOPY:DAT /R:1 /W:1 /XJ /MT:8 /NFL /NDL /NJH /NJS /NP }
    else { $null = robocopy (Split-Path $src) $destDir $it.Name /COPY:DAT /R:1 /W:1 /NFL /NDL /NJH /NJS /NP }
    $rc = $LASTEXITCODE
    $ok = $rc -lt 8 -and $(if ($isDir) { $b = Get-DirStats $dst; $b.Files -ge $a.Files -and $b.Bytes -ge $a.Bytes } else { (Test-Path -LiteralPath $dst) -and (Get-Item -LiteralPath $dst -Force).Length -eq $it.Length })
    if (-not $ok) {
        if ($isDir) { cmd /c rd /s /q "`"$dst`"" | Out-Null } else { Remove-Item -LiteralPath $dst -Force -ErrorAction SilentlyContinue }
        throw "Kopieren fehlgeschlagen (robocopy $rc) – Original unverändert"
    }
    if ($isDir) { cmd /c rd /s /q "`"$src`"" | Out-Null } else { Remove-Item -LiteralPath $src -Force -ErrorAction SilentlyContinue }
    if (Test-Path -LiteralPath $src) { throw "Kopie liegt in $dst, aber das Original wird gerade benutzt und konnte nicht (ganz) entfernt werden – Programm schließen und den Rest in $src von Hand löschen" }
    $desk = (Get-KnownFolders | Where-Object Name -eq 'Desktop').Path
    if ($desk -and $src.StartsWith($desk.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
        try { $lnk = (New-Object -ComObject WScript.Shell).CreateShortcut("$src.lnk"); $lnk.TargetPath = $dst; $lnk.Save() } catch {}
    }
    $Sync.Freed += $a.Bytes
    Add-Undo @{ kind = 'moved'; label = "»$($it.Name)« nach $destDir verschoben"; path = $src; name = $dst }
    "»$($it.Name)« liegt jetzt in $dst ($(Format-Bytes $a.Bytes))"
}

function Undo-DataMove([string]$Orig, [string]$Now) {
    if (-not (Test-Path -LiteralPath $Now)) { throw "Nicht mehr gefunden: $Now" }
    if (Test-Path -LiteralPath $Orig) { throw "Am alten Ort liegt schon wieder etwas: $Orig" }
    $it = Get-Item -LiteralPath $Now -Force
    $a = if ($it.PSIsContainer) { Get-DirStats $Now } else { [pscustomobject]@{ Bytes = [int64]$it.Length; Files = 1 } }
    if ((Get-Volume -DriveLetter $Orig.Substring(0, 1)).SizeRemaining -lt $a.Bytes + 2GB) { throw "Zu wenig Platz auf $($Orig.Substring(0, 2))" }
    Remove-Item -LiteralPath "$Orig.lnk" -Force -ErrorAction SilentlyContinue
    if ($it.PSIsContainer) { $null = robocopy $Now $Orig /E /COPY:DAT /DCOPY:DAT /R:1 /W:1 /XJ /MT:8 /NFL /NDL /NJH /NJS /NP }
    else { $null = robocopy (Split-Path $Now) (Split-Path $Orig) $it.Name /COPY:DAT /R:1 /W:1 /NFL /NDL /NJH /NJS /NP }
    if ($LASTEXITCODE -ge 8) { throw "Zurückkopieren fehlgeschlagen (robocopy $LASTEXITCODE) – Daten liegen weiter in $Now" }
    if ($it.PSIsContainer) { cmd /c rd /s /q "`"$Now`"" | Out-Null } else { Remove-Item -LiteralPath $Now -Force }
}

# Spiel ohne Rückfragen deinstallieren (Steam/Epic öffnen bei ihrer eigenen Deinstallation Dialoge).
# Launcher wird sauber beendet, dann Launcher-Eintrag + Spielordner entfernt. Spielordner sind zu groß für den Papierkorb.
function Remove-Game([string]$Arg) {
    $launcher, $appId, $path = $Arg -split '\|', 3
    $path = "$path".TrimEnd('\')
    $leaf = Split-Path $path -Leaf
    if ($path.Length -lt 8 -or $path -match '^[A-Za-z]:\\?$' -or $path -match '(?i)^[A-Z]:\\(Windows|Program Files( \(x86\))?|ProgramData|Users)(\\[^\\]+)?$') { throw "Unsicherer Pfad – nichts gelöscht: $path" }
    if (-not (Test-Path -LiteralPath $path)) { throw "Spielordner nicht gefunden: $path" }
    $run = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($path + '\', [StringComparison]::OrdinalIgnoreCase) })
    if ($run.Count) { throw "Spiel läuft gerade ($($run[0].ProcessName)) – bitte schließen und erneut versuchen" }
    switch ($launcher) {
        'Steam' {
            if ($path -notmatch '(?i)\\steamapps\\common\\[^\\]+$' -or $appId -notmatch '^\d+$') { throw 'Kein Steam-Spielordner – nichts gelöscht' }
            $lib = $path -replace '(?i)\\steamapps\\common\\[^\\]+$', ''
            if (Get-Process steam -ErrorAction SilentlyContinue) {
                $exe = Get-RegValue 'HKCU:\Software\Valve\Steam' 'SteamExe'
                Write-PcLog 'Beende Steam kurz …'
                if ($exe) { Start-Process -FilePath ($exe -replace '/', '\') -ArgumentList '-shutdown' -ErrorAction SilentlyContinue }
                for ($i = 0; $i -lt 45 -and (Get-Process steam -ErrorAction SilentlyContinue); $i++) { Start-Sleep 1 }
                if (Get-Process steam -ErrorAction SilentlyContinue) { throw 'Steam ließ sich nicht beenden – bitte Steam schließen und erneut versuchen. Nichts gelöscht.' }
            }
            Remove-Item -LiteralPath (Join-Path $lib "steamapps\appmanifest_$appId.acf") -Force -ErrorAction SilentlyContinue
            foreach ($sub in 'downloading', 'shadercache', 'temp') { $d = Join-Path $lib "steamapps\$sub\$appId"; if (Test-Path -LiteralPath $d) { cmd /c rd /s /q "`"$d`"" | Out-Null } }
        }
        'Epic' {
            $man = @(Get-ChildItem "$env:ProgramData\Epic\EpicGamesLauncher\Data\Manifests" -Filter *.item -ErrorAction SilentlyContinue | Where-Object {
                    try { "$((Get-Content -LiteralPath $_.FullName -Raw -Encoding UTF8 | ConvertFrom-Json).InstallLocation)".TrimEnd('\') -eq $path } catch { $false } })
            if (-not $man.Count) { throw 'Epic-Eintrag nicht gefunden – nichts gelöscht' }
            $epic = @(Get-Process EpicGamesLauncher -ErrorAction SilentlyContinue)
            if ($epic.Count) {
                Write-PcLog 'Beende den Epic Games Launcher kurz …'
                foreach ($p in $epic) { [void]$p.CloseMainWindow() }
                for ($i = 0; $i -lt 15 -and (Get-Process EpicGamesLauncher -ErrorAction SilentlyContinue); $i++) { Start-Sleep 1 }
                Get-Process EpicGamesLauncher -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
                Start-Sleep 2
            }
            foreach ($m in $man) { Remove-Item -LiteralPath $m.FullName -Force -ErrorAction SilentlyContinue }
            $dat = "$env:ProgramData\Epic\UnrealEngineLauncher\LauncherInstalled.dat"
            if (Test-Path -LiteralPath $dat) {
                try {
                    $j = [IO.File]::ReadAllText($dat) | ConvertFrom-Json
                    $j.InstallationList = @($j.InstallationList | Where-Object { "$($_.InstallLocation)".TrimEnd('\') -ne $path })
                    [IO.File]::WriteAllText($dat, ($j | ConvertTo-Json -Depth 6), (New-Object Text.UTF8Encoding $false))
                } catch { Write-PcLog "Epic-Liste nicht angepasst: $($_.Exception.Message)" }
            }
        }
        default { throw "Für »$launcher« nicht möglich – bitte über den Launcher deinstallieren" }
    }
    $b = (Get-DirStats $path).Bytes
    Write-PcLog "Lösche $path ($(Format-Bytes $b)) …"
    $it = Get-Item -LiteralPath $path -Force
    if ($it.Attributes -band [IO.FileAttributes]::ReparsePoint) {
        $tgt = "$(@($it.Target)[0])"   # vom Tool verschoben: Ziel löschen, dann die Verknüpfung
        if ($tgt -and (Test-Path -LiteralPath $tgt)) { cmd /c rd /s /q "`"$tgt`"" | Out-Null }
        cmd /c rmdir "`"$path`"" | Out-Null
    } else { cmd /c rd /s /q "`"$path`"" | Out-Null }
    $Sync.Freed += $b
    if (Test-Path -LiteralPath $path) { return "»$leaf« vom Launcher entfernt, einige Dateien waren gesperrt – Rest in $path nach einem Neustart löschen" }
    "»$leaf« deinstalliert ($(Format-Bytes $b) frei)"
}

# Spiel auf ein anderes Laufwerk umziehen; am alten Ort bleibt eine Verknüpfung (Junction), damit Launcher nichts merken
function Move-GameFolder([string]$Arg) {
    $src, $root = $Arg -split '\|', 2
    $src = $src.TrimEnd('\')
    if (-not (Test-Path -LiteralPath $src)) { throw "Ordner nicht gefunden: $src" }
    if ((Get-Item -LiteralPath $src -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { return 'Bereits verschoben' }
    $run = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($src + '\', [StringComparison]::OrdinalIgnoreCase) })
    if ($run.Count) { throw "Spiel läuft gerade ($($run[0].ProcessName)) – bitte schließen und erneut versuchen" }
    $dst = Join-Path $root (Split-Path $src -Leaf)
    if ((Test-Path -LiteralPath $dst) -and @(Get-ChildItem -LiteralPath $dst -Force).Count) { throw "Ziel ist nicht leer: $dst" }
    $a = Get-DirStats $src
    if ((Get-Volume -DriveLetter $root.Substring(0, 1)).SizeRemaining -lt $a.Bytes + 10GB) { throw "Zu wenig Platz auf $($root.Substring(0, 2))" }
    Write-PcLog "Kopiere $src → $dst ($(Format-Bytes $a.Bytes)) …"
    $null = robocopy $src $dst /E /COPY:DAT /DCOPY:DAT /R:1 /W:1 /XJ /MT:8 /NFL /NDL /NJH /NJS /NP
    if ($LASTEXITCODE -ge 8) { cmd /c rd /s /q "`"$dst`"" | Out-Null; throw "Kopieren fehlgeschlagen (robocopy $LASTEXITCODE) – Original unverändert" }
    $b = Get-DirStats $dst
    if ($b.Files -lt $a.Files -or $b.Bytes -lt $a.Bytes) { cmd /c rd /s /q "`"$dst`"" | Out-Null; throw "Kopie unvollständig ($($b.Files)/$($a.Files) Dateien) – Original unverändert" }
    $old = "$src.pcopt-alt"
    try { Rename-Item -LiteralPath $src -NewName (Split-Path $old -Leaf) -ErrorAction Stop }
    catch { cmd /c rd /s /q "`"$dst`"" | Out-Null; throw 'Ordner wird gerade benutzt (Launcher/Update?) – Original unverändert' }
    try { New-Item -ItemType Junction -Path $src -Target $dst -ErrorAction Stop | Out-Null }
    catch { Rename-Item -LiteralPath $old -NewName (Split-Path $src -Leaf); throw "Verknüpfung nicht möglich: $($_.Exception.Message)" }
    cmd /c rd /s /q "`"$old`"" | Out-Null
    $Sync.Freed += $a.Bytes
    Add-Undo @{ kind = 'junction'; label = "»$(Split-Path $src -Leaf)« nach $root verschoben"; path = $src; name = $dst }
    "»$(Split-Path $src -Leaf)« liegt jetzt in $dst ($(Format-Bytes $a.Bytes)), startet wie gewohnt"
}

function Undo-GameMove([string]$Link, [string]$Target) {
    $it = Get-Item -LiteralPath $Link -Force -ErrorAction Stop
    if (-not ($it.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Am alten Ort liegt keine Verknüpfung mehr' }
    $a = Get-DirStats $Target
    if ((Get-Volume -DriveLetter $Link.Substring(0, 1)).SizeRemaining -lt $a.Bytes + 5GB) { throw "Zu wenig Platz auf $($Link.Substring(0, 2))" }
    cmd /c rmdir "`"$Link`"" | Out-Null   # entfernt nur die Verknüpfung
    $null = robocopy $Target $Link /E /COPY:DAT /DCOPY:DAT /R:1 /W:1 /XJ /MT:8 /NFL /NDL /NJH /NJS /NP
    if ($LASTEXITCODE -ge 8) { throw "Zurückkopieren fehlgeschlagen (robocopy $LASTEXITCODE) – Daten liegen weiter in $Target" }
    $b = Get-DirStats $Link
    if ($b.Files -lt $a.Files) { throw "Kopie unvollständig – Daten liegen weiter in $Target" }
    cmd /c rd /s /q "`"$Target`"" | Out-Null
}