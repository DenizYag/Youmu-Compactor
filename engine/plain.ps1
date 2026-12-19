# Klartext-Schicht: macht aus jedem Fund eine einfache Aufgabe.
# kind: auto   = erledigt das Tool, vorausgewählt
#       plan   = Speicher neu ordnen, vorausgewählt
#       ask    = deine Entscheidung (nicht vorausgewählt)
#       manual = musst du selbst machen (mit Anleitung)
#       info   = nur zur Info, in der einfachen Ansicht ausgeblendet
#       kept   = von dir auf »Behalten« gesetzt

$script:AskFix = '^(uninstall|startup-off|svc-manual|move-folder|move-item|remove-oldcopy|net-reset|hibernate-off|faststart-off|sfc|dism-restore|chkdsk|mouseaccel-off|powerplan|defender-fullscan|uac-default|uac-on|dupes-recycle|installers-recycle|pagefile-auto|winget)\b'
$script:JunkApps = 'TikTok|Instagram|Facebook|Disney|Solitaire|BingNews|BingWeather|BingSearch|Clipchamp|MixedReality|FeedbackHub|GetHelp|SkypeApp|PowerAutomate|DevHome|ZuneVideo|ZuneMusic|Spotify|CandyCrush|Netflix|Xing|LinkedIn|Messenger|Prime ?Video|WhatsApp'

$script:GroupText = @{
    clean   = @('Datenmüll löschen', 'Zwischenspeicher von Browsern und Programmen, Temp-Dateien, Absturzberichte und Papierkorb. Programme legen das bei Bedarf selbst neu an.')
    privacy = @('Werbung & Datensammlung in Windows abschalten', 'Werbung im Startmenü, auf dem Sperrbildschirm und in den Einstellungen, Bing in der Startmenü-Suche. Jederzeit über »Rückgängig« zurückholbar.')
    appx    = @('Vorinstallierte Werbe-Apps entfernen', 'Apps, die Windows ungefragt mitbringt. Lassen sich im Microsoft Store jederzeit wieder installieren.')
    appx2   = @('Weitere Microsoft-Apps entfernen', 'Microsoft-Apps, die manche nutzen (Outlook, To Do, Kontakte, Remotehilfe). Nur entfernen, wenn du sie nicht brauchst.')
    debloat = @('Windows entschlacken', 'Schaltet Telemetrie, Copilot, Recall, Widgets, automatische Werbe-Apps sowie unnötige Hintergrunddienste, Aufgaben und Komponenten ab. Alles über »Rückgängig« zurückholbar.')
    winupd  = @('Windows- und Treiber-Updates installieren', 'Sicherheits- und Treiber-Updates direkt von Microsoft, still im Hintergrund.')
    updates = @('Programme aktualisieren', 'Jede Zeile zeigt deine Version → die neue Version. Aktualisiert wird still über winget; offene Programme vorher schließen. Was du nicht aktualisieren willst, einfach abhaken. Die neue Version ersetzt in der Regel die alte; Einstellungen und gespeicherte Daten (Profile, Spielstände) bleiben erhalten. Ausnahme: z. B. Java/JDK oder Python installieren daneben – die alte Version bleibt dann stehen.')
    bigmove = @('Große Einzeldateien vom Windows-Laufwerk auslagern', 'Desktop und Downloads bleiben, wo sie sind – Programme legen dort Verknüpfungen und Zwischendateien ab, und der Desktop ist deine Arbeitsfläche. Ausgelagert werden nur große, seit über 30 Tagen unveränderte Brocken (Videos, Archive, ISO-Abbilder, alte Installer). Jede Zeile zeigt »Von« und »Nach«. Nur was vom Desktop kommt, bekommt dort eine Verknüpfung – sonst ist keine nötig.')
}

