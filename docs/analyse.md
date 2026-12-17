# Analyse Youmu Compactor (Dezember 2026)

Die Analyse lief über App (`app/*.cs`) und Engine (`engine/*.ps1`), mit zwei Subagenten für die zwei Teile und eigenen Messungen. `[x]` heißt umgesetzt, `[ ]` heißt offen und mit Begründung.

## Messbasis

- Echte Scans mit Admin-Rechten (`reports/`): **390–522 s**.
- Langsamste Schritte laut `timings.json`:

  | Schritt | Dauer |
  |---|---|
  | Aufteilung | 215 s |
  | Netzwerk | 64 s |
  | Windows-Einstellungen | 28 s |
  | Leistung & Updates | 24 s |
  | Datenmüll | 17 s |
  | Prozessor | 10 s |
  | Duplikate | 8 s |

- Vorher-Messung ohne Admin (die Engine direkt, gleiche Bedingungen wie die Nachher-Messung): **308 s**. Davon entfallen 134 s auf Aufteilung, 62 s auf Netzwerk und 21 s auf Windows-Einstellungen.
- **Nachher**, gleiche Bedingungen: **121 s** nach den Performance-Änderungen, **86 s** im letzten Lauf mit der neuen Sensor-Diagnose (35 Prüfungen, 0 Fehler, 239 Funde, Cache teils warm). Die Funde sind bis auf schwankende Einzelfälle (`clean-wu-cache`) gleich, die Note bleibt 90.

## P1: Performance (Scan-Dauer)

- [x] **Aufteilung:** Jedes Laufwerk wurde einzeln und nur mit einem Thread vermessen (`DirectoryInfo`).
  - Neu ist `PcOpt.Fs.TreeMany`. Es nutzt `FindFirstFileEx` mit Basic-Info und Large-Fetch und vermisst alle Laufwerke gleichzeitig mit mehreren Threads. Die Ergebnisse sind gleich (Dateizahl und Bytes geprüft).
  - Die Worker sind mit try/finally abgesichert, damit ein Fehler nicht hängen bleibt.
- [x] **`Get-MeaningfulDirs`:** Die Prüfung war O(n²) (`Where-Object` je Kandidat) und ist jetzt O(n) mit einer Hashtable.
- [x] **`Get-DirStats`:** Läuft über denselben schnellen Win32-Durchlauf. Benutzerordner, die der Baum schon kennt, werden nicht ein zweites Mal gezählt.
- [x] **Windows-Einstellungen:** Die Lizenzabfrage `SoftwareLicensingProduct ... LIKE` brauchte 21 s. Mit Filter auf ApplicationID und `PartialProductKey` braucht sie 0,1 s, das Ergebnis ist gleich.
- [x] **Netzwerk:** Bisher liefen 3 × 20 Pings nacheinander, das dauerte etwa 60 s. Jetzt laufen alle Ziele gleichzeitig mit `System.Net.NetworkInformation.Ping` (`PcOpt.Net.PingMany`), weiterhin 20 Pings je Ziel, aber im Abstand von 250 ms statt 1 s. Die Auswertung (Mittel, Jitter, Verlust) ist unverändert.
- [x] **`Get-Volume`:** Wurde 9× pro Scan aufgerufen, je etwa 1,3 s. Jetzt wird es einmal gecacht.
- [x] **`Win32_Processor`:** Wurde 4× abgefragt und wird jetzt gecacht.
- [x] **Gaming:** `Win32_SystemDriver` (5,8 s) ist ersetzt durch `ServiceController.GetDevices()` (Millisekunden, gleiche Namen).
- [x] **Programme:** `Get-InstalledPrograms` lief doppelt. Jetzt wird `$Sync.Data.Programs` genutzt.
- [x] **Duplikate:** Statt `Get-Item` pro Pfad wird `[IO.File]::GetCreationTime` verwendet.
- [x] **Windows-Update-Suche:** Startet beim Scan-Start im Hintergrund und wird erst in „Leistung & Updates“ eingesammelt.
- [ ] Netzwerk, DISM und winget komplett als Hintergrund-Kette. Das ist offen: DISM und winget wären möglich, aber dann würden Fortschritt und Abbruch unklarer. Das ist der nächste Schritt, falls der Scan noch schneller werden soll.
- [ ] HDDs mit weniger Threads vermessen, um Seek-Thrashing zu vermeiden. Das ist offen, weil es ohne HDD im Testsystem nicht messbar war.

