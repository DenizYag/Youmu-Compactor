<p align="center"><img src="app/app.png" width="96" alt="Kiri"></p>

# Youmu Compactor

Ein Windows-Tool, das deinen PC durchcheckt und aufräumt – ohne dass du Ahnung von PCs haben musst.

Ein Scan, dann sagt dir das Tool in normalen Worten, was los ist:
so viel Müll, so viele falsch abgelegte Dateien, so viele veraltete Programme und Treiber.
Ein Klick auf **Probleme beheben**, und es erledigt den Rest. Was es nicht selbst kann, erklärt es dir Schritt für Schritt.

Kiri, der kleine Gartengeist unten links, gibt dir dabei Tipps.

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

## Lizenz

[PolyForm Noncommercial 1.0.0](LICENSE) – privat nutzen und anpassen ja, verkaufen oder als eigenes ausgeben nein.

Der Name ist eine kleine Hommage an Touhou Project. Kiri ist eine eigene Figur; das Projekt hat nichts mit Team Shanghai Alice zu tun.
