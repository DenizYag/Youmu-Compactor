# Tiefenprüfung: BIOS-Einstellungen, Speicher-Bestückung, Grafik-Anbindung, Kühlung, Energie, Bootzeit.

# Allgemeine BIOS-Anleitungen. Menünamen unterscheiden sich je Hersteller, daher die üblichen Bezeichnungen;
# BIOS-Taste und Update-Werkzeug kommen aus der Hersteller-Tabelle (settings.ps1, Get-PcVendor).
function Get-BiosHow([string]$What) {
    $v = Get-PcVendor
    $enter = "1. PC neu starten und dabei mehrmals $($v.Key) drücken (oder »Ins BIOS neu starten« nutzen)."
    $save = 'Speichern und beenden (meist F10).'
    $amd = "$((Get-CpuCached).Manufacturer)" -match 'AMD'
    switch ($What) {
        'rebar' { "$enter`n2. »Above 4G Decoding« und »Resizable BAR« (auch »Re-Size BAR« oder »Smart Access Memory«) suchen – meist unter »Advanced« → »PCI Subsystem« bzw. »PCIe-Einstellungen« – und beide einschalten.`n3. »CSM« (Compatibility Support Module) ausschalten, falls noch an.`n4. $save" }
        'xmp' { "$enter`n2. Das Speicherprofil »XMP« (bei AMD-Boards auch »EXPO« oder »DOCP«) suchen – meist auf der Startseite des BIOS oder im Übertaktungs-Menü – und »Profil 1« wählen.`n3. $save" }
        'svm' { "$enter`n2. Die CPU-Virtualisierung einschalten: $(if ($amd) { '»SVM Mode«' } else { '»Intel Virtualization Technology« (VT-x)' }) – meist unter »Advanced« → »CPU Configuration«.`n3. $save" }
        'tpm' { "$enter`n2. $(if ($amd) { '»fTPM« bzw. »AMD fTPM«' } else { '»PTT« bzw. »Intel Platform Trust Technology«' }) einschalten – meist unter »Advanced« oder »Security«.`n3. $save" }
        'secureboot' { "$enter`n2. Unter »Boot« bzw. »Security« zuerst »CSM« ausschalten, dann »Secure Boot« einschalten.`n3. $save" }
        'pcie' { "$enter`n2. Die PCIe-Geschwindigkeit des Grafikkarten-Steckplatzes (meist unter »Advanced« → »PCIe-Einstellungen«) auf »Auto« stellen.`n3. $save" }
        'update' {
            $mine = if ($v.BiosVer) { " (deine: $($v.BiosVer)$(if ($v.BiosDate) { ' vom {0:dd.MM.yyyy}' -f $v.BiosDate }))" } else { '' }
            "1. Link unten öffnen, dann: $($v.Step).`n2. Die oberste (neueste) BIOS-Version mit deiner vergleichen$mine. Ist sie gleich, ist nichts zu tun.`n3. Ist dort eine neuere, lohnt das Update vor allem bei CPU-Wechsel, Sicherheitslücken oder Stabilitätsproblemen – sonst ist es kein Muss.`n4. Installieren mit $($v.Flash) – bei Mainboards meist: Datei auf einen FAT32-USB-Stick kopieren und im BIOS das Update-Werkzeug starten.`n5. Danach XMP/EXPO, Resizable BAR und Virtualisierung wieder einschalten – ein Update setzt das BIOS zurück.`nWichtig: Während des Updates den Strom nicht trennen und den PC nicht ausschalten."
        }
    }
}

$script:HvciHow = "Schützt Windows vor schädlichen Treibern; manche Spiele mit Anti-Cheat verlangen sie. Kann in Spielen ein paar FPS kosten.`n1. Windows-Sicherheit öffnen → »Gerätesicherheit« → »Details zur Kernisolierung«.`n2. »Speicherintegrität« einschalten. Nennt Windows einen unverträglichen Treiber, erst das zugehörige Programm aktualisieren.`n3. PC neu starten."