## P1: Fehler (App)

- [x] **Exit-Code:** Ein Scan galt auch dann als erfolgreich, wenn PowerShell abgebrochen war, und dann wurde ein alter `report.json` als neu angezeigt. Erfolg zählt jetzt nur, wenn die Engine `@D` gemeldet hat.
- [x] **`BeginInvoke` nach dem Schließen des Fensters:** Das führte zum Absturz. Jetzt wird über `Post()` mit `IsDisposed`/`IsHandleCreated` geprüft.
- [x] **Protokoll-Parser:** `@T`, `@S` oder `@L` ohne Inhalt warfen eine Ausnahme im UI-Thread. Jetzt wird die Länge geprüft.
- [x] **Rückgängig:** Die alte `fixresults.json` zählte mit. Sie wird jetzt vorher gelöscht.
- [x] **`report.json`:** Ein Ein-Element-Array aus PowerShell oder ein fehlender Schlüssel machte den ganzen Bericht unlesbar. Jetzt gibt es `Arr()`/`Int()`-Fallbacks, und die Daten werden erst nach vollständigem Lesen übernommen.
- [x] **Verlauf:** Eine kaputte `scan-*.json` hat den ganzen Verlauf geleert. Jetzt wird nur diese Datei übersprungen.
- [x] **Engine entpacken:** Das lief bei jedem Start ohne try, sodass der Start bei gesperrten Dateien abstürzte. Jetzt werden nur geänderte Dateien geschrieben und Fehler ins Protokoll übernommen.
- [x] **`ids.json`/`undo-ids.json`:** Das Schreiben ist jetzt abgesichert.
- [x] **Abbrechen-Dialog:** Endet der Prozess, während der Dialog offen ist, erscheint jetzt kein falsches „abgebrochen“ mehr.
- [x] **UAC-Neustart:** Er verlor die Startargumente (`--scan` usw.). Sie werden jetzt weitergegeben.
- [x] **`WM_NCHITTEST`:** Koordinaten ohne Vorzeichen machten das Größe-Ändern auf Monitoren links vom Hauptmonitor kaputt. Das ist behoben.
- [x] **Klick auf eine Bereichs-Kachel:** Er öffnete nur „Aufgaben“. Jetzt springt er zur ersten Aufgabe des Bereichs.
- [x] **Toast:** Wird jetzt bei Größenänderung neu positioniert.
- [x] **Maskottchen:** Es überdeckte bei kleiner Fensterhöhe den Menüpunkt „Protokoll“. Die Höhe passt sich jetzt an.
- [ ] DPI-Skalierung: Feste Pixel werden ab 125–150 % eng. Das ist offen und ein größerer Umbau aller Layouts mit eigenem Testaufwand.

## P1: Fehler (Engine)

