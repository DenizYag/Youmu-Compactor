# Umsetzung der Vorschläge. Jede Aktion gibt einen kurzen Ergebnistext zurück oder wirft einen Fehler.
# Zusatzangaben fürs Ergebnis (Neustart nötig, Suchlink, Von/Nach) setzt eine Aktion über Set-FixInfo.

function Set-FixInfo {
    param([switch]$Reboot, [string]$Url, [string]$From, [string]$To, $Packages)
    if ($null -eq $Sync.FixExtra) { $Sync.FixExtra = @{} }
    if ($Reboot) { $Sync.FixExtra.reboot = $true }
    if ($Url) { $Sync.FixExtra.url = $Url }
    if ($From) { $Sync.FixExtra.from = $From }
    if ($To) { $Sync.FixExtra.to = $To }
    if ($null -ne $Packages) { $Sync.FixExtra.packages = @($Packages) }
}

# Nach einer Registry-Änderung zurücklesen: steht der Wert nicht drin, ist der Fix nicht erledigt
function Assert-RegValue([string]$Path, [string]$Name, $Expected, [string]$What) {
    $cur = Get-RegValue $Path $Name
    if ($Expected -is [array]) { $ok = $cur -is [array] -and $cur.Count -ge 1 -and [int]$cur[0] -eq [int]$Expected[0] }
    else { $ok = $null -ne $cur -and "$cur" -eq "$Expected" }
    if (-not $ok) { throw ("{0}: Änderung wurde nicht übernommen ({1} ist {2}) – Windows oder eine Richtlinie blockiert sie" -f $What, $Name, $(if ($null -eq $cur) { 'nicht gesetzt' } else { "$cur" })) }
}

# Ehrlicher Hinweis am Ergebnistext, wenn die Aktion nicht über »Rückgängig« zurückzuholen ist (mehrfach angewendet bleibt er einmal stehen)
function Get-NichtZurueck([string]$Text) {
    $hinweis = 'Nicht über Rückgängig zurückholbar.'
    if ($Text.EndsWith($hinweis)) { return $Text }
    '{0}. {1}' -f $Text.TrimEnd('.', ' '), $hinweis
}

# Stopp-Marke: liegt stop.flag im Arbeitsordner, sollen keine weiteren Schritte mehr starten. Die Marke wird dabei gelöscht.
function Test-StoppMarke {
    $f = Join-Path $Sync.Root 'stop.flag'
    if (-not [IO.File]::Exists($f)) { return $false }
    try { [IO.File]::Delete($f) } catch { Write-PcLog "stop.flag nicht gelöscht ($($_.Exception.GetType().Name))" }
    $true
}

# Erwartete Dauer je Aktion in ms (Startwert für die Zeitschätzung der App; die App passt sie nach echten Dauern an)
function Get-FixExpectMs([string]$Id) {
    switch -Regex ($Id) {
        '^winget-all$' { $n = [int]$Sync.Data.WingetCount; if ($n -lt 1) { $n = 5 }; return $n * 40000 }
        '^winget:' { return 40000 }
        '^wu-install:drivers' { return 300000 }
        '^wu-install' { return 600000 }
        '^sfc$' { return 900000 }
        '^dism-' { return 900000 }
        '^(uninstall|uninstall-game):' { return 60000 }
        '^appx-remove:' { return 15000 }
        '^feature-off:' { return 90000 }
        '^defender-quickscan' { return 300000 }
        '^defender-update' { return 60000 }
        '^chkdsk:' { return 120000 }
        '^(move-|remove-oldcopy)' { return 120000 }
        '^(clean:|recycle-empty|dupes-recycle|installers-recycle|steam-dl-clean)' { return 20000 }
        '^restore-' { return 30000 }
        '^(tweak|startup-|hvci-off|uac-|gamemode|gamedvr|hags-on|mouseaccel|faststart|cpu-max|powerplan|path-clean|dns-flush)' { return 1000 }
        '^(svc-|task-off|guest-off|firewall-on|smb1-off|pua-on|wu-on|trim-on|defrag-task|hibernate-off|pagefile-auto|net-reset|chkdsk-fix)' { return 3000 }
        default { return 5000 }
    }
}

# winget-Fehler in Klartext. Ergebnis @{ State = ok|reboot|err; Reason }
function Get-WingetReason([int]$Code, [string]$Out) {
    if ($Code -eq 0) { return @{ State = 'ok'; Reason = '' } }
    # Jeder Grund: eine kurze Zeile, Ursache + was zu tun ist; der rohe Code steht am Ende in Klammern.
    $hex = '0x{0:X8}' -f $Code
    $o = "$Out"
    if ($hex -in '0x8A150109', '0x8A15010B') { return @{ State = 'reboot'; Reason = 'Neustart nötig, um das Update abzuschließen' } }
    if ($hex -in '0x8A15010D', '0x8A150061') { return @{ State = 'ok'; Reason = 'war schon aktuell' } }
    # Exitcode des Hersteller-Installers (MSI/EXE), steht in der winget-Ausgabe
    if ($o -match '(?i)(installer failed with exit code|Installer.{0,40}Exitcode)\D{0,4}(-?\d+)') {
        $ic = [int64]$matches[2]
        if ($ic -in 3010, 1641) { return @{ State = 'reboot'; Reason = 'Neustart nötig, um das Update abzuschließen' } }
        $why = Get-InstallerCodeText $ic
        if (-not $why) { $why = 'Installer des Herstellers fehlgeschlagen – im Programm oder von der Herstellerseite aktualisieren' }
        return @{ State = 'err'; Reason = "$why (Code $ic)" }
    }
    # HRESULT aus einem Windows-/MSI-Fehler (0x8007xxxx): den Windows-Code dahinter übersetzen
    if (($Code -band 0xFFFF0000) -eq 0x80070000) {
        $w = $Code -band 0xFFFF
        if ($w -in 3010, 1641) { return @{ State = 'reboot'; Reason = 'Neustart nötig, um das Update abzuschließen' } }
        $why = Get-InstallerCodeText $w
        if ($why) { return @{ State = 'err'; Reason = "$why ($hex)" } }
    }
    $close = 'Programm läuft noch – schließen (auch im Infobereich unten rechts) und erneut versuchen'
    $map = @{
        '0x8A150001' = 'Interner winget-Fehler – winget über den Microsoft Store (App-Installer) aktualisieren'
        '0x8A150003' = 'winget-Befehl fehlgeschlagen – später erneut oder von der Herstellerseite aktualisieren'
        '0x8A150005' = 'Vorgang wurde abgebrochen – erneut versuchen oder das Programm selbst aktualisieren lassen'
        '0x8A150006' = 'Installer ließ sich nicht starten – im Programm oder von der Herstellerseite aktualisieren'
        '0x8A150008' = 'Download fehlgeschlagen – Internetverbindung prüfen und erneut versuchen'
        '0x8A15000F' = 'winget-Paketquelle defekt – Befehl »winget source reset --force« als Admin, dann erneut'
        '0x8A150010' = 'Kein passender Installer für dieses Windows – von der Herstellerseite installieren'
        '0x8A150011' = 'Prüfsumme des Installers falsch (Datei vom Hersteller geändert) – in ein paar Tagen erneut'
        '0x8A150014' = 'In winget nicht gefunden – im Programm oder von der Herstellerseite aktualisieren'
        '0x8A150015' = 'Mehrere passende Pakete gefunden – Update im Programm selbst oder von der Herstellerseite'
        '0x8A150017' = 'In winget nicht gefunden – im Programm oder von der Herstellerseite aktualisieren'
        '0x8A15002B' = 'Kein passendes Update (installierte Version unbekannt) – im Programm selbst aktualisieren'
        '0x8A150044' = 'Quelle verlangt Zustimmung zu Bedingungen – winget einmal von Hand ausführen'
        '0x8A150056' = $close
        '0x8A15008E' = 'Neue Version nutzt anderes Installationsverfahren – alte deinstallieren, neue installieren'
        '0x8A150101' = $close
        '0x8A150102' = 'Eine andere Installation läuft gerade – warten und später erneut versuchen'
        '0x8A150103' = 'Eine Datei des Programms ist in Benutzung – Programm schließen und erneut versuchen'
        '0x8A150104' = 'Eine benötigte Komponente fehlt – Programm von der Herstellerseite installieren'
        '0x8A150105' = 'Nicht genug Speicherplatz – Platz auf dem Systemlaufwerk schaffen und erneut versuchen'
        '0x8A150106' = 'Nicht genug Arbeitsspeicher – andere Programme schließen und erneut versuchen'
        '0x8A150107' = 'Keine Internetverbindung – Verbindung prüfen und erneut versuchen'
        '0x8A150108' = 'Installer-Fehler, den nur der Hersteller lösen kann – von der Herstellerseite installieren'
        '0x8A15010A' = 'Erst den PC neu starten, dann erneut versuchen'
        '0x8A15010C' = 'Installer abgebrochen – Programm schließen und erneut versuchen oder manuell aktualisieren'
        '0x8A15010E' = 'Eine neuere Version ist schon installiert – nichts zu tun'
        '0x8A15010F' = 'Durch eine Richtlinie blockiert (Firma/Schule) – Admin fragen'
        '0x8A150110' = 'Abhängigkeiten ließen sich nicht installieren – von der Herstellerseite installieren'
        '0x8A150111' = $close
        '0x8A150112' = 'Installer lehnt die Parameter ab – Update im Programm selbst oder von der Herstellerseite'
        '0x8A150113' = 'Neue Version läuft nicht auf diesem Windows – alte Version behalten'
        '0x8A150114' = 'Programm lässt sich nicht per winget aktualisieren – im Programm selbst aktualisieren'
        '0x800401F5' = 'Installer nicht startbar (in winget nicht auffindbar) – im Programm selbst aktualisieren'
        '0x800704C7' = 'Installer abgebrochen – Programm schließen und erneut versuchen oder manuell aktualisieren'
        '0x80072EE7' = 'Server nicht erreichbar – Internetverbindung prüfen und erneut versuchen'
        '0x80072EFD' = 'Server nicht erreichbar – Internetverbindung prüfen und erneut versuchen'
        '0x80073D02' = $close
        '0x80073CF3' = 'Store-App-Update passt nicht zu installierten Teilen – über den Microsoft Store aktualisieren'
        '0x80073CF9' = 'Store-App-Installation fehlgeschlagen – über den Microsoft Store aktualisieren'
    }
    if ($map.ContainsKey($hex)) { return @{ State = 'err'; Reason = "$($map[$hex]) ($hex)" } }
    $rx = [ordered]@{
        '(?i)install technology|Installationstechnologie' = $map['0x8A15008E']
        '(?i)hash.{0,40}(not match|mismatch)|Hash.{0,60}stimmt nicht' = $map['0x8A150011']
        '(?i)no applicable (update|upgrade)|kein anwendbares' = $map['0x8A15002B']
        '(?i)version.{0,30}cannot be determined|Version.{0,40}nicht (ermittelt|bestimmt)' = 'Installierte Version unbekannt – im Programm selbst aktualisieren'
        '(?i)no installed package|kein installiertes Paket' = $map['0x8A150014']
        '(?i)application not found' = $map['0x800401F5']
        '(?i)currently running|in use|wird (gerade|derzeit) (ausgeführt|verwendet)' = $close
        '(?i)cancel|abgebrochen' = $map['0x8A15010C']
        '(?i)download.{0,30}fail|Download.{0,40}fehl' = $map['0x8A150008']
        '(?i)restart|reboot|Neustart' = $map['0x8A15010A']
    }
    foreach ($k in $rx.Keys) { if ($o -match $k) { return @{ State = 'err'; Reason = "$($rx[$k]) ($hex)" } } }
    @{ State = 'err'; Reason = "Update per winget fehlgeschlagen – im Programm oder von der Herstellerseite aktualisieren ($hex)" }
}

