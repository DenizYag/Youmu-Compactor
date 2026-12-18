using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace YoumuCompactor;

/// Datensätze aus report.json / fixresults.json.
record FixItem(string Id, string Label, bool Admin, string Risk, bool Confirm, string Note, bool Available);
record Finding(string Cat, string Id, string Title, string Sev, string Detail, string Rec, List<FixItem> Fixes, long Bytes)
{
    public string Kind { get; init; } = "info";
    public bool DefOff { get; init; }
    public string Group { get; init; } = "";
    public string STitle { get; init; } = "";
    public string SWhy { get; init; } = "";
    public string Todo { get; init; } = "";
    public string Pick { get; init; } = "";
    public bool Ready { get; init; }
    /// Optional: Pfad zu exe/ico/Ordner, dessen echtes Symbol in der Aufgabenliste gezeigt wird.
    public string Icon { get; init; } = "";
    /// Optional: kurzer Untertitel (was passiert), getrennt vom »Warum«.
    public string Sub { get; init; } = "";
    /// Fix ist erledigt, wirkt aber erst nach einem Neustart (pending.json, Fund 14).
    public bool Pending { get; init; }
}
/// Ergebnis je Fix-Id aus fixresults.json; neuere Felder sind optional.
record FixResult(bool Ok, string Msg)
{
    public bool Reboot { get; init; }
    public bool Skipped { get; init; }
    /// Wegen »Vorgang stoppen« nie gestartet (Skipped ist dann auch gesetzt).
    public bool Gestoppt { get; init; }
    /// Hinweis trotz Erfolg, z. B. liegen gebliebene Reste.
    public string Hinweis { get; init; } = "";
    public string Url { get; init; } = "";
    public string From { get; init; } = "";
    public string To { get; init; } = "";
}

/// Ausgang eines Schritts beim Umsetzen – Grundlage für Bericht und Fertig-Dialog.
class FixOutcome
{
    public string Id = "", Title = "", State = "ok", Msg = "", Url = "", From = "", To = "";
    public double Ms;
}

/// Gemeinsame Pfade. Mit Adminrechten liegt der Arbeitsordner unter %ProgramData%\YoumuCompactor\<Benutzer-SID> und ist nur für
/// Administratoren beschreibbar: Die erhöhte Engine führt Skripte und Aufträge aus diesem Ordner aus, ein normales Programm
/// des Nutzers darf sie nicht ändern können. Ohne Adminrechte bleibt es %LOCALAPPDATA%\YoumuCompactor (dort wird nichts erhöht).
static class AppPaths
{
    const string Ordnername = "YoumuCompactor";
    const string UebernahmeMarke = "uebernommen.txt";
    // pending.json (nur Fix-Ids, die die Engine als „wartet auf Neustart“ anzeigt, nie ausführt) und stress-last.json (nur Anzeige)
    static readonly string[] UebernommeneDateien = { "keep.json", "timings.json", "leaves.off", "pending.json", "stress-last.json" };
    // Alles, womit ein Nutzer ohne Adminrechte Dateien ändern, anlegen oder Rechte umstellen könnte.
    const FileSystemRights Schreibrechte = FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.WriteExtendedAttributes
        | FileSystemRights.WriteAttributes | FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles
        | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;

    static readonly SecurityIdentifier Admins = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    static readonly SecurityIdentifier SystemKonto = new(WellKnownSidType.LocalSystemSid, null);
    static readonly SecurityIdentifier AlleBenutzer = new(WellKnownSidType.BuiltinUsersSid, null);

