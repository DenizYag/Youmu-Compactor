# Änderungen

## 3.1.1 (19.12.2026)

- Läuft ein Browser, Discord oder Spotify noch, fragt die App vor dem Aufräumen und schließt das Programm auf Wunsch.
- Was wegen eines laufenden Programms nicht gelöscht wurde, steht im Bericht unter „Übersprungen“ statt „Erledigt“.
- Die App schaltet die Speicherintegrität nicht mehr aus. Ist sie aus, rät sie zum Einschalten.

## 3.1.0 (18.12.2026)

Sicherheit
- Der Arbeitsordner liegt mit Administratorrechten unter `%ProgramData%\YoumuCompactor\<Benutzer-Kennung>`, nur Administratoren dürfen dort schreiben. Ohne Administrator bleibt es `%LOCALAPPDATA%\YoumuCompactor`.
- Beim ersten Start mit Administratorrechten werden Verlauf, Merkliste, Zeiten und Berichte aus dem alten Ordner übernommen. Die Rückgängig-Liste wird bewusst nicht übernommen; ihre Einträge bleiben sichtbar, zurücksetzen lassen sie sich nur mit der älteren Version.
- Fix-Kennungen werden nicht mehr als Programmtext eingebaut; Löschaufträge prüfen den Pfad (Löschschutz).
- Core Temp wird nur noch nach Zustimmung installiert.

Rückgängig
- Rückgängig gilt für Registry-Einstellungen, Dienste, geplante Aufgaben, Energieplan, Windows-Komponenten sowie verschobene Spiele und Dateien. Alles andere trägt im Bericht den Hinweis „Nicht über Rückgängig zurückholbar“.
- Vor Systemänderungen wird ein Wiederherstellungspunkt angelegt (Windows erlaubt einen je 24 Stunden).

Bedienung
- Tastaturbedienung für Knöpfe, Aufgabenliste und Fensterknöpfe, Esc schließt Fragen.
- Abbrechen fragt nach: Ein Scan endet sofort, Erledigen und Rückgängig stoppen nach dem laufenden Schritt (zweiter Klick: sofort). Erledigte Schritte bleiben erhalten.

Fehler und Anzeige
- Fehler bleiben stehen, bis sie behoben sind, mit Knopf zum Protokoll. Fehler der Engine und das Ergebnis von sfc werden angezeigt.
- Die winget-Ausgabe wird robuster gelesen (deutsche und mehrteilige Spaltenköpfe, Namen in anderen Schriften, Versionen mit Leerzeichen).
- Dialoge und Schrift passen sich kleinen Bildschirmen und der Skalierung an, nichts überlappt mehr. Animationen pausieren, solange das Fenster minimiert ist.
- Startbild ohne Scan: Die Sprechblase mit dem Willkommenstext sitzt jetzt in ihrer Karte statt daneben. Die kleinsten Schriften sind auf 9 pt angehoben.
- Knopf „Anleitung“ oben rechts und `Version: 3.1.0` unten rechts.

Verteilung
- Die fertige exe liegt im Hauptordner des Repositorys und zusätzlich unter GitHub Releases.
- Neu: Anleitung (`app\Anleitung.html`, in die exe eingebettet), Datenschutz- und Netzhinweise in der README, Testprojekt `tests`.
