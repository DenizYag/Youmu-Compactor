<p align="center"><img src="docs/youmu-icon.png" width="96" alt="Youmu Compactor"></p>

# Youmu Compactor

Ein Windows-Tool, das deinen PC durchcheckt und aufräumt – ohne dass du Ahnung von PCs haben musst.

Ein Scan (etwa 1–2 Minuten), dann sagt dir das Tool in normalen Worten, was los ist:
so viel Müll, so viele falsch abgelegte Dateien, so viele veraltete Programme und Treiber.
Ein Klick auf **Probleme beheben**, und es erledigt den Rest. Was es nicht selbst kann, erklärt es dir Schritt für Schritt – mit Link zur richtigen Seite.

Eine kleine Chibi-Youmu unten links begleitet dich per Sprechblase: Sie staunt bei großen Funden, grinst bei Tipps und freut sich, wenn alles erledigt ist.

## Was es macht

- **Aufräumen** – Temp-Dateien, Caches, Browser-Reste, alte Installer, Papierkorb. Cookies nur, wenn du sie anhakst.
- **Speicher ordnen** – Ziel: mindestens 20 % frei auf C:. Windows und normale Programme bleiben auf C:, **Spiele und große Datenmengen** wandern aufs passende Laufwerk (NVMe/SSD für Spiele, Festplatte fürs Archiv). Der Speicher-Plan schlägt so lange vor, bis das Ziel erreicht ist, und zeigt vorher: von wo, nach wo, ob eine Verknüpfung bleibt. Spiele laufen danach ganz normal weiter.
- **Spiele** – länger als 3 Monate nicht gespielt → Deinstallieren empfohlen, sonst Verschieben. Du kannst jeweils das andere wählen.
- **Programme aktualisieren** – per winget, mit alter und neuer Version. Die alte Version wird ersetzt, deine Daten bleiben. Klappt ein Update nicht, steht dort warum und was zu tun ist, plus Suchlink.
- **Ungenutzte Programme** finden und still deinstallieren – mit Nachprüfung, ob sie wirklich weg sind. Wichtige Programme (Laufzeitumgebungen, Treiber- und Hersteller-Tools, Apple-Dienste, Git, JDK …) schlägt es nie zum Löschen vor.
- **Entschlacken** – Telemetrie, Werbe-Apps, Widgets, unnötige Dienste und Windows-Ballast aus.
- **Treiber & BIOS prüfen** – je Gerät Version, Datum und Alter, mit Erklärung, wann sich ein Update lohnt, und Link zum Hersteller. Beim Mainboard: Modell, Revision und BIOS-Version aus Windows, direkt zur Support-Seite.
- **Hardware prüfen** – RAM, Resizable BAR, XMP, Temperaturen (Live-Sensoren), Laufwerks-Gesundheit, mit Bewertung *optimal / gut / optimierbar / schlecht*.
- **Alles rückgängig machbar** – vorher wird ein Wiederherstellungspunkt gesetzt. Was erst nach einem Neustart wirkt, steht als „wartet auf Neustart“ da.

Du siehst vorher genau, was passiert, und kannst jeden Punkt abwählen. Aufgaben sind nach Kategorien sortiert, jede mit „alle auswählen“.

## Während es arbeitet

- Realistische Zeitschätzung, die aus echten Laufzeiten lernt, Fortschritt auch im Taskleisten-Symbol.
- Hängt etwas (z. B. Windows Update), merkt das Tool es selbst und überspringt es mit Meldung – oder du drückst **Überspringen**.
- Am Ende ein Bericht: was erledigt ist, was nicht geklappt hat (mit Grund und „Lösung suchen“), was verschoben wurde und was auf einen Neustart wartet.

## Starten

Windows 10/11, [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).

```
cd app
dotnet publish -c Release -o ../dist
```

Dann `dist/Youmu-Compactor.exe` starten (als Admin, damit alles geht; ohne Admin läuft es eingeschränkt).

Daten, Berichte und Protokolle liegen unter `%LOCALAPPDATA%\YoumuCompactor` (Scan-Berichte in `reports\`, Fehler in `crash.log`).

### Figur (optional)

Die Chibi-Bilder sind nicht im Repo (Fan-Art gehört ihren Zeichnern) – nur das kleine Icon oben. Ohne sie läuft alles, statt der Figur gibt es Kristall-Deko. Eigene freigestellte PNGs:

- beim Bauen eingebettet: `app/assets/youmu.png` (Hauptfigur), optional `youmu2.png`, `youmu-wow.png` (staunt), `youmu-hehe.png` (verschmitzt), `youmu-yes.png` (fröhlich)
- ohne Neubauen: `%LOCALAPPDATA%\YoumuCompactor\mascot.png` bzw. bis zu 8 weitere Bilder in `%LOCALAPPDATA%\YoumuCompactor\figuren\`

## Lizenz

[PolyForm Noncommercial 1.0.0](LICENSE) – privat nutzen und anpassen ja, verkaufen oder als eigenes ausgeben nein.

Fan-Projekt zu Touhou Project – nicht verbunden mit Team Shanghai Alice. Youmu Konpaku © ZUN / Team Shanghai Alice.