# Exitcodes von Windows-Installer (MSI) und üblichen EXE-Installern in Klartext; '' = unbekannt
function Get-InstallerCodeText([int64]$C) {
    switch ($C) {
        1 { 'Installer ist mit einem allgemeinen Fehler abgebrochen – von der Herstellerseite installieren' }
        2 { 'Installer ist mit einem allgemeinen Fehler abgebrochen – von der Herstellerseite installieren' }
        5 { 'Zugriff verweigert – App als Administrator starten und erneut versuchen' }
        1223 { 'Installer abgebrochen – meist lief das Programm noch; schließen und erneut versuchen' }
        1601 { 'Windows-Installer-Dienst nicht erreichbar – PC neu starten und erneut versuchen' }
        1602 { 'Installer abgebrochen – meist lief das Programm noch; schließen und erneut versuchen' }
        1603 { 'Schwerer Installer-Fehler – PC neu starten, sonst von der Herstellerseite installieren' }
        1605 { 'Alte Version nicht mehr korrekt installiert – neue Version von der Herstellerseite installieren' }
        1612 { 'Installationsquelle der alten Version fehlt – alte deinstallieren, neue installieren' }
        1618 { 'Eine andere Installation läuft gerade – warten, bis sie fertig ist, dann erneut versuchen' }
        1619 { 'Installer-Datei ließ sich nicht öffnen – erneut versuchen oder von der Herstellerseite laden' }
        1620 { 'Installer-Datei ist beschädigt – erneut versuchen oder von der Herstellerseite laden' }
        1625 { 'Durch eine Richtlinie blockiert (Firma/Schule) – Admin fragen' }
        1633 { 'Installer passt nicht zu diesem Windows (32/64 Bit) – von der Herstellerseite installieren' }
        1638 { 'Andere Version installiert – alte deinstallieren, neue installieren (Daten bleiben meist)' }
        1639 { 'Installer lehnt die Parameter ab – Update im Programm selbst oder von der Herstellerseite' }
        1642 { 'Update passt nicht zur installierten Version – neu von der Herstellerseite installieren' }
        1650 { 'Installer-Fehler beim Zugriff – Programm schließen, neu starten und erneut versuchen' }
        default { '' }
    }
}

# Ein Paket per winget aktualisieren. Ergebnis @{ State; Reason; Name; Version; Url }
function Invoke-WingetUpgrade([string]$Wg, [string]$Id, [string]$Name, [string]$Version) {
    if (-not $Name) { $info = $Sync.Data.WingetInfo; if ($info -and $info[$Id]) { $Name = $info[$Id].Name; $Version = $info[$Id].Version } }
    if (-not $Name) { $Name = $Id }
    $o = & $Wg upgrade --id $Id --exact --silent --include-unknown --accept-package-agreements --accept-source-agreements --disable-interactivity 2>&1 | Out-String
    $r = Get-WingetReason ([int]$LASTEXITCODE) $o
    @{ State = $r.State; Reason = $r.Reason; Name = $Name; Version = $Version; Url = $(if ($r.State -eq 'err') { Get-UpdateSearchUrl $Name $Version } else { '' }) }
}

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
    Assert-RegValue $ap $name $bytes $lbl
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
    if ($Id -eq 'do-cache') { try { Delete-DeliveryOptimizationCache -Force -ErrorAction Stop | Out-Null } catch { Write-PcLog "Übermittlungsoptimierung nicht geleert ($($_.Exception.GetType().Name))" } }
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
    Get-NichtZurueck $msg
}

function Invoke-Native([string]$Exe, [string[]]$ArgList, [string]$What) {
    Write-PcLog "$What läuft …"
    $out = & $Exe @ArgList 2>&1 | Out-String
    $code = $LASTEXITCODE
    $tail = (($out -replace "`0", '') -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -Last 3) -join ' / '
    if ($code -ne 0) { throw "$What beendet mit Code $code. $tail" }
    "$What fertig. $tail"
}