- [x] **Ernste Funde verschwinden:** `Set-SimpleView` setzte zum Beispiel `dism`, `cpu-temp` und `stress` pauschal auf `info`. Damit fehlte bei „Systemabbild beschädigt“ oder 85 °C sowohl die Aufgabe als auch der Notenabzug. Ab Schweregrad *medium* bleiben sie jetzt Aufgaben.
- [x] **Erzwungene Aufgabentypen ohne Prüfung des Schweregrads:** Betroffen waren `restore` (Wiederherstellungspunkt immer vorausgewählt), `secureboot`, `bdo-crc`, `dupes`, `updates`, `tw-security-autoplay` und `tw-comfort-storage-sense`. Bei *ok* oder *info* zählt jetzt der Schweregrad.
- [x] **Zu weite Muster:** `^svc-` traf auch `svc-failed`/`svc-crash`. `^disk-\d+$` überschrieb „SOFORT sichern“ mit „Alte Festplatte“. Beides ist eingegrenzt.
- [x] **Windows Update:** Ein Fehler im Runspace wurde als „Windows ist aktuell“ gemeldet. Jetzt wird `HadErrors` geprüft, und der Runspace wird nach einem Timeout gestoppt.
- [x] **Duplikate über 2 GB:** Der Text sagte „per Prüfsumme bestätigt“, obwohl nur eine Stichprobe verglichen wurde. Der Text ist korrigiert.
- [x] **RAM-Takt:** Die Einheit war „MHz“, richtig ist MT/s.
- [x] **`Get-SpeedRank`:** Ein unbekanntes Medium galt als HDD, was zu einem falschen „Windows liegt auf HDD“ führte. Jetzt meldet nur ein erkanntes HDD diese Regel.
- [ ] **Doppelte oder widersprüchliche Funde:** Betroffen sind `ram-single`, `ram-mix`/`ram-mixed`, `gpu-pcie`/`pcie-width`, die BIOS-Altersschwellen und die GPU-Treiberschwellen. Das ist offen, weil beim Zusammenlegen die Klartext-Schicht und die Rückgängig-IDs neu verknüpft werden müssen. Das gehört in einen eigenen Umbau.
- [ ] **`C:` fest kodiert:** Statt `$env:SystemDrive` steht an mehreren Stellen `C:`. Offen, betrifft nur Systeme mit Windows nicht auf C:.
- [ ] **Fixes ohne Undo-Eintrag:** Betroffen sind unter anderem `smb1-off`, `hags-on`, `powerplan`, `pagefile-auto` und `move-folder`. Offen, jede Änderung braucht einen eigenen Test auf echtem Admin-System.

## P1: Vollständiger Scan = komplette Diagnose

- [x] **Sensoren gehören zum Scan:** Der Schritt „Hardware › Sensoren“ (vorher „Temperaturen“, nur CPU) bewertet jetzt alle lesbaren Sensoren und erscheint als Bericht „Sensor-Check“ unter „Dein System“, wie BIOS und Treiber:
  - CPU: Temperatur, Last, Takt, Leistung, Lüfter
  - GPU (nvidia-smi bzw. HWiNFO): Temperatur, Hotspot, Last, Takt, Leistung, Lüfter, Grafikspeicher
  - Arbeitsspeicher belegt, Laufwerkstemperaturen (SSD und HDD mit eigenen Grenzen), Gehäuselüfter
  - Letzter Belastungstest, oder der Hinweis, dass noch keiner lief
- [x] Kritische Werte bleiben eigene Aufgaben mit Notenabzug (`cpu-temp`, `cpu-fan`, `disk-hot-*`, `gpu-hotspot`, neu `gpu-temp` ab 83 °C, `stress`).
- [x] Der Knopf heißt jetzt „Vollständiger Scan“, und Youmus Texte erklären, dass alles geprüft wird.
- [ ] Ohne Adminrechte bleibt die CPU-Temperatur unlesbar. Der Bericht sagt das offen („nicht lesbar“) statt sie wegzulassen.

## P2: Automatisierung

- [x] **`game-hdd-*`/`game-c-*`:** Sie bieten jetzt die vorhandene Aktion „Spiel verschieben“ (Junction und Undo) statt nur „Ordner öffnen“.
- [x] **BIOS-Aufgaben:** Es gibt die Aktion „Ins BIOS neu starten“ (`shutdown /r /fw`), mit Bestätigung im Dialog.
- [ ] `media-ssd` → `move-folder`. Offen: Ein Fix mit Undo für Benutzerordner fehlt noch (siehe oben).
- [ ] Neustart mit automatischem Neuscan (RunOnce). Offen: Das ist ein Eingriff in den Autostart und braucht eine eigene Bestätigung.

## P2: Struktur

- [x] **Tote Klassen und Felder entfernt:**
  - Klassen: `ChipBar`, `DetailHeader`, `DarkMenuRenderer`, `NeonToggle`, `NeonDialog.Info`, `Theme.Sev`/`SevName`.
  - Felder: `SevOrder`, `RiskName`, `selected`, `Counts`/`Freeable`/`FixCount`.
  - Engine: `Get-AllocatedSize`, `Fs.Alloc(FileInfo)`, `Fs.Tree`.
