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
}
record FixResult(bool Ok, string Msg);

/// Gemeinsame Pfade (%LOCALAPPDATA%\YoumuCompactor).
static class AppPaths
{
    public static readonly string WorkDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "YoumuCompactor");
    public static string In(string name) => Path.Combine(WorkDir, name);
}
