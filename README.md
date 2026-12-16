<p align="center"><img src="app/app.png" width="96" alt="Youmu Compactor"></p>

# Youmu Compactor

Ein Windows-Tool, das deinen PC durchcheckt und aufräumt – ohne dass du Ahnung von PCs haben musst.

Ein Scan, dann sagt dir das Tool in normalen Worten, was los ist:
so viel Müll, so viele falsch abgelegte Dateien, so viele veraltete Programme und Treiber.
Ein Klick auf **Probleme beheben**, und es erledigt den Rest. Was es nicht selbst kann, erklärt es dir Schritt für Schritt.

Eine kleine Chibi-Youmu unten links gibt dir dabei Tipps per Sprechblase.

## Was es macht

- **Aufräumen** – Temp-Dateien, Caches, alte Installer, Papierkorb
- **Speicher ordnen** – Spiele und Ordner aufs passende Laufwerk (SSD/HDD), C: bleibt frei. Spiele laufen danach ganz normal weiter.
- **Entschlacken** – Telemetrie, Werbe-Apps, unnötige Dienste und Windows-Ballast aus
- **Ungenutzte Programme** finden und still deinstallieren
- **Hardware & BIOS prüfen** – RAM, Resizable BAR, XMP, Temperaturen, Treiber – mit Bewertung *optimal / gut / optimierbar / schlecht* und was du tun kannst
- **Alles rückgängig machbar** – vorher wird ein Wiederherstellungspunkt gesetzt

Du siehst vorher genau, was passiert, und kannst jeden einzelnen Punkt abwählen.

## Starten

Windows 10/11, [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).

```
cd app
dotnet publish -c Release -o ../dist
```

Dann `dist/Youmu-Compactor.exe` starten (als Admin, damit alles geht).

Die Chibi-Figur ist nicht im Repo (Fan-Art gehört ihren Zeichnern). Leg ein eigenes freigestelltes PNG als `app/assets/youmu.png` ab (wird beim Bauen eingebettet) oder als `%LOCALAPPDATA%\YoumuCompactor\mascot.png`.

## Lizenz

[PolyForm Noncommercial 1.0.0](LICENSE) – privat nutzen und anpassen ja, verkaufen oder als eigenes ausgeben nein.

Fan-Projekt zu Touhou Project – nicht verbunden mit Team Shanghai Alice. Youmu Konpaku © ZUN / Team Shanghai Alice.
