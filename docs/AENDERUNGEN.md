# Änderungen

## 3.1.0 (in Arbeit)

Sicherheit
- Der Arbeitsordner liegt mit Administratorrechten unter `%ProgramData%\YoumuCompactor\<Benutzer-Kennung>`, nur Administratoren dürfen dort schreiben. Ohne Administrator bleibt es `%LOCALAPPDATA%\YoumuCompactor`.
- Beim ersten Start mit Administratorrechten werden Verlauf, Merkliste, Zeiten und Berichte aus dem alten Ordner übernommen. Die Rückgängig-Liste wird bewusst nicht übernommen.
- Fix-Kennungen werden nicht mehr als Programmtext eingebaut; Löschaufträge prüfen den Pfad (Löschschutz).
- Core Temp wird nur noch nach Zustimmung installiert.

Rückgängig
- Rückgängig gilt für Registry-Einstellungen, Dienste, geplante Aufgaben, Energieplan, Windows-Komponenten sowie verschobene Spiele und Dateien. Alles andere trägt im Bericht den Hinweis „Nicht über Rückgängig zurückholbar“.
- Vor Systemänderungen wird ein Wiederherstellungspunkt angelegt (Windows erlaubt einen je 24 Stunden).

Bedienung
- Tastaturbedienung für Knöpfe, Aufgabenliste und Fensterknöpfe, Esc schließt Fragen.
- Abbrechen fragt nach: Ein Scan endet sofort, Erledigen und Rückgängig stoppen nach dem laufenden Schritt (zweiter Klick: sofort). Erledigte Schritte bleiben erhalten.

Verteilung
- Die exe liegt nicht mehr im Repository, sondern als Datei unter GitHub Releases.
- Neu: Anleitung (`app\Anleitung.html`, in die exe eingebettet), Datenschutz- und Netzhinweise in der README, Testprojekt `tests`.

Der Knopf „Anleitung“ in der App und die Versionsnummer 3.1.0 folgen mit dem Abschluss.
