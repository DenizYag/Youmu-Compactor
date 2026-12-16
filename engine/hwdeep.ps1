# Tiefenprüfung: BIOS-Einstellungen, Speicher-Bestückung, Grafik-Anbindung, Kühlung, Energie, Bootzeit.

function Get-BiosHow([string]$What) {
    $mb = "$($Sync.System.board)"
    $vendor = (Get-CimInstance Win32_BaseBoard -ErrorAction SilentlyContinue).Manufacturer
    $isGb = "$vendor" -match 'Gigabyte'
    switch ($What) {
        'rebar' { if ($isGb) { "1. PC neu starten, dabei ENTF drücken (BIOS).`n2. Oben »Settings« → »IO Ports«.`n3. »Above 4G Decoding« auf Enabled, »Re-Size BAR Support« auf Auto/Enabled.`n4. Unter »Boot«: »CSM Support« auf Disabled (falls noch an).`n5. F10 → Speichern." } else { "Im BIOS »Above 4G Decoding« und »Resizable BAR / Re-Size BAR« einschalten, »CSM« ausschalten, speichern." } }
        'xmp' { if ($isGb) { "Im BIOS (ENTF beim Start) unter »Tweaker« → »Extreme Memory Profile (X.M.P.)« auf »Profile1«. F10 → Speichern." } else { "Im BIOS das XMP/EXPO-Profil des Arbeitsspeichers aktivieren und speichern." } }
        'svm' { if ($isGb) { "Im BIOS unter »Tweaker« → »Advanced CPU Settings« → »SVM Mode« auf Enabled. F10 → Speichern." } else { "Im BIOS die CPU-Virtualisierung (SVM / Intel VT-x) einschalten." } }
    }
}

