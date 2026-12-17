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

/// Gemeinsame Pfade (%LOCALAPPDATA%\YoumuCompactor).
static class AppPaths
{
    public static readonly string WorkDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "YoumuCompactor");
    public static string In(string name) => Path.Combine(WorkDir, name);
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
        catch { failed = true; tb = null; }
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
        catch { failed = true; tb = null; }
    }
}