- [x] **Pfad `LocalAppData\YoumuCompactor`:** Stand 5× im Code. Jetzt gibt es dafür die eine Klasse `AppPaths`.
- [x] **`MainForm.cs` aufgeteilt:** Die Datei ist jetzt eine partial class. `MainForm.Engine.cs` enthält Engine-Start und Protokoll, `MainForm.Youmu.cs` die Sprechtexte, `Models.cs` die Datensätze.
- [x] **`Theme.Pick`:** Erzeugte 4× `InstalledFontCollection`. Jetzt wird das einmal gecacht, das beschleunigt den Start.
- [ ] **`checks.ps1` aufteilen** (900 Zeilen) in `hardware.ps1`, `storage.ps1` und `system.ps1`. Offen: Das ist reines Verschieben ohne Nutzen für den Nutzer, und das Risiko liegt in der Lade-Reihenfolge. Es ist für den nächsten größeren Umbau vorgemerkt.

## P2: Neuzeichnen

- [x] **Maskottchen:** Der 40-ms-Timer lief immer, auch minimiert oder unsichtbar. Jetzt pausiert er. Der ganze Bereich wird neu gezeichnet, damit oben keine Blätter mehr „einfrieren“. Die Figur ist als vorberechnetes Bitmap gecacht.
- [x] **ScanView:** Die ganze Seite wurde 25× pro Sekunde neu gezeichnet. Jetzt werden nur die laufenden Zeilen neu gezeichnet und der Kopf etwa 3× pro Sekunde.
- [x] **Übersicht:** Hover zeichnete alles neu (Score-Ring mit Glow). Jetzt werden nur die beiden betroffenen Kacheln neu gezeichnet.
- [x] **`TaskList`:** Die Abschnittszählung war O(n²) pro Frame. Jetzt wird sie einmal beim Layout berechnet.

## Design (Youmu-Stil)

- [x] **Durchgehender Kristall-Hintergrund:** Nachtblauer Verlauf mit Jade-, Kirschblüten- und Silber-Schimmer, Kristallgruppe, Geister-Wisps, Funkeln und Blütenblättern. Alles sind eigene Formen. Der Hintergrund wird je Größe einmal berechnet und gecacht.
- [x] **Figur an mehr Stellen,** nur aus der Bilddatei des Nutzers (skaliert, gespiegelt, beschnitten, eingefärbt):
  - Übersicht
  - Scan-Seite (Avatar mit Kommentar zum laufenden Schritt)
  - Leere Zustände (Scan, Aufgaben, Rückgängig)
  - Bestätigungsdialog
  - Fertig-Dialog und weitere Dialoge
- [x] **Hintergrund durchgehend** auch auf Aufgaben, Sensoren und Rückgängig (Kopfleisten, Lücken und Karten zeigen den passenden Ausschnitt statt einer Fläche in Grundfarbe).
- [x] **Programm-Icon und Logo** zeigen das Chibi-Gesicht (Ausschnitt aus `youmu.png`). Ohne Bild bleibt das bisherige Kristall-Icon.
- [x] **Ohne `youmu.png`:** Alle Stellen zeigen Kristall-Deko statt der Figur, die App läuft unverändert.
- [x] **Kristall-Theme ausgebaut** (`Deco.Paint`/`PaintSide` in `app/Youmu.cs`):
  - Mehrere Ebenen: große unscharfe Tiefen-Kristalle (`SoftCrystal`), Cluster an allen Rändern (`Cluster`), hängender Kristallsaum oben, wachsender Saum unten, viele schwebende Splitter.
  - Facetten mit Lichtbrechung (Jade → Kirschblüte → Gold) und Prisma-Strahl.
  - Glaskarten (`Theme.Glass`) mit Facetten-Bändern und kleinen Kristallen an der Ecke; Buttons mit Glanz und Facettenkante.
  - Seitenleiste mit eigenem Hintergrund (`IBackdrop.Style = SideStyle`), Dialoge mit Kristallsaum.
  - Jede Seite hat eine eigene Variante (`Style` 0–5: gespiegelt bzw. verschoben). Gecacht je Größe und Variante (max. 10 Bilder).