function Test-DeepHardware {
    # --- Arbeitsspeicher-Bestückung
    $mods = @(Get-CimInstance Win32_PhysicalMemory -ErrorAction SilentlyContinue)
    if ($mods.Count -eq 1) {
        Add-Finding hardware ram-single 'Nur ein RAM-Riegel: Arbeitsspeicher läuft im Single-Channel' 'medium' "$($mods[0].DeviceLocator) $($mods[0].BankLabel)" 'Ein zweiter, gleicher Riegel verdoppelt die Speicher-Bandbreite – in Spielen oft 10–20 % mehr FPS.'
    } elseif ($mods.Count -ge 2) {
        $ch = @($mods | ForEach-Object { if ("$($_.BankLabel) $($_.DeviceLocator)" -match 'CHANNEL\s*([A-D])|Channel([A-D])|DIMM[_ ]?([A-D])') { ($matches[1..3] | Where-Object { $_ })[0] } } | Select-Object -Unique)
        if ($ch.Count -eq 1) { Add-Finding hardware ram-slots 'RAM-Riegel stecken im selben Kanal (kein Dual-Channel)' 'medium' (($mods | ForEach-Object { "$($_.DeviceLocator) / $($_.BankLabel)" }) -join "`n") 'Riegel laut Mainboard-Handbuch umstecken (meist Slot 2 und 4, »A2/B2«) – verdoppelt die Speicher-Bandbreite.' }
        else { Add-Finding hardware ram-slots 'Arbeitsspeicher läuft im Dual-Channel' 'ok' }
        if (@($mods | ForEach-Object PartNumber | Select-Object -Unique).Count -gt 1) { Add-Finding hardware ram-mixed 'Verschiedene RAM-Riegel gemischt' 'low' (($mods | ForEach-Object { "$($_.DeviceLocator): $($_.PartNumber) $($_.Capacity / 1GB) GB" }) -join "`n") 'Gemischte Riegel sind eine häufige Ursache für Abstürze und kaputte Dateien. Am besten nur baugleiche Riegel verwenden.' }
    }
    $xmpOff = @($mods | Where-Object { $_.ConfiguredClockSpeed -and $_.Speed -and $_.ConfiguredClockSpeed -lt $_.Speed - 100 })
    if ($xmpOff.Count) { $Sync.Data.XmpHow = Get-BiosHow 'xmp' }

    # --- Virtualisierung (Emulatoren, WSL, Android-Apps)
    $cpu = Get-CimInstance Win32_Processor | Select-Object -First 1
    $hv = (Get-CimInstance Win32_ComputerSystem).HypervisorPresent
    if (-not $cpu.VirtualizationFirmwareEnabled -and -not $hv) {
        Add-Finding hardware bios-svm 'CPU-Virtualisierung ist im BIOS aus' 'low' '' ("Für Android-Emulatoren, Google Play Games, WSL und Sandbox nötig.`n" + (Get-BiosHow 'svm'))
    }

    # --- Grafikkarte: Resizable BAR
    $smi = Get-Command nvidia-smi -ErrorAction SilentlyContinue
    if ($smi) {
        $q = (& $smi.Source -q -d MEMORY 2>$null) -join "`n"
        if ($q -match 'BAR1 Memory Usage\s+Total\s*:\s*(\d+)\s*MiB') {
            $bar = [int]$matches[1]
            if ($bar -le 256) { Add-Finding hardware bios-rebar 'Resizable BAR ist aus' 'medium' "BAR1-Fenster: $bar MiB (an wären es mehrere GB)" ("Die Grafikkarte kann dann ihren ganzen Speicher auf einmal ansprechen – in vielen Spielen ein paar Prozent mehr FPS, kostenlos.`n" + (Get-BiosHow 'rebar')) }
            else { Add-Finding hardware bios-rebar "Resizable BAR ist aktiv ($bar MiB)" 'ok' }
        }
    }

    # --- Energieplan drosselt CPU?
    $mx = (powercfg /q scheme_current sub_processor PROCTHROTTLEMAX) -join "`n"
    if ($mx -match '(?:Wechselstrom|AC Power)[^\n]*:\s*0x([0-9a-f]+)' -and [Convert]::ToInt32($matches[1], 16) -lt 100) {
        $v = [Convert]::ToInt32($matches[1], 16)
        Add-Finding performance cpu-throttle "Energieplan begrenzt die CPU auf $v %" 'high' '' 'Der Prozessor darf nicht voll hochtakten – kostet spürbar Leistung.' @(New-Fix 'cpu-max-100' 'CPU wieder 100 % erlauben')
    }

    # --- Auslagerungsdatei auf langsamer Festplatte?
    if (-not $Sync.Data.Media) { try { $Sync.Data.Media = Get-VolumeMedia } catch { $Sync.Data.Media = @{} } }
    foreach ($pf in @(Get-CimInstance Win32_PageFileUsage -ErrorAction SilentlyContinue)) {
        $dl = $pf.Name.Substring(0, 1)
        if ($Sync.Data.Media[$dl] -and (Get-SpeedRank $dl) -eq 1) { Add-Finding performance pagefile-hdd "Auslagerungsdatei liegt auf der Festplatte $($dl):" 'medium' $pf.Name 'Wenn der RAM voll ist, wird alles zäh. Auf die SSD legen (Windows-Automatik).' @(New-Fix 'pagefile-auto' 'Windows verwalten lassen (auf C:)' -Admin) }
    }

    # --- Bootzeit
    try {
        $ev = @(Get-WinEvent -FilterHashtable @{ LogName = 'Microsoft-Windows-Diagnostics-Performance/Operational'; Id = 100 } -MaxEvents 5 -ErrorAction Stop)
        $ms = @($ev | ForEach-Object { [int](([xml]$_.ToXml()).Event.EventData.Data | Where-Object Name -eq 'BootTime').'#text' })
        $avg = ($ms | Measure-Object -Average).Average / 1000
        $sev = if ($avg -gt 90) { 'medium' } elseif ($avg -gt 50) { 'low' } else { 'ok' }
        Add-Finding performance boottime ("Windows-Start dauert ca. {0:N0} s" -f $avg) $sev ("Letzte Starts: " + (($ms | ForEach-Object { '{0:N0} s' -f ($_ / 1000) }) -join ', ')) 'Langsam starten meist zu viele Autostart-Programme und Dienste – »Autostart«-Aufgaben abarbeiten.'
    } catch {}

    # --- BIOS-Übersicht: auslesen UND bewerten (optimal / gut / optimierbar / schlecht) + was zu tun ist
    $rows = New-Object Collections.ArrayList
    function Add-Row([string]$k, [string]$v, [string]$r, [string]$tip = '') { [void]$rows.Add(($k, $v, $r, ($tip -replace "`n", ' ¶ ')) -join '|') }
    $bios = Get-CimInstance Win32_BIOS -ErrorAction SilentlyContinue
    $board = Get-CimInstance Win32_BaseBoard -ErrorAction SilentlyContinue
    $isGb = "$($board.Manufacturer)" -match 'Gigabyte'
    $bdate = $bios.ReleaseDate; $bage = if ($bdate) { [int]((Get-Date) - $bdate).TotalDays } else { 0 }
    $bv = "$($bios.SMBIOSBIOSVersion)" + $(if ($bdate) { ' vom {0:MM/yyyy}' -f $bdate })
    if ($bage -gt 1095) { Add-Row 'BIOS-Version' $bv 'schlecht' 'Über 3 Jahre alt. Update dringend empfohlen – siehe Aufgabe »BIOS aktualisieren«.' }
    elseif ($bage -gt 365) { Add-Row 'BIOS-Version' $bv 'optimierbar' ('{0:N1} Jahre alt. Ein Update bringt meist stabileren RAM und Fehlerkorrekturen – siehe Aufgabe »BIOS aktualisieren«.' -f ($bage / 365)) }
    else { Add-Row 'BIOS-Version' $bv 'optimal' 'Aktuell genug. Nichts zu tun.' }

    $uefi = "$env:firmware_type"; if (-not $uefi) { $uefi = try { if (Get-Item 'HKLM:\SYSTEM\CurrentControlSet\Control\SecureBoot\State' -EA Stop) { 'UEFI' } } catch { 'Legacy' } }
    if ($uefi -eq 'UEFI') { Add-Row 'Startmodus' 'UEFI (CSM aus)' 'optimal' 'Moderner Startmodus. Nichts zu tun.' }
    else { Add-Row 'Startmodus' 'Legacy / CSM' 'schlecht' 'Alter Startmodus: kein Resizable BAR, kein Secure Boot. Umstellen geht nur, wenn Windows auf GPT umgewandelt wird (mbr2gpt) – lass dir dabei helfen, sonst startet Windows nicht mehr.' }

    $sb = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\SecureBoot\State' -EA SilentlyContinue).UEFISecureBootEnabled
    if ($sb -eq 1) { Add-Row 'Secure Boot' 'an' 'optimal' 'Schützt vor Schadsoftware beim Start. Nichts zu tun.' }
    elseif ($sb -eq 0) { Add-Row 'Secure Boot' 'aus' 'gut' ('Läuft auch so. Nur einschalten, wenn ein Spiel es verlangt (Valorant, Battlefield 6, neue CoD): ' + $(if ($isGb) { 'BIOS → »Boot« → »Secure Boot« → »Secure Boot Enable« auf Enabled, F10.' } else { 'im BIOS unter Boot/Security »Secure Boot« einschalten.' })) }

    $tpm = @(Get-PnpDevice -Class SecurityDevices -PresentOnly -EA SilentlyContinue | Where-Object FriendlyName -match 'TPM|Trusted Platform')
    if ($tpm.Count) { Add-Row 'TPM (fTPM)' 'an' 'optimal' 'Für Windows 11 nötig. Nichts zu tun.' }
    else { Add-Row 'TPM (fTPM)' 'aus' 'schlecht' $(if ($isGb) { 'BIOS → »Settings« → »Miscellaneous« → »AMD CPU fTPM« auf Enabled, F10.' } else { 'Im BIOS fTPM / PTT einschalten.' }) }

    if ($cpu.VirtualizationFirmwareEnabled -or $hv) { Add-Row 'CPU-Virtualisierung' 'an (SVM)' 'optimal' 'Nötig für Emulatoren, WSL und Sandbox. Kostet keine Leistung. Nichts zu tun.' }
    else { Add-Row 'CPU-Virtualisierung' 'aus' 'gut' ('Nur nötig für Emulatoren/WSL. ' + (Get-BiosHow 'svm')) }

    $chCount = @($mods | ForEach-Object { if ("$($_.BankLabel) $($_.DeviceLocator)" -match 'CHANNEL\s*([A-D])') { $matches[1] } } | Select-Object -Unique).Count
    if ($mods.Count -eq 1) { Add-Row 'RAM-Kanäle' 'Single-Channel' 'schlecht' 'Nur ein Riegel = halbe Bandbreite. Einen zweiten, baugleichen Riegel kaufen – bringt in Spielen 10–20 % FPS.' }
    elseif ($mods.Count -ge 2 -and $chCount -eq 1) { Add-Row 'RAM-Kanäle' 'Single-Channel' 'schlecht' 'Riegel stecken im falschen Slot. PC aus, Riegel in Slot 2 und 4 (von der CPU aus gezählt, »A2/B2«) umstecken.' }
    elseif ($mods.Count -ge 2) { Add-Row 'RAM-Kanäle' 'Dual-Channel' 'optimal' 'Volle Bandbreite. Nichts zu tun.' }
    $m0 = $mods | Select-Object -First 1
    if ($m0 -and $m0.Speed) {
        $cfg = [int]$m0.ConfiguredClockSpeed; $max = [int]$m0.Speed
        $ryzen = "$($cpu.Name)" -match 'Ryzen'
        if ($cfg -lt $max - 100) { Add-Row 'RAM-Takt (XMP)' "$cfg von $max MT/s" 'optimierbar' ('Läuft unter Nenntakt – XMP ist aus. ' + (Get-BiosHow 'xmp') + ' Bringt spürbar mehr FPS.') }
        elseif ($ryzen -and $cfg -ge 3200 -and $cfg -le 3800) { Add-Row 'RAM-Takt (XMP)' "$cfg MT/s" 'optimal' 'XMP an, Sweet-Spot für Ryzen. Nur falls Spiele Dateien reparieren oder abstürzen: XMP testweise aus.' }
        else { Add-Row 'RAM-Takt (XMP)' "$cfg MT/s" 'gut' 'XMP an. Nichts zu tun.' }
    }
    if ($bar) {
        if ($bar -gt 256) { Add-Row 'Resizable BAR' "an ($([math]::Round($bar / 1024)) GB)" 'optimal' 'Grafikkarte nutzt ihren ganzen Speicher. Nichts zu tun.' }
        else { Add-Row 'Resizable BAR' 'aus' 'optimierbar' ('Bis zu ~10 % mehr FPS, kostenlos. ' + (Get-BiosHow 'rebar') + ' Wichtig: Above 4G Decoding UND Re-Size BAR müssen beide an sein.') }
    }
    if ($smi) {
        $pl = (& $smi.Source --query-gpu=pcie.link.gen.max,pcie.link.width.current,pcie.link.width.max --format=csv,noheader,nounits 2>$null | Select-Object -First 1)
        if ($pl -match '(\d+),\s*(\d+),\s*(\d+)') {
            $gmax = [int]$matches[1]; $wcur = [int]$matches[2]; $wmax = [int]$matches[3]
            if ($wcur -lt $wmax) {
                Add-Row 'Grafikkarten-Anbindung' "PCIe $gmax.0 x$wcur" 'schlecht' "Nur x$wcur statt x$wmax Lanes. PC aus, Karte in den obersten langen Steckplatz stecken und einrasten lassen."
                Add-Finding hardware pcie-width "Grafikkarte läuft nur mit x$wcur statt x$wmax Lanes" 'medium' "PCIe $gmax.0 x$wcur" "Meist steckt die Karte im falschen Steckplatz, oder ein M.2-Laufwerk teilt sich die Lanes. Die Karte in den obersten langen Steckplatz (PCIEX16) stecken und fest einrasten lassen."
            }
            elseif ($gmax -lt 3) { Add-Row 'Grafikkarten-Anbindung' "PCIe $gmax.0 x$wcur" 'optimierbar' "Im BIOS ist PCIe auf Gen$gmax begrenzt. Unter »Settings« → »IO Ports« → »PCIe Slot Configuration« auf Auto stellen." }
            else { Add-Row 'Grafikkarten-Anbindung' "PCIe $gmax.0 x$wcur" 'optimal' 'Volle Geschwindigkeit. Nichts zu tun.' }
        }
    }
    $dg = Get-CimInstance -Namespace root\Microsoft\Windows\DeviceGuard Win32_DeviceGuard -EA SilentlyContinue
    $hvci = $dg -and @($dg.SecurityServicesRunning) -contains 2
    if ($hvci) { Add-Row 'Speicherintegrität' 'an' 'gut' 'Sicher, kostet aber ca. 5 % FPS. Für mehr Leistung: Aufgabe »Speicherintegrität ausschalten« anhaken.' }
    else { Add-Row 'Speicherintegrität' 'aus' 'gut' 'Maximale Spieleleistung. Dafür nur Programme aus sicheren Quellen installieren.' }
    $Sync.Data.BiosRows = $rows
    $nOpt = @($rows | Where-Object { ($_ -split '\|')[2] -eq 'optimal' }).Count
    $nBad = @($rows | Where-Object { ($_ -split '\|')[2] -in 'optimierbar', 'schlecht' }).Count
    Add-Finding hardware bios-overview ("BIOS-Check: {0} von {1} optimal" -f $nOpt, $rows.Count) 'info' ($rows -join "`n") $(if ($nBad) { "$nBad Einstellung(en) kannst du verbessern – aufklappen, dort steht genau, was zu tun ist." } else { 'Alles bestens eingestellt.' })

    # --- BIOS-Alter
    if ($bage -gt 365) {
        $how = if ("$($board.Manufacturer)" -match 'Gigabyte') { "1. gigabyte.com → Support → »$($board.Product)« (Revision steht auf dem Board) → BIOS → neueste Version laden.`n2. Datei entpacken, auf einen FAT32-USB-Stick kopieren.`n3. Im BIOS F8 (Q-Flash) → Update from Drive → Datei wählen.`n4. Danach XMP, Re-Size BAR, Above 4G und SVM wieder einschalten – ein Update setzt alles zurück.`nWährend des Updates den PC auf keinen Fall ausschalten." } else { 'Auf der Herstellerseite des Mainboards das neueste BIOS laden und laut Anleitung flashen. Danach XMP & Co. wieder einschalten.' }
        Add-Finding hardware bios-old ("BIOS ist {0:N1} Jahre alt ({1})" -f ($bage / 365), $bios.SMBIOSBIOSVersion) 'low' '' ("Neuere BIOS-Versionen bringen bei Ryzen oft bessere RAM-Stabilität, Sicherheits-Fixes und behobene Fehler.`n" + $how)
    }

    # --- Speicherintegrität (HVCI): Sicherheit gegen Spieleleistung
    if ($hvci) { Add-Finding performance hvci 'Speicherintegrität kostet Spieleleistung' 'low' '' 'Windows-Schutzfunktion, die Treiber überwacht. Kostet in Spielen etwa 5 % FPS. Ausschalten nur, wenn du keine fragwürdigen Programme/Cheats/Cracks installierst.' @(New-Fix 'hvci-off' 'Speicherintegrität ausschalten (Neustart nötig)' -Admin -Risk medium) }}