# Darf dieser Ordner mit »rd /s /q« gelöscht werden? Reine Prüfung, löscht nichts.
# Nein bei: Laufwerks-/Freigabewurzel, relativen Pfaden, Sonderzeichen wie " < > | * ?, allem in und über Windows sowie
# Programm- und Benutzerordnern selbst und allem darüber. Unterordner von Programmen/Benutzer (z. B. Steam in »Program Files (x86)«) bleiben erlaubt.
# Ebenfalls nein: Desktop, Dokumente, AppData usw. selbst (auch umgezogene), Boot-/Wiederherstellungsordner, Microsoft-Daten und Netzpfade auf den eigenen PC.
# 8.3-Kurznamen (PROGRA~1) löst GetFullPath auf, solange der Ordner existiert.
function Test-LoeschPfadErlaubt([string]$Pfad) {
    if ([string]::IsNullOrWhiteSpace($Pfad) -or $Pfad -match '["<>|*?]' -or $Pfad -notmatch '^([A-Za-z]:\\|\\\\[^\\?.])') { return $false }
    try { $voll = [IO.Path]::GetFullPath($Pfad).TrimEnd('\') } catch { return $false }
    $wurzel = [IO.Path]::GetPathRoot($voll)
    if (-not $voll.Substring($wurzel.Length).Trim('\')) { return $false }   # Wurzel selbst
    if ($voll -match '(?i)^[A-Z]:\\(Users\\[^\\]+|Users|Windows|Program Files( \(x86\))?|ProgramData|\$Recycle\.Bin|System Volume Information|Boot|EFI|Recovery)$') { return $false }
    if ($voll -match '(?i)^[A-Z]:\\Users\\[^\\]+\\(Desktop|Documents|Downloads|Pictures|Music|Videos|OneDrive[^\\]*|AppData(\\(Local|LocalLow|Roaming))?)$') { return $false }
    if ($voll -match '(?i)^[A-Z]:\\(ProgramData\\Microsoft|Program Files( \(x86\))?\\(Common Files|WindowsApps))(\\|$)') { return $false }
    if ($voll -match '^\\\\([^\\]+)\\([^\\]+)' -and ($matches[2].EndsWith('$') -or $matches[1] -in 'localhost', '127.0.0.1', $env:COMPUTERNAME)) { return $false }   # Verwaltungsfreigaben (C$) und der eigene PC über das Netz
    if ($env:windir -and $voll.StartsWith($env:windir.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) { return $false }   # nichts unter Windows
    $geschuetzt = @($env:windir, $env:ProgramFiles, ${env:ProgramFiles(x86)}, $env:ProgramW6432, $env:ProgramData, $env:USERPROFILE) +
        @('Desktop', 'MyDocuments', 'MyPictures', 'MyMusic', 'MyVideos' | ForEach-Object { [Environment]::GetFolderPath($_) }) | Where-Object { $_ } | ForEach-Object { $_.TrimEnd('\') }
    foreach ($g in $geschuetzt) {
        if ($g -ieq $voll -or $g.StartsWith($voll + '\', [StringComparison]::OrdinalIgnoreCase)) { return $false }
    }
    $true
}

# Einziger Ort für »rd /s /q«. Der Pfad geht über eine Umgebungsvariable, damit cmd darin nichts ersetzt (%NAME%).
function Remove-OrdnerBaum([string]$Pfad) {
    if (-not (Test-LoeschPfadErlaubt $Pfad)) { throw "Unsicherer Pfad – nichts gelöscht: $Pfad" }
    $env:PCOPT_RD = [IO.Path]::GetFullPath($Pfad).TrimEnd('\')
    try { cmd /d /c 'rd /s /q "%PCOPT_RD%"' | Out-Null } finally { Remove-Item Env:\PCOPT_RD -ErrorAction SilentlyContinue }
}

# Spielordner, die nie gelöscht werden: zu kurz, Laufwerkswurzel oder Windows-/Programm-/Benutzerordner (auch eine Ebene darunter)
function Test-SpielPfadUnsicher([string]$Pfad) {
    $Pfad.Length -lt 8 -or $Pfad -match '^[A-Za-z]:\\?$' -or $Pfad -match '(?i)^[A-Z]:\\(Windows|Program Files( \(x86\))?|ProgramData|Users)(\\[^\\]+)?$'
}

function Invoke-Fix([string]$FixId) {
    $name, $arg = $FixId -split ':', 2
    switch ($name) {
        'clean' { return Invoke-Clean $arg }
        'recycle-empty' { Clear-RecycleBin -Force -ErrorAction Stop; return (Get-NichtZurueck 'Papierkorb geleert') }
        'startup-off' { return Set-StartupState $arg $false }
        'startup-on' { return Set-StartupState $arg $true }
        'svc-manual' { $s = Get-Service $arg -ErrorAction Stop; $old = $s.StartType; Set-Service $arg -StartupType Manual -ErrorAction Stop; Add-Undo @{ kind = 'service'; label = "Dienst $($s.DisplayName) auf Manuell"; name = $arg; old = "$old" }; return "Dienst $($s.DisplayName): $old → Manuell" }
        'trim-on' { $o = fsutil behavior set DisableDeleteNotify 0 2>&1 | Out-String; if ($LASTEXITCODE -ne 0) { throw "TRIM ließ sich nicht einschalten: $(Format-Reason $o)" }; return (Get-NichtZurueck 'TRIM eingeschaltet') }
        'defrag-task-on' { Enable-ScheduledTask -TaskPath '\Microsoft\Windows\Defrag\' -TaskName 'ScheduledDefrag' -ErrorAction Stop | Out-Null; return 'Automatische Laufwerksoptimierung eingeschaltet' }
        'hibernate-off' { $o = powercfg /h off 2>&1 | Out-String; if ($LASTEXITCODE -ne 0) { throw "Ruhezustand ließ sich nicht abschalten: $(Format-Reason $o)" }; return (Get-NichtZurueck 'Ruhezustand abgeschaltet, hiberfil.sys entfernt') }
        'faststart-off' { $k = 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power'; Set-RegTracked $k 'HiberbootEnabled' 0 'DWord' 'Schnellstart abgeschaltet'; Assert-RegValue $k HiberbootEnabled 0 'Schnellstart'; return 'Schnellstart abgeschaltet' }
        'powerplan' {
            $g = @{ balanced = '381b4222-f694-41f0-9685-ff5bb260df2e'; high = '8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c' }[$arg]
            $list = (powercfg /list) -join "`n"
            # Bisherigen Plan merken (Sprache der Ausgabe egal: nur die GUID zählt), damit »Rückgängig« ihn wieder aktiviert
            $alt = if ((powercfg /getactivescheme) -join ' ' -match '[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}') { $matches[0] } else { '' }
            if ($alt -eq $g) { return "Energieplan »$arg« war schon aktiv – nichts geändert" }
            if ($list -notmatch $g) { powercfg -duplicatescheme $g | Out-Null }
            powercfg /setactive $g
            if ($LASTEXITCODE -ne 0) { throw 'Energieplan konnte nicht gesetzt werden' }
            if ($alt -and $alt -ne $g) { Add-Undo @{ kind = 'powerplan'; label = "Energieplan »$arg« aktiviert (vorher $alt)"; name = $alt }; return "Energieplan »$arg« aktiv" }
            return "Energieplan »$arg« aktiv. Der vorherige Plan ließ sich nicht ermitteln, daher nicht über Rückgängig zurückholbar."
        }
        'pagefile-auto' { $cs = Get-CimInstance Win32_ComputerSystem; Set-CimInstance -InputObject $cs -Property @{ AutomaticManagedPagefile = $true }; return (Get-NichtZurueck 'Auslagerungsdatei automatisch – Neustart nötig') }
        'gamemode-on' { Set-RegTracked 'HKCU:\Software\Microsoft\GameBar' 'AutoGameModeEnabled' 1 'DWord' 'Spielmodus eingeschaltet'; return 'Spielmodus eingeschaltet' }
        'gamedvr-off' {
            Set-RegTracked 'HKCU:\System\GameConfigStore' 'GameDVR_Enabled' 0 'DWord' 'Hintergrundaufnahme aus (Spielkonfiguration)'
            Set-RegTracked 'HKCU:\Software\Microsoft\Windows\CurrentVersion\GameDVR' 'AppCaptureEnabled' 0 'DWord' 'Hintergrundaufnahme aus (Aufnahme)'
            return 'Hintergrundaufnahme abgeschaltet'
        }
        'hags-on' { Set-RegTracked 'HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers' 'HwSchMode' 2 'DWord' 'GPU-Planung eingeschaltet'; return 'GPU-Planung eingeschaltet – wirkt nach Neustart' }
        'mouseaccel-off' {
            foreach ($n in 'MouseSpeed', 'MouseThreshold1', 'MouseThreshold2') { Set-RegTracked 'HKCU:\Control Panel\Mouse' $n '0' 'String' "Mausbeschleunigung aus ($n)" }
            return 'Mausbeschleunigung aus – wirkt nach Ab-/Anmelden'
        }
        'smb1-off' { Set-SmbServerConfiguration -EnableSMB1Protocol $false -Force -Confirm:$false; return (Get-NichtZurueck 'SMBv1 abgeschaltet') }
        'firewall-on' { Set-NetFirewallProfile -Name $arg -Enabled True; return (Get-NichtZurueck "Firewall $arg eingeschaltet") }
        'uac-on' { Set-RegTracked 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' 'EnableLUA' 1 'DWord' 'UAC eingeschaltet'; return 'UAC eingeschaltet – Neustart nötig' }
        'guest-off' { Get-LocalUser | Where-Object { $_.SID -like '*-501' } | Disable-LocalUser; return (Get-NichtZurueck 'Gastkonto deaktiviert') }
        'wu-on' {
            $alt = (Get-Service wuauserv -ErrorAction Stop).StartType
            Set-Service wuauserv -StartupType Manual -ErrorAction Stop
            # shortcut: »Automatisch (verzögerter Start)« meldet PowerShell 5.1 als Automatic; Rückgängig stellt dann Automatisch ohne Verzögerung her
            if ("$alt" -ne 'Manual') { Add-Undo @{ kind = 'service'; label = 'Dienst Windows Update auf Manuell'; name = 'wuauserv'; old = "$alt" } }
            Start-Service wuauserv -ErrorAction Stop
            return 'Windows Update aktiviert'
        }
        'defender-update' { Update-MpSignature -ErrorAction Stop; return 'Virendefinitionen aktualisiert' }
        'defender-quickscan' { Write-PcLog 'Defender-Schnellscan läuft …'; Start-MpScan -ScanType QuickScan -ErrorAction Stop; $t = @(Get-MpThreatDetection -ErrorAction SilentlyContinue | Where-Object { $_.InitialDetectionTime -gt (Get-Date).AddMinutes(-60) }).Count; return "Schnellscan fertig, $t Funde" }
        'defender-fullscan' { Start-MpScan -ScanType FullScan -AsJob | Out-Null; return 'Vollständiger Scan läuft im Hintergrund (Fortschritt in Windows-Sicherheit)' }
        'dns-flush' { Clear-DnsClientCache; return 'DNS-Cache geleert' }
        'net-reset' { $o = netsh winsock reset 2>&1 | Out-String; if ($LASTEXITCODE -ne 0) { throw "Netzwerk-Reset fehlgeschlagen: $(Format-Reason $o)" }; netsh int ip reset | Out-Null; Set-FixInfo -Reboot; return (Get-NichtZurueck 'Netzwerk zurückgesetzt – wirkt nach Neustart') }
        'appx-remove' {
            Remove-AppxPackage -Package $arg -ErrorAction Stop
            if (Get-AppxPackage | Where-Object { $_.PackageFullName -eq $arg }) { throw "App $(($arg -split '_')[0]) ist noch installiert" }
            return (Get-NichtZurueck "App entfernt: $(($arg -split '_')[0])")
        }
        'uninstall' { return (Get-NichtZurueck (Invoke-Uninstall $arg)) }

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
                foreach ($r in $d.Remove) { try { $len = (Get-Item -LiteralPath $r).Length; Move-ToRecycleBin $r; $n++; $b += $len } catch { Write-PcLog "Datei nicht in den Papierkorb verschoben ($($_.Exception.GetType().Name))" } }
            }
            return "$n Duplikate ($(Format-Bytes $b)) in den Papierkorb verschoben"
        }
        'installers-recycle' {
            $n = 0; $b = [int64]0
            foreach ($f in $Sync.Data.OldInstallers) { try { $len = (Get-Item -LiteralPath $f).Length; Move-ToRecycleBin $f; $n++; $b += $len } catch { Write-PcLog "Datei nicht in den Papierkorb verschoben ($($_.Exception.GetType().Name))" } }
            return "$n Dateien ($(Format-Bytes $b)) in den Papierkorb verschoben"
        }
        'winget' {
            $wg = Get-WingetPath; if (-not $wg) { throw 'winget nicht gefunden' }
            $info = if ($Sync.Data.WingetInfo) { $Sync.Data.WingetInfo[$arg] } else { $null }
            $nm = if ($info) { $info.Name } else { $arg }
            Write-PcLog "Aktualisiere $nm …"; Send-StepNote "Aktualisiere $nm …"
            $r = Invoke-WingetUpgrade $wg $arg
            if ($r.State -eq 'err') { Set-FixInfo -Url $r.Url; throw "$($r.Name): $($r.Reason)" }
            if ($r.State -eq 'reboot') { Set-FixInfo -Reboot; return "$($r.Name) aktualisiert – wirkt nach Neustart" }
            return "$($r.Name) aktualisiert" + $(if ($info -and $info.Available) { " ($($info.Version) → $($info.Available))" })
        }
        'winget-all' {
            $wg = Get-WingetPath; if (-not $wg) { throw 'winget nicht gefunden' }
            Send-StepNote 'Frage winget nach verfügbaren Updates …'
            # Erst in eine Variable: Get-WingetUpgrades gibt das Array als ein Objekt aus, direkt in die Pipeline käme es als ein einziges $_
            $alle = Get-WingetUpgrades
            $list = @($alle | Where-Object { $_.Id })
            # Nur was der Scan als Update angeboten hat: zum Deinstallieren Vorgeschlagenes (RemoveSuggest) bleibt draußen
            $offered = $Sync.Data.WingetInfo
            if ($offered -and $offered.Count) { $list = @($list | Where-Object { $offered.ContainsKey($_.Id) }) }
            elseif ($Sync.Data.RemoveSuggest) {
                $rmN = @($Sync.Data.RemoveSuggest | ForEach-Object { "$($_.Name)".ToLowerInvariant() } | Where-Object { $_.Length -ge 4 })
                $list = @($list | Where-Object { $n = "$($_.Name)".ToLowerInvariant(); -not @($rmN | Where-Object { $n.StartsWith($_) -or $_.StartsWith($n) }).Count })
            }
            if (-not $list.Count) { return 'Alle angebotenen Programme sind bereits aktuell' }
            $ok = 0; $bad = @(); $pk = @(); $k = 0; $reb = $false
            foreach ($x in $list) {
                $k++
                Write-PcLog "Aktualisiere $($x.Name) ($k von $($list.Count)) …"; Send-StepNote "Paket $k von $($list.Count): $($x.Name)"
                $r = Invoke-WingetUpgrade $wg $x.Id $x.Name $x.Version
                $pk += [ordered]@{ id = $x.Id; name = $x.Name; ok = ($r.State -ne 'err'); msg = $(if ($r.State -eq 'err') { $r.Reason } elseif ($r.State -eq 'reboot') { 'aktualisiert – wirkt nach Neustart' } else { "aktualisiert ($($x.Version) → $($x.Available))" }); url = $r.Url }
                if ($r.State -eq 'err') { $bad += "$($x.Name): $($r.Reason)"; Write-PcLog "  $($x.Name): $($r.Reason)" } else { $ok++; if ($r.State -eq 'reboot') { $reb = $true } }
            }
            Set-FixInfo -Packages $pk
            if ($reb) { Set-FixInfo -Reboot }
            $msg = "$ok von $($list.Count) Programmen aktualisiert"
            if ($bad.Count) {
                Set-FixInfo -Url (@($pk | Where-Object { -not $_.ok })[0].url)
                # Erste Zeile kurz (Live-Anzeige zeigt nur sie), darunter je Programm eine vollständige Zeile
                throw ("{0}, {1} nicht:`n{2}" -f $msg, $bad.Count, ($bad -join "`n"))
            }
            return $msg
        }
        'tweak' {
            if ($arg -eq 'widgets') { return Disable-Widgets }
            $m = Invoke-Tweak $arg
            $t = $script:Tweaks | Where-Object { $_.id -eq $arg } | Select-Object -First 1
            if ($t) { Assert-RegValue $t.path $t.name $t.good $t.label }
            return $m
        }
        'pua-on' { Set-MpPreference -PUAProtection Enabled -ErrorAction Stop; if ((Get-MpPreference).PUAProtection -ne 1) { throw 'PUA-Schutz ist weiterhin aus (evtl. durch Richtlinie gesperrt)' }; return 'PUA-Schutz eingeschaltet' }
        'start-app' { if (-not (Test-Path -LiteralPath $arg)) { throw "Nicht gefunden: $arg" }; Start-Process -FilePath $arg; return "Gestartet: $([IO.Path]::GetFileName($arg))" }
        'wu-install' { return Install-WindowsUpdates $arg }
        'move-folder' { return (Get-NichtZurueck (Move-KnownFolder $arg)) }
        'move-game' { return Move-GameFolder $arg }
        'move-item' { return Move-DataItem $arg }
        'uninstall-game' { return (Get-NichtZurueck (Remove-Game $arg)) }   # Name beginnt mit »uninstall«: Zeitlimit 20 Min in Invoke-Fixes
        'hvci-off' {
            $pol = Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DeviceGuard' 'HypervisorEnforcedCodeIntegrity'
            if ($pol -in 1, 2) { throw 'Speicherintegrität wird per Richtlinie erzwungen (Gruppenrichtlinie/Firma) – hier nicht abschaltbar' }
            $k = 'HKLM:\SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity'
            Set-RegTracked $k 'Enabled' 0 'DWord' 'Speicherintegrität'
            Assert-RegValue $k 'Enabled' 0 'Speicherintegrität'
            Set-FixInfo -Reboot
            return 'Speicherintegrität aus – wirkt nach dem Neustart'
        }
        'cpu-max-100' { powercfg /setacvalueindex scheme_current sub_processor PROCTHROTTLEMAX 100; powercfg /setdcvalueindex scheme_current sub_processor PROCTHROTTLEMAX 100; powercfg /setactive scheme_current; return (Get-NichtZurueck 'CPU darf wieder voll takten') }
        'svc-disable' { return Disable-BloatService $arg }
        'task-off' { return Disable-BloatTask $arg }
        'feature-off' { return Disable-BloatFeature $arg }
        'steam-dl-clean' {
            if (-not (Test-Path -LiteralPath $arg) -or $arg -notmatch '\\steamapps\\downloading\\\d+$') { throw 'Ordner nicht gefunden' }
            $b = (Get-DirStats $arg).Bytes; Remove-OrdnerBaum $arg; $Sync.Freed += $b
            return (Get-NichtZurueck "Download-Reste gelöscht ($(Format-Bytes $b))")
        }
        'uac-default' {
            Set-RegTracked 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' 'ConsentPromptBehaviorAdmin' 5 'DWord' 'UAC: Nachfragen auf Standard'
            Set-RegTracked 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' 'PromptOnSecureDesktop' 1 'DWord' 'UAC: sicherer Desktop'
            Assert-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' 'ConsentPromptBehaviorAdmin' 5 'UAC'
            Assert-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' 'PromptOnSecureDesktop' 1 'UAC'
            return 'Benutzerkontensteuerung auf Windows-Standard'
        }
        'remove-oldcopy' { return (Get-NichtZurueck (Remove-OldFolderCopy $arg)) }
        'sfc' { Write-PcLog 'SFC läuft (ca. 10 Min) …'; $null = & sfc.exe /scannow 2>&1; return Get-SfcText $LASTEXITCODE }   # kein throw: sfc liefert auch nach erfolgreicher Reparatur oft Codes ungleich 0
        'dism-restore' { return Invoke-Native 'dism.exe' @('/Online', '/Cleanup-Image', '/RestoreHealth', '/English') 'DISM-Reparatur' }
        'dism-cleanup' { return Invoke-Native 'dism.exe' @('/Online', '/Cleanup-Image', '/StartComponentCleanup', '/English') 'Komponentenspeicher-Bereinigung' }
        'chkdsk' { return Invoke-Native 'chkdsk.exe' @("$($arg):", '/scan') "Online-Prüfung $($arg):" }
        'chkdsk-fix' { Repair-Volume -DriveLetter $arg -OfflineScanAndFix -ErrorAction Stop | Out-Null; Set-FixInfo -Reboot; return "Reparatur von $($arg): beim nächsten Neustart geplant" }
        'restore-enable' { Enable-ComputerRestore -Drive "$env:SystemDrive\" -ErrorAction Stop; Checkpoint-Computer -Description 'Youmu Compactor' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop; return 'Computerschutz an, Wiederherstellungspunkt erstellt' }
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
    Assert-RegValue $usf $kf.Key $dst "Ordner $name"
    Set-FixInfo -From $src -To $dst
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

# Wiederherstellungspunkt vor den Änderungen. Fehlschlag steht als Zeile »restore-point« in den Ergebnissen (ok = $false), damit ihn die App zeigt.
# Windows erlaubt nur einen Punkt je 24 h; dann gibt Checkpoint-Computer nur eine Warnung aus. Das ist kein Fehler, steht aber als Hinweis im Bericht.
function Save-VorherPunkt {
    $grund = $null
    if (-not $script:IsAdmin) { $grund = 'Ohne Administratorrechte lässt sich kein Wiederherstellungspunkt erstellen' }
    else {
        try {
            Checkpoint-Computer -Description 'Youmu Compactor vor Änderungen' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop -WarningVariable warnung
            if ($warnung) {
                Write-PcLog "Kein neuer Wiederherstellungspunkt: $("$warnung".Trim())"
                $Sync.FixResults['restore-point'] = [ordered]@{ ok = $true; msg = ''; note = 'Windows hat keinen neuen Wiederherstellungspunkt angelegt, meist weil es in den letzten 24 Stunden schon einen gab. Dieser gilt weiter.' }
            } else { Write-PcLog 'Wiederherstellungspunkt erstellt' }
        } catch { $grund = "Wiederherstellungspunkt nicht erstellt: $(Format-Reason $_.Exception.Message)" }
    }
    if ($grund) { Write-PcLog "Hinweis: $grund"; $Sync.FixResults['restore-point'] = [ordered]@{ ok = $false; msg = "$grund. Änderungen laufen trotzdem weiter." } }
}

function Invoke-Fixes([string[]]$Ids) {
    $Sync.State = 'fixing'; $Sync.Freed = [int64]0
    $sys = Get-SysLetter
    $before = (Get-Volume -DriveLetter $sys).SizeRemaining
    # Wiederherstellungspunkt vor allem, was etwas am System ändert; nur reine Aufräum-, Öffnen-, Defender- und DNS-Aufträge (und die Punkt-Aufträge selbst) brauchen keinen
    $sysFix = @($Ids | Where-Object { $_ -notmatch '^(clean:|open:|run:|defender-|dns-flush|restore-)' })
    if ($sysFix.Count) { Save-VorherPunkt }
    # Jede Aktion im Arbeits-Runspace mit Zeitlimit, Überspringen (skip.flag) und Leerlauf-Erkennung (siehe Invoke-StepWorker).
    # Umzüge laufen ohne Zeitlimit und ohne Leerlauf-Abbruch, weil ein abgebrochener Umzug halb kopierte Ordner hinterlassen würde.
    $worker = $null; $pending = @(); $stopp = $false
    $fixBlock = { $Sync.FixMsg = [string](Invoke-Fix $Sync.FixId) }   # Id über $Sync, nie als Text im Programm
    for ($i = 0; $i -lt $Ids.Count; $i++) {
        $id = $Ids[$i]
        $limit = switch -Regex ($id) { '^move-' { 0 } '^(sfc|dism-|winget-all|wu-install)' { 3600 } '^(uninstall|winget|defender-quickscan|chkdsk)' { 1200 } '^feature-' { 240 } default { 300 } }
        # Defender-Scan und Wiederherstellungspunkt arbeiten in Systemdiensten (keine eigene CPU/I/O) -> keine Leerlauf-Erkennung
        $idle = switch -Regex ($id) { '^(move-|defender-|restore-)' { 0 } '^(wu-install|sfc|dism-|feature-off)' { 300 } default { 180 } }
        $svc = $id -match '^(wu-install|sfc|dism-|feature-off|winget|uninstall|appx-remove)'
        $Sync.CurStep = $i; $Sync.FixExtra = @{}
        # Stopp-Marke (stop.flag): zwischen den Schritten prüfen; der laufende Schritt wird nie abgebrochen, die übrigen starten nicht mehr
        if (-not $stopp -and (Test-StoppMarke)) { $stopp = $true; Write-PcLog 'Stopp angefordert – die übrigen Schritte werden nicht ausgeführt' }
        Send-EngineLine "@S|$i|$limit|$(Get-FixExpectMs $id)"; $sw = [Diagnostics.Stopwatch]::StartNew(); $st = 'ok'; $msg = ''; $err = ''
        if (-not $worker -and -not $stopp) { try { $worker = New-StepWorker } catch { Write-PcLog "Arbeits-Runspace: $($_.Exception.Message)" } }
        if ($stopp) { $st = 'skip'; $err = 'Abgebrochen – Schritt nicht gestartet' }
        elseif ($worker) {
            $Sync.FixMsg = $null; $Sync.FixId = $id
            $r = Invoke-StepWorker $worker $fixBlock $(if ($limit) { $limit } else { 86400 }) -Index $i -IdleSec $idle -Servicing:$svc
            if ($r.Skipped) { $st = 'skip'; $worker = $null; $err = Get-SkipReason $r }
            elseif ($r.TimedOut) { $st = 'err'; $worker = $null; $err = "Nach $limit s abgebrochen – Windows hat nicht geantwortet" }
            elseif ($r.Error) { $st = 'err'; $err = ($r.Error -split "`n")[0] }
            else { $msg = "$($Sync.FixMsg)" }
        } else {
            try { $msg = [string](Invoke-Fix $id) } catch { $st = 'err'; $err = $_.Exception.Message }
        }
        $x = $Sync.FixExtra; if ($null -eq $x) { $x = @{} }
        if ($st -eq 'ok' -and $x.reboot) { $st = 'reboot' }
        $res = [ordered]@{ ok = ($st -in 'ok', 'reboot'); msg = $(if ($st -in 'ok', 'reboot') { $msg } else { $err }) }
        if ($x.reboot) { $res.reboot = $true }
        if ($x.url -and $st -eq 'err') { $res.url = $x.url }
        if ($x.from) { $res.from = $x.from }
        if ($x.to) { $res.to = $x.to }
        if ($x.packages) { $res.packages = @($x.packages) }
        if ($st -eq 'skip') { $res.skipped = $true }
        if ($stopp) { $res.stopped = $true }   # wegen des Stopps nie gestartet, nicht bloß übersprungen
        $Sync.FixResults[$id] = $res
        if ($st -eq 'reboot') { $pending += $id }
        if ($res.ok) { Write-PcLog "OK  $msg" } elseif ($st -eq 'skip') { Write-PcLog "ÜBERSPRUNGEN  $id – $err" } else { Write-PcLog "FEHLER  $id – $err" }
        $why = switch ($st) { 'reboot' { 'Wirkt nach Neustart' } 'ok' { '' } default { $err } }
        Send-EngineLine ("@E|{0}|{1}|{2}|{3}" -f $i, [int]$sw.Elapsed.TotalMilliseconds, $st, (Format-Reason $why))
    }
    $Sync.CurStep = -1
    if ($pending.Count) { try { Add-PendingReboot $pending } catch { Write-PcLog "pending.json: $($_.Exception.Message)" } }
    if ($worker) { try { $worker.Runspace.Dispose() } catch { Write-PcLog "Arbeits-Runspace nicht freigegeben ($($_.Exception.GetType().Name))" } }
    $gain = (Get-Volume -DriveLetter $sys).SizeRemaining - $before
    Write-PcLog ("Fertig. {0}: hat jetzt {1} mehr frei." -f $sys, (Format-Bytes ([math]::Max(0, $gain))))
    New-Item -ItemType Directory (Join-Path $Sync.Root "reports") -Force | Out-Null
    Add-Content -LiteralPath (Join-Path $Sync.Root "reports\aktionen.log") -Value ($Sync.Log | Select-Object -Last ($Ids.Count + 3)) -Encoding UTF8 -ErrorAction SilentlyContinue
    Set-ScanProgress 100 'Fertig'
    $Sync.State = 'fixed'
}

# Windows-/Treiber-Updates suchen, laden, installieren – still, in eigenem Thread mit hartem Zeitlimit
# (Treiber 20 Min, sonst 55 Min; das Limit der Aktionsschleife liegt mit 60 Min darüber, damit hier eine klare Meldung entsteht).
# Einzeln laden und installieren, damit die App »Lade 3 von 7« / »Installiere 3 von 7« zeigen kann (@P) und ein
# fehlerhaftes Update die anderen nicht mitreißt.
function Install-WindowsUpdates([string]$What) {
    $crit = if ($What -eq 'drivers') { "IsInstalled=0 and IsHidden=0 and Type='Driver'" } else { "IsInstalled=0 and IsHidden=0 and Type='Software'" }
    $minutes = if ($What -eq 'drivers') { 20 } else { 55 }
    $kind = if ($What -eq 'drivers') { 'Treiber-Update' } else { 'Update' }
    $ps = [PowerShell]::Create()
    [void]$ps.AddScript({
            param($Crit, $Emit, $Kind, $Idx)
            function L([string]$m) { if ($Emit) { [Console]::Out.WriteLine(('@L|{0:HH:mm:ss}  {1}' -f (Get-Date), $m)); [Console]::Out.Flush() } }
            function P([string]$m) { if ($Emit -and $Idx -ge 0) { $t = ($m -replace '\|', '/'); if ($t.Length -gt 120) { $t = $t.Substring(0, 117) + '…' }; [Console]::Out.WriteLine("@P|$Idx|$t"); [Console]::Out.Flush() } }
            $res = @{ Ok = @(); Failed = @(); Reboot = $false; Skipped = 0; Total = 0; Error = $null }
            try {
                $s = New-Object -ComObject Microsoft.Update.Session
                $s.ClientApplicationID = 'Youmu Compactor'
                L "Suche $($Kind)s …"; P "Windows Update sucht nach $($Kind)s (dauert oft 2–10 min) …"
                $sr = $s.CreateUpdateSearcher().Search($Crit)
                $todo = @()
                foreach ($u in $sr.Updates) { if ($u.EulaAccepted) { $todo += $u } else { $res.Skipped++ } }
                $n = $todo.Count; $res.Total = $n
                if (-not $n) { return $res }
                $k = 0; $ready = @()
                foreach ($u in $todo) {
                    $k++; P "Windows Update lädt $k von ${n}: $($u.Title)"
                    try {
                        if (-not $u.IsDownloaded) { $c = New-Object -ComObject Microsoft.Update.UpdateColl; [void]$c.Add($u); $dl = $s.CreateUpdateDownloader(); $dl.Updates = $c; [void]$dl.Download() }
                        if ($u.IsDownloaded) { $ready += $u } else { $res.Failed += "$($u.Title) (Download fehlgeschlagen)" }
                    } catch { $res.Failed += "$($u.Title) (Download: $($_.Exception.Message))" }
                }
                $k = 0
                foreach ($u in $ready) {
                    $k++; P "Windows Update installiert $k von $($ready.Count): $($u.Title)"; L "Installiere $($u.Title) …"
                    try {
                        $c = New-Object -ComObject Microsoft.Update.UpdateColl; [void]$c.Add($u)
                        $in = $s.CreateUpdateInstaller(); $in.Updates = $c; $in.ForceQuiet = $true
                        $r = $in.Install()
                        if ([int]$r.ResultCode -in 2, 3) { $res.Ok += $u.Title; if ($r.RebootRequired) { $res.Reboot = $true } }
                        else { $res.Failed += "$($u.Title) (Ergebnis $([int]$r.ResultCode), HRESULT 0x" + ([int]$r.HResult).ToString('X8') + ")" }   # kein -f: Titel können { } enthalten
                    } catch { $res.Failed += "$($u.Title) ($($_.Exception.Message))" }
                }
            } catch { $res.Error = $_.Exception.Message }
            $res
        }).AddArgument($crit).AddArgument([bool]$Sync.Emit).AddArgument($kind).AddArgument([int]$(if ($null -ne $Sync.CurStep) { $Sync.CurStep } else { -1 }))
    $h = $ps.BeginInvoke()
    if (-not $h.AsyncWaitHandle.WaitOne($minutes * 60000)) {
        try { [void]$ps.BeginStop($null, $null) } catch { Write-PcLog "Update-Suche nicht gestoppt ($($_.Exception.GetType().Name))" }
        throw "Windows Update ist nach $minutes Minuten nicht fertig geworden. Eine angefangene Installation läuft ggf. im Hintergrund weiter – später unter Einstellungen → Windows Update nachsehen."
    }
    $res = @($ps.EndInvoke($h)) | Where-Object { $_ -is [hashtable] } | Select-Object -Last 1
    $ps.Dispose()
    if (-not $res) { throw 'Windows Update hat kein Ergebnis geliefert' }
    if ($res.Error) { throw "Windows Update: $($res.Error)" }
    $lic = if ($res.Skipped) { " ($($res.Skipped) brauchen eine Lizenzbestätigung – bitte über Einstellungen → Windows Update installieren)" } else { '' }
    if (-not $res.Total) { return "Keine installierbaren $($kind)s gefunden$lic" }
    if ($res.Reboot) { Set-FixInfo -Reboot }
    $okTxt = "$(@($res.Ok).Count) von $($res.Total) $($kind)s installiert" + $(if ($res.Reboot) { ' – NEUSTART nötig' } else { '' })
    if (@($res.Failed).Count) { throw ("$okTxt. Fehlgeschlagen: " + (@($res.Failed | Select-Object -First 3) -join '; ') + $lic) }
    "$okTxt$lic" + $(if (@($res.Ok).Count) { ': ' + ((@($res.Ok) | Select-Object -First 5) -join '; ') } else { '' })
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
    if ($isDir -and -not ((Test-LoeschPfadErlaubt $src) -and (Test-LoeschPfadErlaubt $dst))) { throw "Unsicherer Pfad – nichts geändert: $src" }   # beide werden später mit rd gelöscht
    $a = if ($isDir) { Get-DirStats $src } else { [pscustomobject]@{ Bytes = [int64]$it.Length; Files = 1 } }
    if ((Get-Volume -DriveLetter $destDir.Substring(0, 1)).SizeRemaining -lt $a.Bytes + 5GB) { throw "Zu wenig Platz auf $($destDir.Substring(0, 2))" }
    New-Item -ItemType Directory -Path $destDir -Force | Out-Null
    Write-PcLog "Kopiere $src → $dst ($(Format-Bytes $a.Bytes)) …"
    if ($isDir) { $null = robocopy $src $dst /E /COPY:DAT /DCOPY:DAT /R:1 /W:1 /XJ /MT:8 /NFL /NDL /NJH /NJS /NP }
    else { $null = robocopy (Split-Path $src) $destDir $it.Name /COPY:DAT /R:1 /W:1 /NFL /NDL /NJH /NJS /NP }
    $rc = $LASTEXITCODE
    $ok = $rc -lt 8 -and $(if ($isDir) { $b = Get-DirStats $dst; $b.Files -ge $a.Files -and $b.Bytes -ge $a.Bytes } else { (Test-Path -LiteralPath $dst) -and (Get-Item -LiteralPath $dst -Force).Length -eq $it.Length })
    if (-not $ok) {
        if ($isDir) { Remove-OrdnerBaum $dst } else { Remove-Item -LiteralPath $dst -Force -ErrorAction SilentlyContinue }
        throw "Kopieren fehlgeschlagen (robocopy $rc) – Original unverändert"
    }
    if ($isDir) { Remove-OrdnerBaum $src } else { Remove-Item -LiteralPath $src -Force -ErrorAction SilentlyContinue }
    if (Test-Path -LiteralPath $src) { throw "Kopie liegt in $dst, aber das Original wird gerade benutzt und konnte nicht (ganz) entfernt werden – Programm schließen und den Rest in $src von Hand löschen" }
    # Verknüpfung nur, wenn das Element auf dem Desktop lag – dort sucht man es sichtbar. Sonst keine.
    $fromDir = Split-Path $src -Parent
    $desks = @((Get-KnownFolders | Where-Object Name -eq 'Desktop').Path, [Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('CommonDesktopDirectory')) | Where-Object { $_ } | ForEach-Object { $_.TrimEnd('\') }
    $onDesk = [bool]@($desks | Where-Object { $fromDir -ieq $_ }).Count
    $lnkTxt = 'Keine Verknüpfung nötig.'
    if ($onDesk) {
        try { $lnk = (New-Object -ComObject WScript.Shell).CreateShortcut("$src.lnk"); $lnk.TargetPath = $dst; $lnk.Save(); $lnkTxt = 'Verknüpfung auf dem Desktop, damit du es dort weiter findest.' }
        catch { $lnkTxt = 'Verknüpfung auf dem Desktop ließ sich nicht anlegen.' }
    }
    $Sync.Freed += $a.Bytes
    Add-Undo @{ kind = 'moved'; label = "»$($it.Name)« nach $destDir verschoben"; path = $src; name = $dst; lnk = [bool]$onDesk }
    Set-FixInfo -From $src -To $dst
    "»$($it.Name)« von $fromDir nach $destDir verschoben ($(Format-Bytes $a.Bytes)). $lnkTxt"
}

function Undo-DataMove([string]$Orig, [string]$Now) {
    if (-not (Test-Path -LiteralPath $Now)) { throw "Nicht mehr gefunden: $Now" }
    if (Test-Path -LiteralPath $Orig) { throw "Am alten Ort liegt schon wieder etwas: $Orig" }
    $it = Get-Item -LiteralPath $Now -Force
    if ($it.PSIsContainer -and -not (Test-LoeschPfadErlaubt $Now)) { throw "Unsicherer Pfad – nichts geändert: $Now" }
    $a = if ($it.PSIsContainer) { Get-DirStats $Now } else { [pscustomobject]@{ Bytes = [int64]$it.Length; Files = 1 } }
    if ((Get-Volume -DriveLetter $Orig.Substring(0, 1)).SizeRemaining -lt $a.Bytes + 2GB) { throw "Zu wenig Platz auf $($Orig.Substring(0, 2))" }
    if ($it.PSIsContainer) { $null = robocopy $Now $Orig /E /COPY:DAT /DCOPY:DAT /R:1 /W:1 /XJ /MT:8 /NFL /NDL /NJH /NJS /NP }
    else { $null = robocopy (Split-Path $Now) (Split-Path $Orig) $it.Name /COPY:DAT /R:1 /W:1 /NFL /NDL /NJH /NJS /NP }
    if ($LASTEXITCODE -ge 8) { throw "Zurückkopieren fehlgeschlagen (robocopy $LASTEXITCODE) – Daten liegen weiter in $Now" }
    if (-not (Test-Path -LiteralPath $Orig)) { throw "Zurückkopieren unvollständig – Daten liegen weiter in $Now" }
    # Verknüpfung vom Umzug (nur bei Desktop-Umzügen vorhanden) erst nach erfolgreicher Kopie entfernen; fehlt sie, ist das kein Fehler
    $l = "$Orig.lnk"
    if (Test-Path -LiteralPath $l) {
        try { $t = (New-Object -ComObject WScript.Shell).CreateShortcut($l).TargetPath } catch { $t = $null }
        if (-not $t -or $t -ieq $Now) { Remove-Item -LiteralPath $l -Force -ErrorAction SilentlyContinue }
    }
    if ($it.PSIsContainer) { Remove-OrdnerBaum $Now } else { Remove-Item -LiteralPath $Now -Force -ErrorAction SilentlyContinue }
    Set-UndoRest $Now
}

# Nach dem Zurückholen: blieb am Zwischenort etwas liegen (Datei gesperrt), bekommt der Nutzer einen Hinweis. Die Daten sind da schon vollständig zurück.
function Set-UndoRest([string]$Pfad) {
    if (Test-Path -LiteralPath $Pfad) { $Sync.UndoHinweis = "Zurückgeholt, aber in $Pfad liegen noch gesperrte Reste. Programm schließen und den Ordner von Hand löschen." }
}

# Spiel ohne Rückfragen deinstallieren (Steam/Epic öffnen bei ihrer eigenen Deinstallation Dialoge).
# Launcher wird sauber beendet, dann Launcher-Eintrag + Spielordner entfernt. Spielordner sind zu groß für den Papierkorb.
function Remove-Game([string]$Arg) {
    $launcher, $appId, $path = $Arg -split '\|', 3
    $path = "$path".TrimEnd('\')
    $leaf = Split-Path $path -Leaf
    if (Test-SpielPfadUnsicher $path) { throw "Unsicherer Pfad – nichts gelöscht: $path" }
    if (-not (Test-Path -LiteralPath $path)) { throw "Spielordner nicht gefunden: $path" }
    if (-not (Test-LoeschPfadErlaubt $path)) { throw "Unsicherer Pfad – nichts geändert: $path" }
    # Ist der Ordner eine Verknüpfung (vom Tool verschoben), wird deren Ziel gelöscht: es muss dieselben Prüfungen bestehen, bevor etwas angefasst wird
    $istLink = [bool]((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)
    $tgt = if ($istLink) { "$(@((Get-Item -LiteralPath $path -Force).Target)[0])".TrimEnd('\') } else { '' }
    if ($tgt -and ((Test-SpielPfadUnsicher $tgt) -or -not (Test-LoeschPfadErlaubt $tgt))) { throw "Unsicherer Pfad – nichts geändert: $tgt" }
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
            foreach ($sub in 'downloading', 'shadercache', 'temp') { $d = Join-Path $lib "steamapps\$sub\$appId"; if (Test-Path -LiteralPath $d) { Remove-OrdnerBaum $d } }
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
    if ($istLink) {   # Ziel löschen, dann die Verknüpfung
        if ($tgt -and (Test-Path -LiteralPath $tgt)) { Remove-OrdnerBaum $tgt }
        try { [IO.Directory]::Delete($path) } catch { Write-PcLog "Verknüpfung nicht entfernt ($($_.Exception.GetType().Name))" }   # entfernt nur die Verknüpfung
    } else { Remove-OrdnerBaum $path }
    if (Test-Path -LiteralPath $path) {
        $rest = (Get-DirStats $path).Bytes; $Sync.Freed += [math]::Max(0, $b - $rest)
        throw "»$leaf« vom Launcher entfernt, aber $(Format-Bytes $rest) im Spielordner sind gesperrt – Programm/PC neu starten und $path von Hand löschen"
    }
    if ($launcher -eq 'Steam' -and (Test-Path -LiteralPath (Join-Path $lib "steamapps\appmanifest_$appId.acf"))) { throw "»$leaf«: Spielordner gelöscht, aber Steam-Eintrag ließ sich nicht entfernen – in Steam »Deinstallieren« wählen" }
    $Sync.Freed += $b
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
    if (-not ((Test-LoeschPfadErlaubt $dst) -and (Test-LoeschPfadErlaubt "$src.pcopt-alt"))) { throw "Unsicherer Pfad – nichts geändert: $src" }   # beide werden später mit rd gelöscht
    if ((Test-Path -LiteralPath $dst) -and @(Get-ChildItem -LiteralPath $dst -Force).Count) { throw "Ziel ist nicht leer: $dst" }
    $a = Get-DirStats $src
    if ((Get-Volume -DriveLetter $root.Substring(0, 1)).SizeRemaining -lt $a.Bytes + 10GB) { throw "Zu wenig Platz auf $($root.Substring(0, 2))" }
    Write-PcLog "Kopiere $src → $dst ($(Format-Bytes $a.Bytes)) …"
    $null = robocopy $src $dst /E /COPY:DAT /DCOPY:DAT /R:1 /W:1 /XJ /MT:8 /NFL /NDL /NJH /NJS /NP
    if ($LASTEXITCODE -ge 8) { Remove-OrdnerBaum $dst; throw "Kopieren fehlgeschlagen (robocopy $LASTEXITCODE) – Original unverändert" }
    $b = Get-DirStats $dst
    if ($b.Files -lt $a.Files -or $b.Bytes -lt $a.Bytes) { Remove-OrdnerBaum $dst; throw "Kopie unvollständig ($($b.Files)/$($a.Files) Dateien) – Original unverändert" }
    $old = "$src.pcopt-alt"
    try { Rename-Item -LiteralPath $src -NewName (Split-Path $old -Leaf) -ErrorAction Stop }
    catch { Remove-OrdnerBaum $dst; throw 'Ordner wird gerade benutzt (Launcher/Update?) – Original unverändert' }
    try { New-Item -ItemType Junction -Path $src -Target $dst -ErrorAction Stop | Out-Null }
    catch { Rename-Item -LiteralPath $old -NewName (Split-Path $src -Leaf); throw "Verknüpfung nicht möglich: $($_.Exception.Message)" }
    Remove-OrdnerBaum $old
    $Sync.Freed += $a.Bytes
    Add-Undo @{ kind = 'junction'; label = "»$(Split-Path $src -Leaf)« nach $root verschoben"; path = $src; name = $dst }
    Set-FixInfo -From $src -To $dst
    "»$(Split-Path $src -Leaf)« liegt jetzt in $dst ($(Format-Bytes $a.Bytes)), startet wie gewohnt"
}

function Undo-GameMove([string]$Link, [string]$Target) {
    if (-not (Test-LoeschPfadErlaubt $Target)) { throw "Unsicherer Pfad – nichts geändert: $Target" }   # wird später mit rd gelöscht
    $it = Get-Item -LiteralPath $Link -Force -ErrorAction Stop
    if (-not ($it.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Am alten Ort liegt keine Verknüpfung mehr' }
    $a = Get-DirStats $Target
    if ((Get-Volume -DriveLetter $Link.Substring(0, 1)).SizeRemaining -lt $a.Bytes + 5GB) { throw "Zu wenig Platz auf $($Link.Substring(0, 2))" }
    # Erst neben die Verknüpfung kopieren und prüfen; bei Fehler bleibt die Verknüpfung und die Teilkopie verschwindet
    $kopie = "$Link.zurueck"
    if (-not (Test-LoeschPfadErlaubt $kopie)) { throw "Unsicherer Pfad – nichts geändert: $kopie" }
    if (Test-Path -LiteralPath $kopie) { throw "Am alten Ort liegt schon »$(Split-Path $kopie -Leaf)« – bitte prüfen und entfernen, nichts geändert" }
    $null = robocopy $Target $kopie /E /COPY:DAT /DCOPY:DAT /R:1 /W:1 /XJ /MT:8 /NFL /NDL /NJH /NJS /NP
    $rc = $LASTEXITCODE
    $b = if (Test-Path -LiteralPath $kopie) { Get-DirStats $kopie } else { [pscustomobject]@{ Files = 0; Bytes = [int64]0 } }
    if ($rc -ge 8 -or $b.Files -lt $a.Files -or $b.Bytes -lt $a.Bytes) {
        if (Test-Path -LiteralPath $kopie) { Remove-OrdnerBaum $kopie }
        throw "Zurückkopieren fehlgeschlagen (robocopy $rc) – Verknüpfung und Daten in $Target unverändert"
    }
    try { [IO.Directory]::Delete($Link) }   # entfernt nur die Verknüpfung
    catch { Remove-OrdnerBaum $kopie; throw "Verknüpfung ließ sich nicht entfernen – nichts geändert, Daten unverändert in $Target" }
    try { Rename-Item -LiteralPath $kopie -NewName (Split-Path $Link -Leaf) -ErrorAction Stop }
    catch {
        Write-PcLog "Umbenennen der Kopie fehlgeschlagen ($($_.Exception.GetType().Name))"
        try { New-Item -ItemType Junction -Path $Link -Target $Target -ErrorAction Stop | Out-Null }
        catch { throw "Umbenennen fehlgeschlagen und Verknüpfung nicht wiederhergestellt – Daten liegen in $Target und $kopie" }
        Remove-OrdnerBaum $kopie
        throw "Ordner ließ sich nicht an den alten Ort setzen – Verknüpfung bleibt, Daten unverändert in $Target"
    }
    Remove-OrdnerBaum $Target
    Set-UndoRest $Target
}