    static string AltOrdner => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Ordnername);
    /// Rückgängig-Liste einer älteren Version: wird nur angezeigt, nie ausgeführt (siehe Uebernehmen). Null, wenn es keine eigene gibt.
    public static string AlteUndoDatei => WorkDir == AltOrdner ? null : Path.Combine(AltOrdner, "undo.json");
    static string ProgrammDaten => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Ordnername);

    public static readonly string WorkDir = Waehle(Program.IsAdmin, AltOrdner, ProgrammDaten, WindowsIdentity.GetCurrent().User!.Value);
    public static string In(string name) => Path.Combine(WorkDir, name);
    /// Eigene Maskottchen-Bilder legt der Nutzer selbst ab, daher immer im eigenen, beschreibbaren Ordner (nur gelesen).
    public static string BilderDir => AltOrdner;

    /// Ordnerwahl je Rechtestufe (rein rechnend, damit testbar).
    internal static string Waehle(bool admin, string lokalerOrdner, string programmDatenOrdner, string benutzerSid)
        => admin ? Path.Combine(programmDatenOrdner, benutzerSid) : lokalerOrdner;

    /// Legt den geschützten Arbeitsordner an, stellt seine Rechte richtig und übernimmt einmalig den alten Stand.
    /// Muss laufen, bevor irgendetwas (auch das Protokoll) in den Ordner schreibt. Wirft, wenn der Ordner nicht sicher nutzbar ist.
    public static void Vorbereiten()
    {
        if (!Program.IsAdmin) return;
        var ich = WindowsIdentity.GetCurrent().User!;
        var vertraute = VertrauteBesitzer(ich, OhneRechtetrennung());
        Sichern(ProgrammDaten, AlleBenutzer, vertraute, Admins);   // der Oberordner darf ebenfalls nur von Admins verändert werden, sonst ließe sich der Unterordner austauschen
        Sichern(WorkDir, ich, vertraute, Admins);
        Uebernehmen(AltOrdner, WorkDir, t => Protokoll.Fehler("Übernahme", new InvalidDataException(t)));
    }

    /// Vertraute Besitzer: Admins und SYSTEM. Das eigene Konto nur, wenn es keine Trennung zwischen normalem und erhöhtem Prozess gibt
    /// (Benutzerkontensteuerung aus oder eingebauter Administrator): sonst könnte ein normales Programm desselben Benutzers den Ordner vorab anlegen.
    internal static SecurityIdentifier[] VertrauteBesitzer(SecurityIdentifier ich, bool ohneRechtetrennung)
        => ohneRechtetrennung ? new[] { Admins, SystemKonto, ich } : new[] { Admins, SystemKonto };

    /// Token-Typ 1 = »Default«: keine verknüpfte zweite Fassung des Tokens, also keine Trennung durch die Benutzerkontensteuerung.
    static bool OhneRechtetrennung()
    {
        using var id = WindowsIdentity.GetCurrent(TokenAccessLevels.Query);
        var buf = Marshal.AllocHGlobal(4);
        try { return GetTokenInformation(id.Token, 18 /* TokenElevationType */, buf, 4, out _) && Marshal.ReadInt32(buf) == 1; }
        finally { Marshal.FreeHGlobal(buf); }
    }

    [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetTokenInformation(IntPtr token, int klasse, IntPtr daten, int laenge, out int benoetigt);

    /// Ordner mit Rechten anlegen (Vererbung aus, Admins und SYSTEM alles, der Leser nur lesen) und bei jedem Start prüfen und richtigstellen.
    /// Gehört ein vorhandener Ordner jemand anderem als den vertrauten Besitzern, wird nichts davon benutzt.
    /// Legt die App den Ordner an, setzt sie den Besitzer ausdrücklich (sonst wäre es bei abgeschalteter Benutzerkontensteuerung das Benutzerkonto).
    internal static void Sichern(string ordner, SecurityIdentifier leser, SecurityIdentifier[] vertrauteBesitzer, SecurityIdentifier neuerBesitzer = null)
    {
        var info = new DirectoryInfo(ordner);
        if (!info.Exists) info.Create(SollRechte(leser, neuerBesitzer));   // Rechte schon beim Anlegen, damit es kein offenes Zeitfenster gibt
        info = new DirectoryInfo(ordner);
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0) throw new UnauthorizedAccessException("Der Arbeitsordner ist eine Verknüpfung.");
        var sec = info.GetAccessControl();
        if (sec.GetOwner(typeof(SecurityIdentifier)) is not SecurityIdentifier besitzer || !vertrauteBesitzer.Contains(besitzer))
            throw new UnauthorizedAccessException("Der Arbeitsordner gehört keinem Administrator.");
        if (!RechteStimmen(sec)) info.SetAccessControl(SollRechte(leser));
    }

    internal static DirectorySecurity SollRechte(SecurityIdentifier leser, SecurityIdentifier besitzer = null)
    {
        var sec = new DirectorySecurity();
        if (besitzer != null) sec.SetOwner(besitzer);
        sec.SetAccessRuleProtection(true, false);
        foreach (var (sid, rechte) in new[] { (Admins, FileSystemRights.FullControl), (SystemKonto, FileSystemRights.FullControl), (leser, FileSystemRights.ReadAndExecute) })
            sec.AddAccessRule(new FileSystemAccessRule(sid, rechte, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        return sec;
    }

    /// Stimmt es: nicht geerbt, und außer Admins und SYSTEM darf niemand etwas schreiben, anlegen, löschen oder Rechte ändern?
    internal static bool RechteStimmen(DirectorySecurity sec)
    {
        if (!sec.AreAccessRulesProtected) return false;
        foreach (FileSystemAccessRule r in sec.GetAccessRules(true, true, typeof(SecurityIdentifier)))
        {
            var sid = (SecurityIdentifier)r.IdentityReference;
            if (r.AccessControlType == AccessControlType.Allow && !sid.Equals(Admins) && !sid.Equals(SystemKonto) && (r.FileSystemRights & Schreibrechte) != 0) return false;
        }
        return true;
    }

    /// Einmalige Übernahme aus dem alten Ordner (Verlauf, Merkliste, Zeiten, letzter Belastungstest). Der alte Ordner bleibt unverändert.
    /// Die Rückgängig-Liste wird bewusst NICHT übernommen: Der alte Ordner ist für jedes Programm des Nutzers beschreibbar, und die erhöhte
    /// Engine würde die Einträge beim Rückgängig ausführen (Registry, Dienste, Löschen). Verknüpfungen im alten Ordner werden übersprungen,
    /// damit niemand fremde Dateien in den lesbaren Ordner umleiten kann. Ein Fehler bei einer Datei verhindert weder den Start noch den Rest.
    internal static void Uebernehmen(string alt, string neu, Action<string> melde)
    {
        var marke = Path.Combine(neu, UebernahmeMarke);
        if (File.Exists(marke) || !Directory.Exists(alt) || Verknuepfung(alt)) return;
        foreach (var name in UebernommeneDateien) Versuche(name, () => KopiereDatei(Path.Combine(alt, name), Path.Combine(neu, name)), melde);
        Versuche("reports", () => BerichteKopieren(Path.Combine(alt, "reports"), Path.Combine(neu, "reports"), melde), melde);
        Versuche("undo.json", () => { var n = ZaehleUndoEintraege(Path.Combine(alt, "undo.json")); if (n != 0) melde($"undo.json aus dem alten Ordner nicht übernommen ({(n < 0 ? "nicht lesbar" : n + " Einträge")})"); }, melde);
        Versuche(UebernahmeMarke, () => File.WriteAllText(marke, "Verlauf aus dem alten Ordner übernommen.", new UTF8Encoding(false)), melde);
    }

    static void Versuche(string was, Action aktion, Action<string> melde)
    {
        try { aktion(); }
        catch (Exception ex) { melde($"{was} nicht übernommen: {ex.GetType().Name}"); }
    }

    static bool Verknuepfung(string pfad) => (File.GetAttributes(pfad) & FileAttributes.ReparsePoint) != 0;

    static void KopiereDatei(string von, string nach)
    {
        if (File.Exists(von) && !Verknuepfung(von)) File.Copy(von, nach, true);
    }

    static void BerichteKopieren(string von, string nach, Action<string> melde)
    {
        if (!Directory.Exists(von) || Verknuepfung(von)) return;
        Directory.CreateDirectory(nach);
        foreach (var f in Directory.GetFiles(von)) Versuche("Bericht", () => KopiereDatei(f, Path.Combine(nach, Path.GetFileName(f))), melde);
    }

    /// Anzahl der Einträge (0 = Datei fehlt oder leer, -1 = nicht lesbar), nur zum Protokollieren.
    static int ZaehleUndoEintraege(string datei)
    {
        if (!File.Exists(datei) || Verknuepfung(datei)) return 0;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(datei, Encoding.UTF8));
            return doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.GetArrayLength() : 1;
        }
        catch (JsonException) { return -1; }
    }
}