- [x] **Herbstblätter:** eigene Ahornform (`Deco.Leaf`, fünf Lappen mit Zähnchen und Adern) in Rot, Orange, Gold und Weinrot; ruhend im Hintergrund, fallend im Maskottchen-Bereich (`FallingLeaves`, Timer pausiert, wenn unsichtbar).
- [x] **Mehr Youmu-Schatten:** `YoumuArt.Shadow` zeichnet eingefärbte Silhouetten aus dem Bild (mit Schimmer und leichtem Kirschblüten-Versatz). Je Seite 3–4 Stück (groß und angeschnitten, mittel, klein, gespiegelt), dazu in der Seitenleiste und in den Dialogen. Karten bleiben fast deckend, Text bleibt lesbar.
- [x] **Kürzere Kommentare:** Youmu meldet nur den Stand. Scan läuft → „Prüfe gerade Laufwerke … 40 %“ (live über den Status-Timer), Übersicht → „Note 90 – top! 19 Sachen kann ich erledigen.“, nach dem Fix → ein Satz mit dem Ergebnis. Tipps gekürzt.
- [x] Demo-Schalter `--demo-dialog` zeigt den Fertig-Dialog (für Screenshots).
- [x] **Fliegende Herbstblätter über dem ganzen Fenster** (`app/LeafStorm.cs`): eigenes, durchklickbares Layered-Fenster über dem Inhalt (unter der Titelleiste). Pro Bild werden nur die Blätter (vorgerenderte Sprites, nah/fern, mit Dreh- und Flatterbewegung) in einen festen DIB-Puffer gemalt; die Seiten zeichnen nicht neu. Alle 9–17 s fegt eine Böe einen Blätterwirbel quer durchs Fenster. 25 Bilder/s, etwa 11 % eines Kerns; pausiert bei minimiertem Fenster. Schalter: Ahornblatt links neben den Fensterknöpfen (Zustand in `%LOCALAPPDATA%\YoumuCompactor\leaves.off`). `--leafdump <datei>` speichert die Blätter-Ebene für Screenshots.
- [x] **Mehr Herbst im Hintergrund:** Ahornzweige mit Blattbüscheln aus den Ecken (`Deco.Branch`), Laubteppich am unteren Rand, warme Rot-/Orange-/Gold-Schimmer, deutlich mehr verstreute Blätter (auch in der Seitenleiste).
- [x] **Kacheln bereinigt:** Die helle Linie quer durch Glaskarten und Buttons (GDI+ wiederholt den Verlauf an der Kante) ist weg; Werte stehen bündig unter der Beschriftung; kleine Karten ohne Eck-Kristalle.

## Runde 3 (17.12.2026): Hänger, Aufgaben, Umzug, Figuren

