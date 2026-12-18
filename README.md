<p align="center"><img src="docs/youmu-icon.png" width="96" alt="Youmu Compactor"></p>

# Youmu Compactor

Windows cleanup and tune-up tool for people who don't want to learn how their PC works.

Run a scan (1 to 2 minutes). You get a short list of what's wrong, in plain words. Click **Probleme beheben** and it fixes what it can. For the rest it tells you what to do and links the right page.

The UI is in German.

## What it does

- Deletes temp files, caches, old installers and the recycle bin. Browser cookies only if you tick them.
- Keeps at least 20 % of C: free. Windows and normal programs stay on C:. Games and large files get moved to another drive (games to the fastest SSD, archives to the HDD). Before anything moves you see from where, to where, and whether a shortcut is left behind.
- Games you haven't played in 3 months: suggests uninstalling. Everything else: suggests moving. You can pick the other option.
- Updates programs through winget and shows old and new version. If an update fails, it says why and what to try next.
- Finds programs you never use and uninstalls them silently, then checks they're actually gone. Runtimes, drivers, vendor tools, Git, JDK and similar are never suggested.
- Turns off telemetry, ad apps, widgets and unneeded services.
- Lists drivers with version, date and age, with a link to the vendor. Reads your mainboard model, revision and BIOS version and links the support page.
- Checks RAM, Resizable BAR, XMP, temperatures and drive health.
- Sets a Windows restore point before system changes. Only some changes can be undone from the app (settings, services, scheduled tasks, power plan, optional Windows features, moved games and files). Deleted files, uninstalled programs and updates are gone for good; the report marks them.

Core Temp (for the CPU temperature) is installed only if you agree. Nothing runs without your OK, and you can untick any item.

The whole app works with the keyboard. While it works you get a time estimate that learns from real runs, progress in the taskbar, and a **Überspringen** button and a **Abbrechen** button (a scan stops at once; fix and undo stop after the running step; finished steps stay done). If a step stops doing anything (Windows Update likes to do that), it gets skipped on its own. At the end there's a report with what failed and why.

## Download

Download [`Youmu-Compactor.exe`](../../raw/main/Youmu-Compactor.exe) and run it. It's also under [Releases](../../releases). Nothing to install, it works on any 64-bit Windows 10 or 11. It asks for admin rights on start.

Windows may show a SmartScreen warning because the exe isn't signed. Click **More info**, then **Run anyway**.

## Build

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```
cd app
dotnet publish -c Release -o ../dist
```

The ready-made exe sits in the repo root; after a change, replace it with the new build. The version comes from `<Version>` in `app/YoumuCompactor.csproj`.

Run `dist/Youmu-Compactor.exe` as admin. Without admin some checks are skipped.

Tests (xUnit; they never start a scan or a fix):

```
dotnet test tests --artifacts-path <temp folder>
```

### Where files go

- With admin rights: reports and logs in `%ProgramData%\YoumuCompactor\<user SID>`. Only administrators can write there, because the elevated engine runs its scripts from this folder.
- Without admin rights: `%LOCALAPPDATA%\YoumuCompactor`.
- Your own mascot images always stay in `%LOCALAPPDATA%\YoumuCompactor` (see below).

## Privacy and network access

No account, no telemetry, nothing is sent to the author. Reports stay on the PC; they list your installed programs and games.

- Scan: pings to your router, 1.1.1.1 and 8.8.8.8 (test packets only).
- Scan and fix: `winget` and Windows Update talk to Microsoft and the vendors.
- Only when you click a link: your browser opens a Bing search or a vendor page. The search text holds program, driver or hardware names.
- Only if you agree: Core Temp is installed through `winget` (package `ALCPU.CoreTemp`, its own license applies).

## Documentation

The German user guide is `app/Anleitung.html`; it is built into the exe. The change log is `docs/AENDERUNGEN.md`.

### Mascot images

The chibi art source files aren't in the repo because they belong to their artists (the exe has them built in). A build from source works without them and shows crystal decorations instead. To add your own transparent PNGs:

- before building: `app/assets/youmu.png`, optionally `youmu2.png`, `youmu-wow.png`, `youmu-hehe.png`, `youmu-yes.png`
- without rebuilding: `%LOCALAPPDATA%\YoumuCompactor\mascot.png`, plus up to 8 more in `%LOCALAPPDATA%\YoumuCompactor\figuren\`

## License

[PolyForm Noncommercial 1.0.0](LICENSE). Use and modify it privately. Don't sell it or pass it off as yours.

Touhou Project fan project, not affiliated with Team Shanghai Alice. Youmu Konpaku © ZUN / Team Shanghai Alice.