/// Fortschritt im Taskleisten-Symbol (ITaskbarList3).
static class Taskbar
{
    public enum State { None = 0, Indeterminate = 1, Normal = 2, Error = 4, Paused = 8 }

    [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf"),
     System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
    interface ITaskbarList3
    {
        // ITaskbarList
        void HrInit();
        void AddTab(IntPtr hwnd);
        void DeleteTab(IntPtr hwnd);
        void ActivateTab(IntPtr hwnd);
        void SetActiveAlt(IntPtr hwnd);
        // ITaskbarList2
        void MarkFullscreenWindow(IntPtr hwnd, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] bool fullscreen);
        // ITaskbarList3 (nur die ersten beiden Methoden werden gebraucht)
        void SetProgressValue(IntPtr hwnd, ulong completed, ulong total);
        void SetProgressState(IntPtr hwnd, State state);
    }

    [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("56FDF344-FD6D-11d0-958A-006097C9A090")]
    class TaskbarInstance { }

    static ITaskbarList3 tb;
    static bool failed;
    static State last = (State)(-1);

    static ITaskbarList3 Get()
    {
        if (tb != null || failed) return tb;
        try { tb = (ITaskbarList3)new TaskbarInstance(); tb.HrInit(); }
        catch (Exception ex) { Protokoll.Fehler("Taskleiste: Anbindung", ex); failed = true; tb = null; }
        return tb;
    }

    /// pct 0–1; bei State.None wird der Balken entfernt.
    public static void Set(IntPtr hwnd, State state, double pct = 0)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            var t = Get(); if (t == null) return;
            if (state != last) { t.SetProgressState(hwnd, state); last = state; }
            if (state is State.Normal or State.Error or State.Paused) t.SetProgressValue(hwnd, (ulong)Math.Clamp(pct * 1000, 0, 1000), 1000);
        }
        catch (Exception ex) { Protokoll.Fehler("Taskleiste: Fortschritt", ex); failed = true; tb = null; }
    }
}