# Erste Zeile bzw. erster Satz – für den Vergleich »Untertitel = Warum?«
function Get-FirstLine([string]$S) { "$(("$S" -split "`n")[0])".Trim() }
function Test-SameText([string]$A, [string]$B) {
    $n = { param($x) ("$x" -replace '[\s\.…!]+', ' ').Trim().ToLowerInvariant() }
    $a1 = & $n $A; $b1 = & $n $B
    $a1 -and $b1 -and $a1 -eq $b1
}

function Get-KeepList {
    $f = Join-Path $Sync.Root 'keep.json'
    if (-not (Test-Path $f)) { return @() }
    try { return @([IO.File]::ReadAllText($f, [Text.Encoding]::UTF8) | ConvertFrom-Json | ForEach-Object { $_ }) } catch { return @() }
}

# pending.json (von den Aktionen geschrieben): Fix-Ids, die erst nach einem Neustart wirken. Nur gültig,
# solange seit dem Schreiben nicht neu gestartet wurde (gleicher Boot-Zeitpunkt).
function Get-PendingIds {
    $f = Join-Path $Sync.Root 'pending.json'
    if (-not (Test-Path -LiteralPath $f)) { return @() }
    try {
        $j = [IO.File]::ReadAllText($f, [Text.Encoding]::UTF8) | ConvertFrom-Json
        $boot = (Get-CimInstance Win32_OperatingSystem -Property LastBootUpTime -OperationTimeoutSec 15 -ErrorAction Stop).LastBootUpTime
        $t = [datetime]::MinValue
        if (-not [datetime]::TryParse("$($j.boot)", [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::None, [ref]$t)) { return @() }
        if ([math]::Abs(($boot - $t).TotalSeconds) -gt 5) { return @() }   # inzwischen neu gestartet
        return @($j.ids | ForEach-Object { "$_" } | Where-Object { $_ })
    } catch { return @() }
}

function Set-SimpleView {
    $keep = Get-KeepList
    $pend = @(Get-PendingIds)
    $plan = @($Sync.Data.PlanIds)
    foreach ($f in $Sync.Findings) {
        $fx = @($f.fixes)
        $p = $fx | Where-Object { $_.id -notmatch '^(open|run|start-app):' } | Select-Object -First 1
        $kind = $null; $grp = ''; $st = $f.title; $why = $f.rec; $todo = ''; $sub = ''
        $id = $f.id
        $quiet = $f.sev -in 'ok', 'info'   # nichts zu tun → keine Aufgabe erzwingen

        switch -regex ($id) {
            '^reboot$' { $kind = 'manual'; $st = 'PC neu starten'; $todo = 'Windows wartet auf einen Neustart, um Updates abzuschließen. Danach laufen auch alle Prüfungen vollständig.' }
            '^bdo-crc$' {
                if ($quiet) { $kind = 'info'; break }; $kind = 'manual'; $st = 'Black Desert repariert immer wieder Spieldateien'
                $todo = "Die Laufwerke sind gesund – meist steckt der Arbeitsspeicher dahinter.`n1. Im BIOS »XMP« (Extreme Memory Profile) testweise auf »Disabled« stellen.`n2. Eine Woche normal spielen.`n3. Kommt die Meldung nicht mehr, läuft der RAM mit XMP instabil. Dann XMP aus lassen oder mit etwas weniger Takt betreiben.`nXMP hat nichts mit Emulatoren zu tun – dafür ist »SVM Mode« zuständig, der bleibt an."
            }
            '^ram-xmp$' { $kind = 'manual'; $st = 'Arbeitsspeicher läuft langsamer als möglich (XMP aus)'; $todo = "$($f.rec)`n$($Sync.Data.XmpHow)" }
            '^(bios|sensor)-overview$' { $kind = 'report'; $st = $f.title; $todo = $f.detail }
            '^bios-old$' { $kind = 'manual'; $st = 'BIOS aktualisieren'; $todo = $f.rec }
            '^pcie-width$' { $kind = 'manual'; $st = 'Grafikkarte richtig einstecken'; $todo = $f.rec }
            '^hvci$' { $kind = 'manual'; $st = 'Speicherintegrität einschalten (Schutz vor schädlichen Treibern)'; $todo = $f.rec }
            '^bios-rebar$' { $st = 'Resizable BAR einschalten (mehr FPS)' }
            '^bios-svm$' { $st = 'Virtualisierung im BIOS einschalten' }
            '^cooling$' { $st = 'Kühlung verbessern' }
            '^drv-gpu$' { $st = 'Grafiktreiber aktualisieren'; $why = $f.title + '. Neue Treiber bringen oft mehr FPS und weniger Abstürze.' }
            '^drv-generic-' { $st = ($f.title -replace '^Windows-Standardtreiber für (.*)$', 'Richtigen Treiber für »$1« installieren'); $todo = 'Windows nutzt hier nur einen Notfall-Treiber. Den passenden Treiber von der Herstellerseite des Mainboards/Geräts installieren.' }
            '^uac$' { $st = 'Sicherheitsabfrage für Systemänderungen einschalten'; $why = 'Gerade darf jedes Programm ohne Rückfrage Systemänderungen machen – auch Schadsoftware. Danach fragt Windows kurz nach, wie auf jedem normalen PC.' }
            '^restore$' { if ($quiet) { $kind = 'info'; break }; $kind = 'auto'; $st = 'Wiederherstellungspunkte einschalten'; $why = 'Damit lässt sich Windows nach einem missglückten Update oder Treiber auf einen funktionierenden Stand zurücksetzen.' }
            '^(winupdate|drv-wu)$' { $grp = 'winupd' }
            '^updates$' { $kind = 'info'; break }   # Übersicht; die einzelnen Programme stehen als Liste in der Gruppe »updates«
            '^upd-' { $kind = 'auto'; $grp = 'updates'; $st = ($f.title -replace '^Update: ', ''); $why = 'Deine Version → neue Version. ' + $(if ($f.rec) { $f.rec } else { 'Still über winget, Programm vorher schließen.' }); break }
            '^unused-(?!E$|F$|[A-Z]$)' {
                $n = $f.title -replace '^Ungenutzt: ', '' -replace ' – .*$', ''
                $st = "$n deinstallieren"; $why = (($f.title -replace '^.* – ', '') + '.') -replace '^n', 'N'
            }
            '^svc-(?!count$|failed$)' { $st = ($f.title -replace '^Dienst: (.*)$', 'Dienst »$1« nur bei Bedarf starten'); $why = 'Läuft sonst ständig im Hintergrund. Startet weiterhin, sobald das Programm ihn braucht.' }
            '^st-' { $st = ($f.title -replace '^Autostart: (.*)$', '$1 nicht mehr mit Windows starten'); $why = 'Das Programm lässt sich weiterhin ganz normal öffnen. Was du täglich brauchst: auf »Behalten« setzen.' }
            '^secureboot$' { if ($quiet) { $kind = 'info'; break }; $kind = 'manual'; $st = 'Secure Boot ist aus'; $todo = (Get-BiosHow 'secureboot'); $why = 'Nur wichtig, wenn ein Spiel mit Anti-Cheat es verlangt. Wenn du es nicht brauchst: »Behalten«.' }
            '^av-excl$' { $kind = 'manual'; $st = 'Ausnahmen im Virenschutz prüfen'; $todo = 'Schau, ob du jede Ausnahme selbst angelegt hast. Schadsoftware trägt sich dort gern ein. Unbekannte Einträge entfernen.' }
            '^disk-\d+$' {
                if ($quiet) { $kind = 'info'; break }
                if ($f.sev -in 'medium', 'high', 'critical' -or $f.title -notmatch 'alte Festplatte') { $kind = 'manual'; $todo = $f.rec; break }  # Lesefehler/Verschleiß: »SOFORT sichern« nicht überschreiben
                $kind = 'manual'; $st = ($f.title -replace '^Laufwerk (.+?) \(.*?([A-Z]):\).*$', 'Alte Festplatte $2: ($1)'); $todo = 'Diese Festplatte nur als Ablage für Dinge nutzen, die man neu laden kann (Spiele, Downloads). Wichtige Dateien nie nur dort speichern.' }
            '^av-full$' { $kind = 'ask'; $st = 'Vollständigen Virenscan starten'; $sub = 'Läuft im Hintergrund, du kannst normal weiterarbeiten.'; $why = 'Der Schnellscan prüft nur die üblichen Verstecke. Der vollständige Scan durchsucht jede Datei auf allen Laufwerken und findet auch gut versteckte Schadsoftware.' }
            '^dl-installers$' { $st = 'Alte Installationsdateien aus »Downloads« löschen'; $why = ($f.title -replace '^(\d+).*\((.*)\)$', '$1 Setup-Dateien und Archive ($2). Sie landen im Papierkorb.') }
            '^dupes$' { if ($quiet) { $kind = 'info'; break }; $kind = 'ask'; $st = 'Doppelte Dateien löschen'; $why = 'Von jeder Datei bleibt eine Kopie, der Rest wandert in den Papierkorb.' }
            '^path$' { $kind = 'auto'; $st = 'Kaputte Einträge in der PATH-Variable entfernen'; $why = 'Verweise auf Ordner, die es nicht mehr gibt. Ein Backup wird angelegt.' }
            '^(tw-debloat-|debloat-)' {
                $grp = 'debloat'
                # Zeile sagt, was passiert (nicht nur den gefundenen Zustand)
                $st = switch -regex ($id) {
                    '^debloat-svc-' { $f.title -replace '^Dienst: ', 'Dienst abschalten: ' }
                    '^debloat-task-' { $f.title -replace '^Geplante Aufgabe: ', 'Aufgabe abschalten: ' }
                    '^debloat-feat-' { $f.title -replace '^Windows-Komponente: ', 'Komponente entfernen: ' }
                    default { if ($p -and $p.label) { $p.label } else { $f.title } }
                }
                if ($why -and $f.title -ne $st -and $id -notmatch '^debloat-(svc|task|feat)-') { $why = "$($f.title). $why" }
            }
            '^tw-privacy-' { $grp = 'privacy' }
            '^tw-security-autoplay$' { if ($quiet) { $kind = 'info'; break }; $kind = 'auto'; $st = 'Automatische Wiedergabe für USB-Sticks abschalten'; $why = 'Verhindert, dass ein fremder USB-Stick beim Einstecken etwas startet.' }
            '^tw-comfort-storage-sense$' { if ($quiet) { $kind = 'info'; break }; $kind = 'auto'; $st = 'Automatisches Aufräumen einschalten'; $why = 'Windows leert dann regelmäßig Temp-Dateien und den Papierkorb (Dateien älter als 30 Tage).' }
            '^clean-br-' {
                $bn = "$($f.browser)"; $grp = 'br-' + ($bn -replace '\W', '').ToLower()
                if (-not $script:GroupText.ContainsKey($grp)) { $script:GroupText[$grp] = @("$bn aufräumen", "Wähle selbst, was weg darf. Passwörter, Lesezeichen, Autofill und offene Tabs fasse ich nie an; Cookies (Logins) nur, wenn du sie anhakst. $bn muss dafür geschlossen sein.") }
                $st = switch ($f.bkind) { 'cache' { 'Cache – Bilder & Skripte von Webseiten' } 'sw' { 'Website-Offline-Daten' } 'history' { 'Verlauf & Download-Liste' } 'cookies' { 'Cookies (Anmeldungen auf Webseiten)' } default { $f.title } }
                $st += ' · ' + (Format-Bytes $f.bytes)
                $why = $f.note
                break
            }
            '^(clean-(?!total)|recycle$)' { $grp = 'clean' }
            '^appx-' { $grp = $(if ($id -match $script:JunkApps) { 'appx' } else { 'appx2' }) }
            '^plan$' { $kind = 'plansum' }
            '^plan-game-' { $kind = 'plan'; $st = ($f.title -replace ' \(\d[^)]*\)', ''); break }
            '^plan-' { $kind = 'plan' }
            '^game-old-' {   # Empfehlung deinstallieren; »Verschieben« bleibt als zweite Wahl im selben Fund (pick = Deinstallieren)
                $kind = 'ask'; $st = ($f.title -replace '^»(.+?)« (seit .*?) \(.*\)$', '»$1« deinstallieren ($2)'); break }
            '^big-' { $kind = 'ask'; $grp = 'bigmove'; break }
            '^(vol-[A-Z]|unused-[A-Z])$' { if ($plan.Count) { $kind = 'info' } }
            '^(tasks|svc-count|procs|progs|prog-dups|layout|use-[A-Z]|bigfiles|games|drv-overview|drv-old|sys-errors|app-crash|app-hang|stress|vfx|anticheat|hosts|bitlocker|bios|clean-total|dl-old|cpu-temp|winsxs|dism|fscheck|unused)$' { if ($f.sev -notin 'medium', 'high', 'critical') { $kind = 'info' } }  # Ernstes (z. B. Systemabbild beschädigt, 85 °C) bleibt eine Aufgabe
        }

        if (-not $kind) {
            if ($f.sev -eq 'ok') { $kind = 'info' }
            elseif ($grp) { $kind = $(if ($grp -eq 'appx2') { 'ask' } else { 'auto' }) }
            elseif ($p) { $kind = $(if ($p.id -match $script:AskFix -or $p.confirm -or $p.risk -ne 'low') { 'ask' } else { 'auto' }) }
            elseif ($f.sev -eq 'info') { $kind = 'info' }
            else { $kind = 'manual' }
        }
        if ($kind -eq 'manual' -and -not $todo) { $todo = $f.rec }
        # BIOS-Aufgaben: direkt ins BIOS neu starten können (App fragt vorher nach)
        if ($kind -eq 'manual' -and $id -match '^(ram-xmp|bios-rebar|bios-svm|bios-old|secureboot|bdo-crc)$' -and -not ($fx | Where-Object { $_.id -eq 'run:fw-reboot' })) {
            $f.fixes = @($fx) + @(New-Fix 'run:fw-reboot' 'Ins BIOS neu starten'); $fx = @($f.fixes)
        }
        if ($keep -contains $id) { $kind = 'kept'; $f.kept = $true }
        # Wartet auf Neustart: schon erledigt (pending.json) oder von der Prüfung selbst erkannt
        $isPend = [bool]$f.pending -or ($pend.Count -and @($fx | Where-Object { $pend -contains "$($_.id)" }).Count)
        if ($isPend) {
            $f.pending = $true
            foreach ($x in $fx) { $x.available = $false }
            $sub = 'Wartet auf Neustart – die Änderung wirkt erst danach.'
        }

        # Untertitel (Zeile unter dem Titel) und »Warum« dürfen nie gleich lauten.
        # sub = kurz, was passiert (Hinweis der Aktion); bei Anleitungen die erste Zeile von »So geht's«.
        if (-not $sub) {
            if ($kind -eq 'manual') { $sub = Get-FirstLine $todo }
            elseif ($p -and $p.note) { $sub = Get-FirstLine (($p.note -split '(?<=\.)\s')[0]) }
        }
        if ((Test-SameText $sub $why) -or (Test-SameText $sub (Get-FirstLine $why))) { $sub = '' }
        $vis = if ($sub) { $sub } elseif ($kind -eq 'manual' -and $todo) { Get-FirstLine $todo } else { Get-FirstLine $why }   # so zeigt es die App
        if ((Test-SameText $why $st) -or ($kind -eq 'manual' -and ((Test-SameText $why $vis) -or (Test-SameText $why $todo))) -or ($sub -and (Test-SameText $why $sub))) {
            $why = if ($f.rec -and -not (Test-SameText $f.rec $vis) -and -not (Test-SameText $f.rec $st) -and -not (Test-SameText $f.rec $todo)) { $f.rec } else { ' ' }   # ' ' statt '': die App fiele sonst auf »rec« zurück
        }
        $f.kind = $kind; $f.group = $grp; $f.stitle = $st; $f.swhy = $why; $f.todo = $todo; $f.sub = $sub
        $f.pick = $(if ($p) { $p.id } else { '' })
        $f.ready = [bool]($p -and $p.available -and -not $isPend)
    }
    $Sync.GroupText = $script:GroupText
}
