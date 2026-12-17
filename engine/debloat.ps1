# Windows entschlacken: Telemetrie, KI-/Werbe-Funktionen, unnötige Dienste, Aufgaben und Komponenten.
# Alles wird über Add-Undo / Set-RegTracked protokolliert und ist im Tab »Rückgängig« zurücksetzbar.

$script:Tweaks += @(
    @{ id = 'copilot'; grp = 'debloat'; sev = 'low'; path = 'HKCU:\Software\Policies\Microsoft\Windows\WindowsCopilot'; name = 'TurnOffWindowsCopilot'; good = 1; missing = 'bad'; bad = 'Copilot ist aktiv'; ok = 'Copilot ist aus'; label = 'Copilot abschalten'; why = 'KI-Assistent, der im Hintergrund mitläuft.' }
    @{ id = 'recall'; grp = 'debloat'; sev = 'low'; path = 'HKCU:\Software\Policies\Microsoft\Windows\WindowsAI'; name = 'DisableAIDataAnalysis'; good = 1; missing = 'bad'; bad = 'Recall (Bildschirm-Aufzeichnung per KI) nicht gesperrt'; ok = 'Recall ist gesperrt'; label = 'Recall sperren'; why = 'Recall macht laufend Bildschirmfotos und wertet sie aus.' }
    @{ id = 'widgets'; grp = 'debloat'; sev = 'low'; admin = $true; path = 'HKLM:\SOFTWARE\Policies\Microsoft\Dsh'; name = 'AllowNewsAndInterests'; good = 0; missing = 'bad'; bad = 'Widgets (News-Feed) sind aktiv'; ok = 'Widgets sind aus'; label = 'Widgets abschalten'; why = 'News- und Wetter-Feed, der ständig im Hintergrund lädt.' }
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
    "Komponente $Name entfernt" + $(if ($o -match '(?i)restart') { ' – wirkt nach Neustart' })
}

# Stille Deinstallation, wo der Installer es erlaubt; sonst normales Deinstallationsfenster
function Invoke-Uninstall([string]$Key) {
    $p = $Sync.Data.Programs | Where-Object { $_.PSChildName -eq $Key } | Select-Object -First 1
    if (-not $p) { throw 'Programm nicht mehr gefunden' }
    if ($Key -match '^Steam App (\d+)$') { Start-Process "steam://uninstall/$($matches[1])"; return "Steam fragt jetzt nach – dort »Deinstallieren« bestätigen" }
    $cmd = "$($p.QuietUninstallString)"; $file = $null; $argl = ''
    if (-not $cmd) {
        $u = "$($p.UninstallString)"
        if ($u -match '(?i)msiexec' -and $u -match '(\{[0-9A-F-]{36}\})') { $file = 'msiexec.exe'; $argl = "/x $($matches[1]) /qn /norestart" }
        elseif ($u -match '^\s*"([^"]+)"\s*(.*)$' -or $u -match '^\s*(\S+\.exe)\s*(.*)$') {
            $file = $matches[1]; $argl = $matches[2]
            $leaf = [IO.Path]::GetFileName($file)
            if ($leaf -match '(?i)^unins\d{3}\.exe$') { $argl = "$argl /VERYSILENT /SUPPRESSMSGBOXES /NORESTART".Trim() }          # Inno Setup
            elseif ($leaf -match '(?i)^(uninst(all)?|uninstaller)\.exe$') { $argl = "$argl /S".Trim() }                             # NSIS
        }
    } elseif ($cmd -match '^\s*"([^"]+)"\s*(.*)$' -or $cmd -match '^\s*(\S+\.exe)\s*(.*)$') { $file = $matches[1]; $argl = $matches[2] }
    if (-not $file) { throw 'Kein Deinstallationsbefehl gefunden' }
    Write-PcLog "Deinstalliere $($p.DisplayName) …"
    $proc = Start-Process -FilePath $file -ArgumentList $argl -PassThru -ErrorAction Stop
    $null = $proc.WaitForExit(600000)
    Start-Sleep 2
    $still = foreach ($k in 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall', 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall') { if (Test-Path -LiteralPath "$k\$Key") { $true } }
    if ($still) { return "$($p.DisplayName): Deinstallationsprogramm geöffnet – falls ein Fenster offen ist, dort bestätigen" }
    "$($p.DisplayName) deinstalliert"
}