# Laufzeit und eingestellter Wert der Speicherintegrität: an, aus oder erst nach dem Neustart anders
function Get-HvciZustand([bool]$Laeuft, $Eingestellt) {
    if ($Laeuft) { if ("$Eingestellt" -eq '0') { return 'aus-neustart' }; return 'an' }
    if ("$Eingestellt" -eq '1') { return 'an-neustart' }
    'aus'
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
    $cpu = Get-CpuCached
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
    # die letzten beiden Hexwerte sind Netzbetrieb (AC) und Akku (DC) – so in jeder Sprache
    $hx = @([regex]::Matches($mx, ':\s*0x([0-9a-f]+)') | ForEach-Object { $_.Groups[1].Value })
    if ($hx.Count -ge 2 -and [Convert]::ToInt32($hx[-2], 16) -lt 100) {
        $v = [Convert]::ToInt32($hx[-2], 16)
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
    elseif ($sb -eq 0) { Add-Row 'Secure Boot' 'aus' 'gut' ('Läuft auch so. Nur einschalten, wenn ein Spiel es verlangt (manche Online-Shooter mit Anti-Cheat): ' + (Get-BiosHow 'secureboot')) }

    $tpm = @(Get-PnpDevice -Class SecurityDevices -PresentOnly -EA SilentlyContinue | Where-Object FriendlyName -match 'TPM|Trusted Platform')
    if ($tpm.Count) { Add-Row 'TPM (fTPM)' 'an' 'optimal' 'Für Windows 11 nötig. Nichts zu tun.' }
    else { Add-Row 'TPM (fTPM)' 'aus' 'schlecht' ('Für Windows 11 nötig. ' + (Get-BiosHow 'tpm')) }

    if ($cpu.VirtualizationFirmwareEnabled -or $hv) { Add-Row 'CPU-Virtualisierung' 'an (SVM)' 'optimal' 'Nötig für Emulatoren, WSL und Sandbox. Kostet keine Leistung. Nichts zu tun.' }
    else { Add-Row 'CPU-Virtualisierung' 'aus' 'gut' ('Nur nötig für Emulatoren/WSL. ' + (Get-BiosHow 'svm')) }

    $chCount = @($mods | ForEach-Object { if ("$($_.BankLabel) $($_.DeviceLocator)" -match 'CHANNEL\s*([A-D])') { $matches[1] } } | Select-Object -Unique).Count
    if ($mods.Count -eq 1) { Add-Row 'RAM-Kanäle' 'Single-Channel' 'schlecht' 'Nur ein Riegel = halbe Bandbreite. Einen zweiten, baugleichen Riegel kaufen – bringt in Spielen 10–20 % FPS.' }
    elseif ($mods.Count -ge 2 -and $chCount -eq 1) { Add-Row 'RAM-Kanäle' 'Single-Channel' 'schlecht' 'Riegel stecken im falschen Steckplatz. PC aus, Riegel laut Mainboard-Handbuch umstecken (meist Steckplatz 2 und 4 von der CPU aus, beschriftet »A2/B2«).' }
    elseif ($mods.Count -ge 2) { Add-Row 'RAM-Kanäle' 'Dual-Channel' 'optimal' 'Volle Bandbreite. Nichts zu tun.' }
    $m0 = $mods | Select-Object -First 1
    if ($m0 -and $m0.Speed) {
        $cfg = [int]$m0.ConfiguredClockSpeed; $max = [int]$m0.Speed
        $ddr4Amd = "$($cpu.Manufacturer)" -match 'AMD' -and $max -le 4000
        if ($cfg -lt $max - 100) { Add-Row 'RAM-Takt (XMP)' "$cfg von $max MT/s" 'optimierbar' ('Läuft unter Nenntakt – XMP ist aus. Bringt spürbar mehr FPS. ' + (Get-BiosHow 'xmp')) }
        elseif ($ddr4Amd -and $cfg -ge 3200 -and $cfg -le 3800) { Add-Row 'RAM-Takt (XMP)' "$cfg MT/s" 'optimal' 'XMP an, idealer Takt für diesen Prozessor. Nur falls Spiele Dateien reparieren oder abstürzen: XMP testweise aus.' }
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
                Add-Finding hardware pcie-width "Grafikkarte läuft nur mit x$wcur statt x$wmax Lanes" 'medium' "PCIe $gmax.0 x$wcur" "Meist steckt die Karte im falschen Steckplatz, oder ein M.2-Laufwerk teilt sich die Lanes. Die Karte in den obersten langen Steckplatz (laut Mainboard-Handbuch der mit voller x16-Anbindung) stecken und fest einrasten lassen."
            }
            elseif ($gmax -lt 3) { Add-Row 'Grafikkarten-Anbindung' "PCIe $gmax.0 x$wcur" 'optimierbar' ("Im BIOS ist PCIe auf Gen$gmax begrenzt. " + (Get-BiosHow 'pcie')) }
            else { Add-Row 'Grafikkarten-Anbindung' "PCIe $gmax.0 x$wcur" 'optimal' 'Volle Geschwindigkeit. Nichts zu tun.' }
        }
    }
    $dg = Get-CimInstance -Namespace root\Microsoft\Windows\DeviceGuard Win32_DeviceGuard -EA SilentlyContinue
    $hvciRun = $dg -and @($dg.SecurityServicesRunning) -contains 2
    # Nur lesen und beraten: Die App schaltet diesen Schutz nie aus. Eingestellter Wert und Laufzeit weichen bis zum Neustart voneinander ab.
    $hvciCfg = Get-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity' 'Enabled'
    $hvci = Get-HvciZustand $hvciRun $hvciCfg
    switch ($hvci) {
        'an' { Add-Row 'Speicherintegrität' 'an' 'optimal' 'Schützt Windows vor schädlichen Treibern. Nichts zu tun.' }
        'an-neustart' { Add-Row 'Speicherintegrität' 'an (nach Neustart)' 'gut' 'Ist eingeschaltet, wirkt aber erst nach einem Neustart. Bleibt das so, blockiert meist ein alter Treiber; Windows-Sicherheit nennt ihn.' }
        'aus-neustart' { Add-Row 'Speicherintegrität' 'aus (nach Neustart)' 'optimierbar' $script:HvciHow }
        default { Add-Row 'Speicherintegrität' 'aus' 'optimierbar' $script:HvciHow }
    }
    $Sync.Data.BiosRows = $rows
    $nOpt = @($rows | Where-Object { ($_ -split '\|')[2] -eq 'optimal' }).Count
    $nBad = @($rows | Where-Object { ($_ -split '\|')[2] -in 'optimierbar', 'schlecht' }).Count
    Add-Finding hardware bios-overview ("BIOS-Check: {0} von {1} optimal" -f $nOpt, $rows.Count) 'info' ($rows -join "`n") $(if ($nBad) { "$nBad Einstellung(en) kannst du verbessern – aufklappen, dort steht genau, was zu tun ist." } else { 'Alles bestens eingestellt.' })

    # --- BIOS und Mainboard: ein einziger Fund mit Board, Revision, installierter Version und dem passenden Link.
    # Ersetzt den kürzeren Fund »bios« aus Test-Bios, damit BIOS-Version und Link nicht doppelt erscheinen.
    $vd = Get-PcVendor
    foreach ($old in @($Sync.Findings | Where-Object { $_.id -eq 'bios' })) { $Sync.Findings.Remove($old) }
    $bfx = @(New-Fix "open:$($vd.Url)" $vd.UrlLabel)
    if ($vd.SearchUrl -ne $vd.Url) { $bfx += New-Fix "open:$($vd.SearchUrl)" 'BIOS-Download im Web suchen' }
    $bdet = (Get-BoardText) -join "`n"
    $bname = "BIOS $($bios.SMBIOSBIOSVersion)" + $(if ($bdate) { ' vom {0:dd.MM.yyyy}' -f $bdate } else { '' })
    if ($bage -gt 365) {
        $agesa = if ("$($cpu.Manufacturer)" -match 'AMD') { ' (bei AMD-Prozessoren über eine neue AGESA-Version)' } else { '' }
        Add-Finding hardware bios-old ("{0} ist {1:N1} Jahre alt" -f $bname, ($bage / 365)) 'low' $bdet ("Neuere BIOS-Versionen bringen oft bessere RAM-Stabilität$agesa, Sicherheits-Fixes und behobene Fehler.`n" + (Get-BiosHow 'update')) $bfx
    } elseif ($bios) {
        Add-Finding hardware bios "$bname – aktuell genug" 'ok' $bdet 'Nichts zu tun. Ein Update lohnt nur bei CPU-Wechsel, Sicherheitslücken oder Stabilitätsproblemen; dann die Version auf der Herstellerseite vergleichen. Während eines Updates den Strom nicht trennen.' $bfx
    }

    # --- Speicherintegrität (HVCI): ist sie aus, zum Einschalten raten (nie selbst umschalten, ein alter Treiber kann dagegen sprechen)
    if ($dg -and $hvci -like 'aus*') {
        Add-Finding security hvci 'Speicherintegrität ist aus' 'low' '' $script:HvciHow @(New-Fix 'open:windowsdefender:' 'Windows-Sicherheit öffnen')
    }
}
