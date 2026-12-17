# Windows entschlacken: Telemetrie, KI-/Werbe-Funktionen, unnötige Dienste, Aufgaben und Komponenten.
# Alles wird über Add-Undo / Set-RegTracked protokolliert und ist im Tab »Rückgängig« zurücksetzbar.

$script:Tweaks += @(
    @{ id = 'copilot'; grp = 'debloat'; sev = 'low'; path = 'HKCU:\Software\Policies\Microsoft\Windows\WindowsCopilot'; name = 'TurnOffWindowsCopilot'; good = 1; missing = 'bad'; bad = 'Copilot ist aktiv'; ok = 'Copilot ist aus'; label = 'Copilot abschalten'; why = 'KI-Assistent, der im Hintergrund mitläuft.' }
    @{ id = 'recall'; grp = 'debloat'; sev = 'low'; path = 'HKCU:\Software\Policies\Microsoft\Windows\WindowsAI'; name = 'DisableAIDataAnalysis'; good = 1; missing = 'bad'; bad = 'Recall (Bildschirm-Aufzeichnung per KI) nicht gesperrt'; ok = 'Recall ist gesperrt'; label = 'Recall sperren'; why = 'Recall macht laufend Bildschirmfotos und wertet sie aus.' }
    # Widgets: Prüfung und Fix betreffen den Taskleisten-Schalter TaskbarDa (HKCU). Die Richtlinie Dsh\AllowNewsAndInterests
    # wird von aktuellem Windows 11 wieder gelöscht (gemessen: Wert nach 1 h weg) – sie zählt nur noch als Zusatz (siehe Disable-Widgets).
    @{ id = 'widgets'; grp = 'debloat'; sev = 'low'; path = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced'; name = 'TaskbarDa'; good = 0; missing = 'bad'; explorer = $true; onlyIf = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Dsh' 'AllowNewsAndInterests') -ne 0 }; bad = 'Widgets (News-Feed) sind aktiv'; ok = 'Widgets sind aus'; label = 'Widgets abschalten'; why = 'News- und Wetter-Feed, der ständig im Hintergrund lädt.' }
    @{ id = 'consumer'; grp = 'debloat'; sev = 'low'; admin = $true; path = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\CloudContent'; name = 'DisableWindowsConsumerFeatures'; good = 1; missing = 'bad'; bad = 'Windows installiert ungefragt Werbe-Apps'; ok = 'Keine automatischen Werbe-Apps'; label = 'Automatische Werbe-Apps verhindern'; why = 'Verhindert, dass Windows Spiele und Apps (Candy Crush, TikTok …) von selbst nachinstalliert.' }
    @{ id = 'start-recs'; grp = 'debloat'; sev = 'low'; path = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced'; name = 'Start_IrisRecommendations'; good = 0; missing = 'bad'; explorer = $true; bad = 'Startmenü zeigt »Empfehlungen«'; ok = 'Keine Startmenü-Empfehlungen'; label = 'Startmenü-Empfehlungen abschalten'; why = 'Werbung und Vorschläge im Startmenü.' }
    @{ id = 'edge-tabs'; grp = 'debloat'; sev = 'low'; admin = $true; path = 'HKLM:\SOFTWARE\Policies\Microsoft\Edge'; name = 'HubsSidebarEnabled'; good = 0; missing = 'bad'; bad = 'Edge-Seitenleiste (Copilot/Shopping) aktiv'; ok = 'Edge-Seitenleiste aus'; label = 'Edge-Seitenleiste abschalten'; why = 'Copilot- und Shopping-Leiste in Edge.' }
)

$script:BloatServices = [ordered]@{
    DiagTrack        = 'Telemetrie (sendet Nutzungsdaten an Microsoft)'
    dmwappushservice = 'Telemetrie-Weiterleitung'
    MapsBroker       = 'Offline-Karten-Updates'
    RetailDemo       = 'Vorführmodus für Läden'
    Fax              = 'Faxdienst'
    RemoteRegistry   = 'Fernzugriff auf die Registry (Sicherheitsrisiko)'
    WerSvc           = 'Fehlerberichte an Microsoft'
    WpcMonSvc        = 'Jugendschutz'
    SEMgrSvc         = 'Bezahlen per NFC'
    TrkWks           = 'Verknüpfungs-Verfolgung im Netzwerk'
    PcaSvc           = 'Kompatibilitäts-Assistent (Pop-ups bei alten Programmen)'
}

$script:BloatTasks = @(
    @('\Microsoft\Windows\Application Experience\', 'Microsoft Compatibility Appraiser', 'Telemetrie: Programm-Inventur')
    @('\Microsoft\Windows\Application Experience\', 'ProgramDataUpdater', 'Telemetrie: Programmdaten')
    @('\Microsoft\Windows\Customer Experience Improvement Program\', 'Consolidator', 'Programm zur Verbesserung der Benutzerfreundlichkeit')
    @('\Microsoft\Windows\Customer Experience Improvement Program\', 'UsbCeip', 'USB-Telemetrie')
    @('\Microsoft\Windows\Feedback\Siuf\', 'DmClient', 'Feedback-Abfragen')
    @('\Microsoft\Windows\Feedback\Siuf\', 'DmClientOnScenarioDownload', 'Feedback-Abfragen')
    @('\Microsoft\Windows\Windows Error Reporting\', 'QueueReporting', 'Fehlerberichte senden')
    @('\Microsoft\Windows\Maps\', 'MapsUpdateTask', 'Karten-Updates')
    @('\Microsoft\Windows\Maps\', 'MapsToastTask', 'Karten-Hinweise')
)

$script:BloatFeatures = [ordered]@{
    'MicrosoftWindowsPowerShellV2Root' = 'PowerShell 2.0 (veraltet, Sicherheitsrisiko)'
    'WorkFolders-Client'               = 'Arbeitsordner (Firmen-Synchronisierung)'
    'Printing-XPSServices-Features'    = 'XPS-Druck'
    'Recall'                           = 'Recall (KI-Bildschirmverlauf)'
}

function Test-Debloat {
    foreach ($n in $script:BloatServices.Keys) {
        $s = Get-Service -Name $n -ErrorAction SilentlyContinue
        if (-not $s -or $s.StartType -eq 'Disabled') { continue }
        Add-Finding windows "debloat-svc-$n" "Dienst: $($script:BloatServices[$n])" 'low' ("{0} ({1}), Start: {2}, Status: {3}" -f $s.DisplayName, $n, $s.StartType, $s.Status) 'Wird nicht gebraucht.' @(New-Fix "svc-disable:$n" "Dienst $n abschalten" -Admin)
    }
    foreach ($t in $script:BloatTasks) {
        $st = Get-ScheduledTask -TaskPath $t[0] -TaskName $t[1] -ErrorAction SilentlyContinue
        if (-not $st -or $st.State -eq 'Disabled') { continue }
        Add-Finding windows "debloat-task-$($t[1])" "Geplante Aufgabe: $($t[2])" 'low' "$($t[0])$($t[1])" 'Läuft regelmäßig im Hintergrund und wird nicht gebraucht.' @(New-Fix "task-off:$($t[0])|$($t[1])" "Aufgabe $($t[1]) abschalten" -Admin)
    }
    if ($script:IsAdmin) {
        foreach ($n in $script:BloatFeatures.Keys) {
            if ((Get-OptionalFeatureState $n) -ne 'Enabled') { continue }
            Add-Finding windows "debloat-feat-$n" "Windows-Komponente: $($script:BloatFeatures[$n])" 'low' $n 'Wird nicht gebraucht und lässt sich jederzeit wieder einschalten.' @(New-Fix "feature-off:$n" "Komponente $n entfernen" -Admin)
        }
    }
}

# Zustand einer Windows-Komponente ohne DISM (Get-WindowsOptionalFeature kann minutenlang auf die Wartung warten):
# erst Registry (sofort), sonst WMI mit Zeitlimit. Unbekannt -> $null (dann kein Fund).
function Get-OptionalFeatureState([string]$Name) {
    $k = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\Notifications\OptionalFeatures\$Name"
    $sel = (Get-ItemProperty -LiteralPath $k -Name Selection -ErrorAction SilentlyContinue).Selection
    if ($null -ne $sel) { return $(if ([int]$sel -eq 1) { 'Enabled' } else { 'Disabled' }) }
    try {
        $f = Get-CimInstance Win32_OptionalFeature -Filter "Name='$Name'" -OperationTimeoutSec 15 -ErrorAction Stop
        if ($f) { return $(if ($f.InstallState -eq 1) { 'Enabled' } else { 'Disabled' }) }
    } catch {}
    $null
}

function Disable-BloatService([string]$Name) {
    $s = Get-Service -Name $Name -ErrorAction Stop
    $old = "$($s.StartType)"
    Stop-Service -Name $Name -Force -ErrorAction SilentlyContinue
    Set-Service -Name $Name -StartupType Disabled -ErrorAction Stop
    Add-Undo @{ kind = 'service'; label = "Dienst $($s.DisplayName) abgeschaltet"; name = $Name; old = $old }
    "Dienst $($s.DisplayName) abgeschaltet"
}

function Disable-BloatTask([string]$Arg) {
    $p, $n = $Arg -split '\|', 2
    Disable-ScheduledTask -TaskPath $p -TaskName $n -ErrorAction Stop | Out-Null
    Add-Undo @{ kind = 'task'; label = "Aufgabe $n abgeschaltet"; path = $p; name = $n }
    "Aufgabe $n abgeschaltet"
}

function Disable-BloatFeature([string]$Name) {
    # dism.exe mit Zeitlimit statt Disable-WindowsOptionalFeature (das kann unbegrenzt auf die Windows-Wartung warten)
    # Installiert Windows gerade selbst Updates (TiWorker) oder wartet auf einen Neustart, würde DISM nur warten → gleich sagen
    if (Test-ServicingBusy) { throw 'Übersprungen: Windows installiert gerade Updates oder wartet auf einen Neustart. Nach dem nächsten Neustart erneut ausführen.' }
    $o = Invoke-NativeTimeout 'dism.exe' "/Online /Disable-Feature /FeatureName:$Name /NoRestart /English" 180
    if ($null -eq $o) { throw 'Windows hat nach 3 Minuten nicht geantwortet – abgebrochen. Nach einem Neustart erneut versuchen.' }
    if ($o -notmatch '(?i)completed successfully|restart') { throw (($o -split "`n" | Where-Object { $_ -match '(?i)error' } | Select-Object -First 1) + '').Trim() }
    Add-Undo @{ kind = 'feature'; label = "Komponente $Name entfernt"; name = $Name }
    if ($o -match '(?i)restart') { Set-FixInfo -Reboot; return "Komponente $Name entfernt – wirkt nach Neustart" }
    "Komponente $Name entfernt"
}

# Widgets aus: Taskleisten-Schalter TaskbarDa (das liest auch die Prüfung). Sperrt Windows den Schalter für Programme
# (Schutztreiber UCPD), als Admin zusätzlich die Richtlinie setzen; sonst klar sagen, wo man es von Hand ausschaltet.
function Disable-Widgets {
    $adv = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced'
    $pol = 'HKLM:\SOFTWARE\Policies\Microsoft\Dsh'
    $ErrorActionPreference = 'Stop'
    $err = $null
    try { Set-RegTracked $adv 'TaskbarDa' 0 'DWord' 'Widgets abschalten' } catch { $err = $_.Exception.Message }
    if ($script:IsAdmin) { try { Set-RegTracked $pol 'AllowNewsAndInterests' 0 'DWord' 'Widgets abschalten (Richtlinie)' } catch {} }
    if ((Get-RegValue $adv 'TaskbarDa') -eq 0) {
        Stop-Process -Name explorer -Force -ErrorAction SilentlyContinue; Start-Sleep 2
        if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer.exe }
        return 'Widgets abgeschaltet'
    }
    if ((Get-RegValue $pol 'AllowNewsAndInterests') -eq 0) { return 'Widgets per Richtlinie abgeschaltet (Windows kann die Richtlinie später zurücksetzen – dann unter Einstellungen → Personalisierung → Taskleiste ausschalten)' }
    throw ('Windows sperrt den Widgets-Schalter für Programme – bitte unter Einstellungen → Personalisierung → Taskleiste »Widgets« ausschalten' + $(if ($err) { " ($(Format-Reason $err))" }))
}

# ---------------------------------------------------------------- Stilles Deinstallieren
$script:UninstallRoots = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall', 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall'

# Uninstall-Eintrag live aus der Registry (data.json enthält nur einen Auszug)
function Get-UninstallEntry([string]$Key) {
    foreach ($r in $script:UninstallRoots) {
        $p = "$r\$Key"
        if (-not (Test-Path -LiteralPath $p)) { continue }
        $o = Get-ItemProperty -LiteralPath $p -ErrorAction SilentlyContinue
        return [pscustomobject]@{ RegPath = $p; Key = $Key; DisplayName = "$($o.DisplayName)"; DisplayVersion = "$($o.DisplayVersion)"; UninstallString = "$($o.UninstallString)"; QuietUninstallString = "$($o.QuietUninstallString)"; InstallLocation = "$($o.InstallLocation)"; DisplayIcon = "$($o.DisplayIcon)"; Bundle = [bool]($o.BundleCachePath -or $o.BundleUpgradeCode) }
    }
    $null
}

function Test-UninstallEntry([string]$Key) { foreach ($r in $script:UninstallRoots) { if (Test-Path -LiteralPath "$r\$Key") { return $true } }; $false }

# "C:\Pfad mit Leerzeichen\x.exe" /a  bzw.  C:\Pfad\x.exe /a  ->  @(Datei, Argumente)
function Split-CommandLine([string]$Cmd) {
    $c = [Environment]::ExpandEnvironmentVariables("$Cmd").Trim()
    if ($c -match '^"([^"]+)"\s*(.*)$') { return @($matches[1], $matches[2].Trim()) }
    if ($c -match '^(.+?\.exe)(\s+.*)?$') { return @($matches[1], "$($matches[2])".Trim()) }
    if ($c -match '^(\S+)\s*(.*)$') { return @($matches[1], $matches[2].Trim()) }
    @($null, '')
}

# Installer-Typ aus Befehl, Registry und Kennzeichen in der exe (Nullsoft / Inno Setup)
function Get-InstallerKind([string]$File, [string]$ArgLine, $Entry) {
    $leaf = [IO.Path]::GetFileName("$File")
    if ($leaf -match '(?i)^msiexec(\.exe)?$') { return 'msi' }
    if ($Entry.Key -like '*_is1' -or $leaf -match '(?i)^unins\d{3}\.exe$') { return 'inno' }
    if ($Entry.Bundle) { return 'burn' }
    if ($leaf -match '(?i)^update\.exe$' -and $ArgLine -match '--uninstall') { return 'squirrel' }
    if ($leaf -match '(?i)^setup\.exe$' -and $ArgLine -match '--uninstall') { return 'chromium' }          # Chrome, Edge, Brave …
    if ($leaf -match '(?i)^OneDriveSetup\.exe$' -and $ArgLine -match '/uninstall') { return 'silent' }    # läuft ohne Dialog
    if ("$File $ArgLine" -match '(?i)InstallShield Installation Information|-runfromtemp|\\isscript') { return 'installshield' }
    if ($File -and (Test-Path -LiteralPath $File)) {
        try {
            $fs = [IO.File]::OpenRead($File)
            try { $buf = New-Object byte[] ([math]::Min($fs.Length, 6MB)); $n = $fs.Read($buf, 0, $buf.Length) } finally { $fs.Dispose() }
            $txt = [Text.Encoding]::GetEncoding(28591).GetString($buf, 0, $n)
            if ($txt.Contains('Nullsoft')) { return 'nsis' }
            if ($txt.Contains('Inno Setup')) { return 'inno' }
            if ($txt.Contains('InstallShield')) { return 'installshield' }
        } catch {}
    }
    'unknown'
}

# Wartet auf den Deinstaller und seine Kindprozesse (NSIS/Inno kopieren sich nach %TEMP% und laufen dort weiter).
# Ende, sobald der Uninstall-Eintrag weg ist und keine Kindprozesse mehr laufen, spätestens nach $MaxSec bzw. 2 min nach dem Hauptprozess.
function Wait-Uninstaller($Proc, [string]$Key, [string]$Name, [int]$MaxSec = 900) {
    $t0 = Get-Date; $sw = [Diagnostics.Stopwatch]::StartNew(); $nextNote = 15
    while (-not $Proc.WaitForExit(1000)) {
        if ($sw.Elapsed.TotalSeconds -ge $MaxSec) { & taskkill.exe /T /F /PID $Proc.Id 2>$null | Out-Null; return @{ Code = $null; TimedOut = $true } }
        if ($sw.Elapsed.TotalSeconds -ge $nextNote) { $nextNote += 15; Send-StepNote ("Deinstalliere {0} … {1} s" -f $Name, [int]$sw.Elapsed.TotalSeconds) }
    }
    $code = try { [int]$Proc.ExitCode } catch { $null }
    $known = @{ [int]$Proc.Id = $true }; $sw2 = [Diagnostics.Stopwatch]::StartNew()
    while ($sw2.Elapsed.TotalSeconds -lt 120) {
        $alive = 0
        try {
            $all = @(Get-CimInstance Win32_Process -Property ProcessId, ParentProcessId, CreationDate -OperationTimeoutSec 8 -ErrorAction Stop)
            do {
                $added = $false
                foreach ($p in $all) { if (-not $known.ContainsKey([int]$p.ProcessId) -and $known.ContainsKey([int]$p.ParentProcessId) -and $p.CreationDate -ge $t0.AddSeconds(-2)) { $known[[int]$p.ProcessId] = $true; $added = $true } }
            } while ($added)
            $alive = @($all | Where-Object { $known.ContainsKey([int]$_.ProcessId) -and [int]$_.ProcessId -ne $Proc.Id }).Count
        } catch {}
        $gone = -not (Test-UninstallEntry $Key)
        if ($gone -and -not $alive) { break }
        if (-not $alive -and $sw2.Elapsed.TotalSeconds -ge 10) { break }   # nichts läuft mehr, Eintrag bleibt
        Start-Sleep 2
    }
    @{ Code = $code; TimedOut = $false }
}

function Get-UninstallCodeText([int]$Code) {
    switch ($Code) {
        0 { '' }
        1605 { 'Installer meldet: Programm ist nicht (mehr) installiert' }
        1602 { 'Deinstallation wurde abgebrochen' }
        1223 { 'Deinstallation wurde abgebrochen' }
        1618 { 'Eine andere Installation läuft gerade – später erneut versuchen' }
        1603 { 'Schwerer Fehler im Deinstaller (Code 1603)' }
        1619 { 'Installationspaket nicht gefunden (Code 1619)' }
        1620 { 'Installationspaket nicht lesbar (Code 1620)' }
        5 { 'Zugriff verweigert – Adminrechte nötig' }
        default { "Deinstaller endete mit Code $Code" }
    }
}

# Stille Deinstallation: QuietUninstallString, sonst Schalter je Installer-Typ, sonst winget. Danach Exit-Code
# auswerten und nachprüfen, ob Eintrag und Programmdatei wirklich weg sind – sonst Fehler, nie »erledigt«.
function Invoke-Uninstall([string]$Key) {
    $e = Get-UninstallEntry $Key
    $p = $Sync.Data.Programs | Where-Object { $_.PSChildName -eq $Key } | Select-Object -First 1
    $name = if ($e -and $e.DisplayName) { $e.DisplayName } elseif ($p.DisplayName) { "$($p.DisplayName)" } else { $Key }
    if (-not $e) { return "$name war bereits deinstalliert" }
    if ($Key -match '^Steam App (\d+)$') {
        if (-not $e.InstallLocation) { throw 'Steam-Spiel ohne Installationsordner – bitte über Steam deinstallieren' }
        return Remove-Game "Steam|$($matches[1])|$($e.InstallLocation)"
    }
    $file = $null; $argl = ''; $how = ''
    if ($e.QuietUninstallString) { $file, $argl = Split-CommandLine $e.QuietUninstallString; $how = 'QuietUninstallString' }
    else {
        $u = $e.UninstallString
        $f, $a = Split-CommandLine $u
        $kind = Get-InstallerKind $f $a $e
        $guid = if ($u -match '(\{[0-9A-Fa-f-]{36}\})') { $matches[1] } elseif ($Key -match '^\{[0-9A-Fa-f-]{36}\}$') { $Key } else { $null }
        switch ($kind) {
            'msi' { if ($guid) { $file = 'msiexec.exe'; $argl = "/X$guid /qn /norestart" } }
            'inno' { $file = $f; $argl = "$a /VERYSILENT /SUPPRESSMSGBOXES /NORESTART".Trim() }
            'nsis' { $file = $f; $argl = "$a /S".Trim() }
            'burn' { $file = $f; $argl = $(if ($a -match '(?i)/uninstall') { "$a /quiet /norestart" } else { "$a /uninstall /quiet /norestart" }).Trim() }
            'squirrel' { $file = $f; $argl = "$a -s".Trim() }
            'chromium' { $file = $f; $argl = $(if ($a -match '--force-uninstall') { $a } else { "$a --force-uninstall" }).Trim() }
            'silent' { $file = $f; $argl = $a }
            'installshield' { $file = $f; $argl = "$a -s".Trim() }
        }
        if (-not $file -and $guid -and $u -match '(?i)msiexec') { $file = 'msiexec.exe'; $argl = "/X$guid /qn /norestart"; $kind = 'msi' }
        $how = $kind
        if (-not $file) {
            $wg = Get-WingetPath
            if (-not $wg) { throw "Für $name ist kein stiller Deinstallationsweg bekannt – bitte unter Einstellungen → Apps deinstallieren" }
            $file = $wg; $argl = "uninstall --name `"$($name -replace '"', '')`" --exact --silent --accept-source-agreements --disable-interactivity"; $how = 'winget'
        }
    }
    if ($file -notmatch '(?i)^(msiexec(\.exe)?)$' -and $file -ne (Get-WingetPath) -and -not (Test-Path -LiteralPath $file) -and -not ((-not [IO.Path]::IsPathRooted($file)) -and (Get-Command $file -CommandType Application -ErrorAction SilentlyContinue))) { throw "Deinstallationsprogramm fehlt: $([IO.Path]::GetFileName($file)) – Eintrag ist verwaist, bitte unter Einstellungen → Apps entfernen" }
    Write-PcLog "Deinstalliere $name still ($how) …"
    Send-StepNote "Deinstalliere $name …"
    $sp = @{ FilePath = $file; PassThru = $true; WindowStyle = 'Hidden'; ErrorAction = 'Stop' }; if ($argl) { $sp.ArgumentList = $argl }
    $proc = Start-Process @sp
    $null = $proc.Handle   # sonst liefert PowerShell 5.1 keinen ExitCode
    $w = Wait-Uninstaller $proc $Key $name
    if ($w.TimedOut) { throw "${name}: Deinstaller hat nach 15 min nicht geendet – abgebrochen" }
    $code = $w.Code
    if ($how -eq 'winget' -and $null -ne $code -and $code -ne 0) { $r = Get-WingetReason $code ''; $codeTxt = $r.Reason } else { $codeTxt = if ($null -ne $code) { Get-UninstallCodeText $code } else { '' } }
    $reboot = $code -in 3010, 1641
    if (Test-UninstallEntry $Key) {
        if ($reboot) { Set-FixInfo -Reboot; return "$name wird beim nächsten Neustart fertig deinstalliert" }
        throw ("$name ist noch installiert: " + $(if ($codeTxt -and $code -notin 3010, 1641) { $codeTxt } else { 'der Deinstaller hat nichts entfernt (verlangt evtl. eine Bestätigung oder kennt keinen stillen Modus)' }) + ' – bitte unter Einstellungen → Apps deinstallieren')
    }
    # Eintrag weg: bleibt die Hauptdatei des Programms liegen, ist es nicht wirklich entfernt
    $ico = (($e.DisplayIcon -split ',')[0]).Trim('"', ' ')
    if ($ico -match '(?i)\.exe$' -and $ico -notmatch '(?i)\\windows\\|unins|uninst|setup|install' -and (Test-Path -LiteralPath $ico)) {
        Start-Sleep 5
        if (Test-Path -LiteralPath $ico) {
            if ($reboot) { Set-FixInfo -Reboot; return "$name deinstalliert – Restdateien verschwinden nach dem Neustart" }
            throw "${name}: Eintrag entfernt, aber die Programmdatei $([IO.Path]::GetFileName($ico)) ist noch da – Rest in $([IO.Path]::GetDirectoryName($ico)) prüfen"
        }
    }
    if ($reboot) { Set-FixInfo -Reboot; return "$name deinstalliert – Neustart nötig" }
    "$name deinstalliert"
}