- [x] **Hänger „Entschlacken“ (> 10 min) behoben.** Ursache: `Get-WindowsOptionalFeature -Online` (DISM) wartet unbegrenzt, wenn die Windows-Wartung belegt ist (z. B. nach dem DISM-Lauf in „Datenmüll“ oder bei ausstehendem Neustart). Jetzt: Komponenten-Zustand aus der Registry (`Component Based Servicing\Notifications\OptionalFeatures`), sonst WMI mit 15 s Limit; Entfernen/Wiederherstellen über `dism.exe` mit Zeitlimit.
- [x] **Hartes Zeitlimit für jeden Scan-Schritt und jede Aktion** (`New-StepWorker`/`Invoke-StepWorker` in `checks.ps1`): Jeder Schritt läuft in einem Arbeits-Runspace (gleiche `$Sync`-Tabelle). Überschreitet er sein Limit (Standard 90 s, `$script:StepLimits` für lange Schritte, Aktionen 300 s bis 60 min, Umzüge ohne Limit), wird er aufgegeben, als „abgebrochen (Zeitlimit)“ gemeldet und der Scan läuft mit frischem Runspace weiter. Die Engine sendet `@S|<i>|<limit>`.
- [x] **Watchdog in der App** (`MainForm.Engine.cs`): Läuft ein Schritt > Limit + 120 s oder kommt 15 min keine Zeile, wird die Engine beendet und eine Meldung gezeigt.
- [x] **Aufgaben nach Kategorien** mit Überschrift (Anzahl, Platz) und „alle auswählen“ (dreistufig) je Kategorie (`TaskList.Grouped`).
- [x] **Echte Symbole** von Programmen, Spielen, Ordnern (`FileIcons` in `IconArt.cs`, Hintergrund-Thread, Cache; Engine liefert `icon`).
- [x] **Umzug nach Laufwerkstyp** (`layout.ps1`): NVMe > SATA-SSD > HDD aus `MSFT_PhysicalDisk`; Spiele nie aufs Systemlaufwerk, Medien aufs Archiv-Laufwerk. Desktop und Downloads werden nie komplett verschoben, nur große Einzelbrocken (`move-item`, Verknüpfung bleibt, rückgängig machbar). Jeder Vorschlag mit Grund / Wohin / Was passiert.
- [x] **Spiele:** > 90 Tage nicht gespielt → Deinstallieren empfohlen, sonst Verschieben; die andere Option ist per Chip wählbar. Deinstallieren still (`uninstall-game`: Launcher kurz beenden, Ordner und Eintrag entfernen).
- [x] **Treiber automatisch** über Windows Update (Treiber-Kategorie, 20 min Limit), GPU-Treiber per winget, wenn bekannt.
- [x] **Keine PC-spezifischen Tipps:** Hersteller/Modell aus WMI, Support-Links je Hersteller, sonst Suchlink.
- [x] **Keine doppelten Texte:** Engine-Feld `sub` als Untertitel, Schutzregel in `Set-SimpleView`, App blendet Wiederholungen aus.
- [x] **Scan-Status aus dem aktuellen Schritt** („Suche gerade Datenmüll … 58 %“, „– dauert etwas länger“), Sprechblase unten links mit eigenen Sätzen (Restzeit, Tipps).
- [x] **Zweites Chibi-Bild** (`app/assets/youmu2.png`, gitignored, nur skaliert/gespiegelt/beschnitten/getönt) als weitere Pose; eigene PNGs aus `%LOCALAPPDATA%\YoumuCompactor\figuren\` (max. 8) kommen in den Wechsel. Fix: Kopf-/Gesichtsausschnitte waren wegen der Initialisierungsreihenfolge leer.
- [x] **Blätter realistischer und hinter dem Inhalt:** Ahorn/Buche/Eiche mit Adern, drei Tiefen, Böen; das Overlay spart Karten und Text über eine PrintWindow-Maske aus.
- [x] **Knopf „Vollständiger Scan“** ragte rechts hinaus: Knöpfe verkleinern die Schrift jetzt bis zur Passform.
- Test: zwei komplette Scans ohne Admin in der App (je ca. 1:30 min, kein Hänger), Zeitlimit-Test (Schritt nach 3 s abgebrochen, Scan läuft weiter).

## Runde 4 (17.12.2026): Admin-Lauf – Zeit, Fehler, Deinstallieren, Posen

Anlass: Ein echter Admin-Lauf dauerte 38 min, angekündigt waren 3 min. Dazu kamen 17 Detailfunde.

- [x] **Kategoriekopf:** Die Zahl hat mehr Abstand und dieselbe Neonfarbe wie der Name.
- [x] **Drei neue Chibi-Posen** aus Bildern des Nutzers (staunen, verschmitzt, fröhlich). Die Schrift ist nur durch Freistellen entfernt, die Bilder sind gitignored und per Condition eingebettet.
  - Die Pose folgt Stimmung und Text: große Funde → staunen, Tipps → verschmitzt, Erfolg → fröhlich (`YoumuArt.PoseFor`/`AvatarFor`, neue Moods `Surprised`, `Sly`).
- [x] **Stilles Deinstallieren:** zuerst QuietUninstallString, sonst Schalter je Installer-Typ (MSI, Inno, NSIS per exe-Kennung, Burn, Squirrel, InstallShield), zuletzt winget `--silent`.
  - Danach werden Exit-Code, Kindprozesse, Uninstall-Eintrag und exe geprüft. Ist noch etwas da, gibt es einen Fehler statt „erledigt“ (Google Play Games).
- [x] **Schutzliste** (`Get-ProtectReason`): Laufzeiten, Treiber- und Hersteller-Tools, Apple-Dienste, JDK, Git usw. werden nie zum Löschen vorgeschlagen.
  - Was zum Deinstallieren vorgeschlagen wird, fehlt in den Updates und in „Alle aktualisieren“ (`RemoveSuggest`).
- [x] **Taskleiste** zeigt den Fortschritt (ITaskbarList3): normal, gelb bei Verzögerung, Fehler oder Überspringen, rot beim Abbruch.
- [x] **Update-Erklärung:** Die neue Version ersetzt die alte, Daten bleiben erhalten. Bei JDK, Python und .NET bleibt die alte Version daneben stehen.
- [x] **Umzug:** Verknüpfung nur bei Quelle Desktop. Der Vorschlag nennt Von, Nach und Grund, der Bericht ebenso. Undo funktioniert mit und ohne .lnk.
  - Ursache für die Desktop-Verknüpfungen: Der Speicher-Plan suchte bei knappem C: große Dateien im ganzen Profil. Desktop-Elemente, die in den letzten 30 Tagen geändert wurden, sind jetzt ausgenommen.
- [x] **Neues App-Icon:** Im Repo ein Neon-Kristall mit Pfeilen; mit Nutzerbild das Gesicht groß mit Neon-Ring. Wird für Fenster und Taskleiste gesetzt.
- [x] **Zeitschätzung beim Umsetzen:** Startwerte je Fix-Art (winget 45 s je Paket, Windows Update 10 min, SFC/DISM 15 min …), dazu `expectMs` der Engine in `@S`.
  - Gemessene Dauern werden gelernt (timings.json). Restzeit und Prozent laufen gewichtet nach Dauer und passen sich an echt/erwartet an; 100 % erst am Ende. Die Gesamtdauer steht vor dem Start im Bestätigungsdialog.
- [x] **Update-Fehler mit Grund:** winget-Codes werden in Klartext übersetzt; jedes Paket bei „Alle aktualisieren“ einzeln.
  - Das „!“ ist richtig eingerückt, der Grund steht in einer zweiten Zeile. Neuer Bericht (`ReportDialog`, auch als `reports\umsetzen-*.txt`) mit „Lösung suchen“ (Bing-Suchlink).
- [x] **Sprechblasen** wachsen mit, brechen um und kürzen notfalls mit „…“ (oben rechts und unten links). In der Fortschrittszeile ist Platz für Balken und Zeit reserviert, lange Namen enden mit „…“.
- [x] **Treiberanalyse:** echte Geräte (Grafik, Netzwerk, Audio, Chipsatz …) mit Version und Datum.
  - Veraltet (älter als 12 Monate, GPU 6) → Fund je Hersteller mit Herstellerseite bzw. Suchlink, Installation über Windows Update.
- [x] **Wieder gemeldete Punkte:**
  - Widgets: Windows 26H2 löscht die Richtlinie `Dsh\AllowNewsAndInterests` wieder. Prüfung und Fix nutzen jetzt `TaskbarDa`.
  - Speicherintegrität: Die Prüfung las den Laufzeitwert. Jetzt zählt auch der eingestellte Wert, und `pending.json` führt den Punkt als „Wartet auf Neustart“.
  - Registry-Fixes lesen den Wert nach dem Schreiben zurück.
- [x] **Überspringen und Leerlauf:** Knopf „Überspringen“ (`skip.flag`). Die Engine erkennt selbst „keine Aktivität“ (CPU/IO des Prozessbaums, bei Windows Update auch der Systemdienste), Grenze 180–300 s, und überspringt mit Meldung. `@P`-Zwischenstände.
- [x] **Prozent und Blasen:** Die Blase oben rechts zeigt den aktuellen Punkt. Die Blase unten links meldet alle 10 s den Stand („Punkt 12 von 40 · Windows Update läuft seit 4 min – normal bis etwa 15 min“).
- Protokoll Engine → App: `@S|i|limit|expectMs`, `@E|i|ms|st|grund` (st: ok, err, timeout, skip, reboot), `@P|i|text`; fixresults mit `reboot`, `url`, `from`, `to`, `skipped`, `packages`.
- Review-Korrekturen: vertauschte Tupel in `BeginFix`, `@P` übersprungener Schritte ignoriert, keine Leerlauf-Erkennung bei Virenscan und Wiederherstellungspunkt, Formatfehler bei Update-Titeln mit `{}`, falscher Alarm „Deinstaller fehlt“.
- Test: Scan ohne Admin in 1:09 min ohne Hänger; Screenshots per PrintWindow geprüft (Scan, Übersicht, Aufgaben, Bericht).
  - Engine-Tests im Scratch-Ordner: Überspringen, Leerlauf, Deinstaller-Warten, pending.json, winget-Gründe.
  - Umsetzen mit Admin wurde nicht automatisch getestet (Prüfliste an den Nutzer).
- Offen:
  - Die App zeigt das Feld `packages` noch nicht einzeln an; die Gründe stehen in der Meldung.
  - Ein übersprungenes Windows Update kann im Hintergrund weiterlaufen.
  - Ein übersprungener Umzug kann eine Teilkopie am Ziel lassen; das Original bleibt erhalten.

### Nachtrag Runde 4: Ziel für das Windows-Laufwerk

- [x] **Ziel 20 % frei auf C:** (mindestens 40 GB, bei kleinen Laufwerken höchstens 30 %), `$script:SysFreeGoal` in `layout.ps1`. Unter 15–20 % werden SSDs langsamer und Windows-Updates können scheitern.
- [x] **Speicher-Plan arbeitet auf das Ziel hin**, in dieser Reihenfolge:
  1. Spiele vom Windows-Laufwerk (immer).
  2. Hängende Steam-Downloads.
  3. Große Einzeldateien, bis das Ziel erreicht ist; Brocken ab 10 GB immer (`$script:BigAlwaysMove`).
  4. Ganze Benutzerordner nur, wenn es danach noch nicht reicht.
- [x] Der Plan zeigt den Stand jetzt, nach dem Plan und das Ziel („C: kommt auf 24 % frei (Ziel 20 %)“) und nennt weitere Möglichkeiten, falls es nicht reicht. Liegt C: unter dem Ziel und gibt es nichts zu verschieben, kommt ein eigener Fund mit Tipps.
- Grundsatz: Windows und normale Programme bleiben auf C:, Spiele und große Datenmengen kommen auf andere Laufwerke.

### Nachtrag Runde 4: Rückmeldungen nach dem zweiten Lauf

- [x] **„Keine Aktivität“ bei Datenmüll war ein Fehlalarm.**
  - Die Leerlauf-Erkennung misst CPU und Festplattenzugriffe des eigenen Prozessbaums, nicht den Fortschritt.
  - Datenmüll wartet auf die DISM-Analyse des Komponentenspeichers, und die arbeitet im Windows-Dienst (TiWorker/TrustedInstaller). Diese Prozesse zählen jetzt mit, die Grenze liegt dort bei 5 min. Die Meldung heißt jetzt „Seit N min kein Rechen- oder Festplattenzugriff messbar“.
- [x] **Übersprungen vs. erledigt:** Ein übersprungener Schritt zeigt ⏭ und „übersprungen“, ein Haken heißt fertig.
- [x] **„Nie gestartet seit <Datum>“:** Das Datum ist die Windows-Installation, also der Anfang der Startprotokolle (Prefetch). Neu:
  - Wurde Prefetch geleert (z. B. von Reinigungsprogrammen), zählt der älteste vorhandene Eintrag.
  - „Nie gestartet“ gibt es nur, wenn die Protokolle mindestens 180 Tage zurückreichen.
  - Lange exe-Namen werden erkannt (Prefetch kürzt sie auf 29 Zeichen), die Suche reicht drei Ordnerebenen tief.
  - Die Erklärung steht im Fund.
- [x] **Treiber:** Je Gerät Version, Datum und Alter. Erklärt wird, was das Treiberdatum bedeutet und wann sich ein Update lohnt. Dazu Links zur Herstellerseite (`Get-DriverLinks`) bzw. zur Board-Supportseite, sonst Websuche.
- [x] **Mainboard/BIOS:**
  - Board, Revision und BIOS-Version mit Datum kommen aus WMI (`Get-BoardText`).
  - Ist die Revision unbekannt, steht im Fund, wo man sie findet.
  - Hersteller-Suchlink mit dem Produktnamen statt einer leeren Seite.
  - Es gibt nur noch einen BIOS-Fund.
- [x] **Update-Fehler:** kurze deutsche Ursache und Lösung statt roher winget-Texte (`Get-WingetReason`, `Get-InstallerCodeText`, auch MSI-Codes). Die App bricht Gründe vollständig um, nie „…“.
