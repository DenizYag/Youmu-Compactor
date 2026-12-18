# Einstieg für die exe: scan = analysieren, fix = ausgewählte Aktionen umsetzen
param([ValidateSet('scan', 'fix', 'undo')][string]$Mode = 'scan', [Parameter(Mandatory)][string]$Dir)

$ErrorActionPreference = 'Continue'
$ProgressPreference = 'SilentlyContinue'
[Console]::OutputEncoding = New-Object Text.UTF8Encoding $false

$global:Sync = [hashtable]::Synchronized(@{
        State = 'idle'; Progress = 0; Step = ''
        Findings = [System.Collections.ArrayList]::new()
        Log = [System.Collections.ArrayList]::new()
        Data = @{}; System = @{}; FixResults = @{}; Report = $null; Root = $Dir; Emit = $true; Freed = [int64]0; EngineDir = $PSScriptRoot
        CurStep = -1; FixExtra = @{}; FixMsg = $null
    })

foreach ($f in 'common.ps1', 'checks.ps1', 'layout.ps1', 'settings.ps1', 'debloat.ps1', 'hwdeep.ps1', 'fixes.ps1', 'plain.ps1') { . (Join-Path $PSScriptRoot $f) }
New-Item -ItemType Directory -Path $Dir -Force | Out-Null
$utf8 = New-Object Text.UTF8Encoding $false

if ($Mode -eq 'scan') {
    Invoke-FullScan
    [IO.File]::WriteAllText((Join-Path $Dir 'report.json'), ($Sync.Report | ConvertTo-Json -Depth 8), $utf8)
    # Nur was die Aktionen später brauchen, als schlichte Werte (Export-Clixml kompletter Systemobjekte dauerte Minuten)
    $lean = [ordered]@{
        Programs      = @($Sync.Data.Programs | ForEach-Object { [ordered]@{ PSChildName = [string]$_.PSChildName; DisplayName = [string]$_.DisplayName; UninstallString = [string]$_.UninstallString; QuietUninstallString = [string]$_.QuietUninstallString } })
        Dupes         = @($Sync.Data.Dupes | ForEach-Object { [ordered]@{ Keep = [string]$_.Keep; Remove = @($_.Remove | ForEach-Object { [string]$_ }) } })
        OldInstallers = @($Sync.Data.OldInstallers | ForEach-Object { [string]$_ })
        RemoveSuggest = @($Sync.Data.RemoveSuggest | Where-Object { $_ } | ForEach-Object { [ordered]@{ Key = [string]$_.Key; Name = [string]$_.Name } })
    }
    foreach ($k in @($Sync.Data.Keys | Where-Object { $_ -like 'old-*' })) { $lean[$k] = @{ Old = [string]$Sync.Data[$k].Old; New = [string]$Sync.Data[$k].New } }
    [IO.File]::WriteAllText((Join-Path $Dir 'data.json'), (ConvertTo-Json -InputObject $lean -Depth 5 -Compress), $utf8)
    Remove-Item -LiteralPath (Join-Path $Dir 'data.xml') -ErrorAction SilentlyContinue
    Send-EngineLine '@D|scan'
    [Console]::Out.Flush(); [Environment]::Exit(0)  # hart beenden: abgebrochene Hintergrund-Threads (z. B. Update-Suche) halten den Prozess sonst offen
}

if ($Mode -eq 'undo') {
    $u = [IO.File]::ReadAllText((Join-Path $Dir 'undo-ids.json'), [Text.Encoding]::UTF8) | ConvertFrom-Json
    Invoke-Undo @($u)
    [IO.File]::WriteAllText((Join-Path $Dir 'fixresults.json'), (@{ results = $Sync.FixResults; time = (Get-Date).ToString('s') } | ConvertTo-Json -Depth 5), $utf8)
    Send-EngineLine '@D|undo'
    [Console]::Out.Flush(); [Environment]::Exit(0)  # hart beenden: abgebrochene Hintergrund-Threads (z. B. Update-Suche) halten den Prozess sonst offen
}

# fix: nur Aktionen ausführen, die der letzte Scan selbst angeboten hat
$report = [IO.File]::ReadAllText((Join-Path $Dir 'report.json'), [Text.Encoding]::UTF8) | ConvertFrom-Json
$allowed = @{}
foreach ($f in $report.findings) { foreach ($x in @($f.fixes)) { if ($x.available) { $allowed[$x.id] = $true } } }
$want = [IO.File]::ReadAllText((Join-Path $Dir 'ids.json'), [Text.Encoding]::UTF8) | ConvertFrom-Json
$ids = @($want | Where-Object { $allowed.ContainsKey($_) } | Select-Object -Unique)
$Sync.Data = @{}
try {
    $d = [IO.File]::ReadAllText((Join-Path $Dir 'data.json'), [Text.Encoding]::UTF8) | ConvertFrom-Json
    foreach ($k in 'Programs', 'Dupes', 'OldInstallers', 'RemoveSuggest') { $Sync.Data[$k] = @($d.$k | Where-Object { $_ } | ForEach-Object { $_ }) }
    foreach ($pr in @($d.PSObject.Properties | Where-Object { $_.Name -like 'old-*' })) { $Sync.Data[$pr.Name] = @{ Old = $pr.Value.Old; New = $pr.Value.New } }
} catch {
    # Ohne data.json tun Duplikate-/Installer-Aktionen nichts: lieber sichtbar melden (nur Fehlerart, kein Pfad)
    Write-PcLog "Scan-Daten (data.json) nicht lesbar ($($_.Exception.GetType().Name)) – Aktionen zu Duplikaten, Installern und Programmen können nicht ausgeführt werden. Bitte neu scannen."
}
# Vom Scan angebotene winget-Updates (Name/Version für Meldungen und Suchlinks; winget-all aktualisiert nur diese)
$wi = @{}
foreach ($f in $report.findings) {
    foreach ($x in @($f.fixes)) {
        if ("$($x.id)" -notlike 'winget:*') { continue }
        $wid = "$($x.id)".Substring(7)
        $nm = $wid; $v = ''; $av = ''
        if ("$($f.title)" -match '^Update: (.+?) (\S+) → (\S+)$') { $nm = $matches[1]; $v = $matches[2]; $av = $matches[3] }
        elseif ("$($x.label)" -match '\((\S+) → (\S+)\)') { $v = $matches[1]; $av = $matches[2] }
        if (-not $wi.ContainsKey($wid) -or $wi[$wid].Name -eq $wid) { $wi[$wid] = @{ Name = $nm; Version = $v; Available = $av } }
    }
}
$Sync.Data.WingetInfo = $wi; $Sync.Data.WingetCount = $wi.Count
if ($ids.Count) { Invoke-Fixes $ids } else { Write-PcLog 'Keine gültigen Aktionen ausgewählt.' }
[IO.File]::WriteAllText((Join-Path $Dir 'fixresults.json'), (@{ results = $Sync.FixResults; time = (Get-Date).ToString('s') } | ConvertTo-Json -Depth 5), $utf8)
Send-EngineLine '@D|fix'
[Console]::Out.Flush(); [Environment]::Exit(0)
