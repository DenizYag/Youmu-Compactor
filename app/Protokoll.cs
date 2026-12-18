using System.Text;
using System.Text.RegularExpressions;

namespace YoumuCompactor;

/// Fehlerprotokoll der App (app.log im Arbeitsordner): eine Zeile je Fehler mit Ort, Fehlertyp und bereinigtem Text.
/// Wirft nie; Benutzer- und Laufwerkspfade werden nicht mitgeschrieben.
static class Protokoll
{
    // shortcut: bei Überschreitung wird die Datei neu begonnen, statt zu kürzen; reicht, solange es nur Fehlerzeilen sind
    const long MaxBytes = 512 * 1024;
    const int MaxTextLaenge = 300;
    static readonly object Sperre = new();

    static readonly Regex PfadInAnfuehrung = new(@"'[A-Za-z]:\\[^']*'", RegexOptions.Compiled);
    static readonly Regex Pfad = new(@"[A-Za-z]:\\[^\s""'<>|]*|\\\\[^\s""'<>|]+", RegexOptions.Compiled);

    public static void Fehler(string ort, Exception ex) => Schreibe(AppPaths.In("app.log"), ort, ex);

    /// Schreibt in eine beliebige Datei (für Tests); verschluckt Schreibfehler absichtlich.
    internal static void Schreibe(string datei, string ort, Exception ex)
    {
        try
        {
            var zeile = Zeile(ort, ex);
            lock (Sperre)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(datei)!);
                if (File.Exists(datei) && new FileInfo(datei).Length > MaxBytes) File.Delete(datei);
                File.AppendAllText(datei, zeile + "\r\n", new UTF8Encoding(false));
            }
        }
        catch (Exception e) { System.Diagnostics.Debug.WriteLine("Protokoll nicht schreibbar: " + e.GetType().Name); }   // das Protokoll darf die App nie stören
    }

    internal static string Zeile(string ort, Exception ex)
    {
        var text = ex == null ? "" : OhnePfade(ex.Message);
        var typ = ex?.GetType().Name ?? "-";
        return $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {ort}  {typ}: {text}";
    }

    /// Ersetzt Pfade und den Windows-Benutzernamen; macht den Text einzeilig und kurz.
    internal static string OhnePfade(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        text = PfadInAnfuehrung.Replace(text, "'<Pfad>'");
        text = Pfad.Replace(text, "<Pfad>");
        var nutzer = Environment.UserName;
        if (nutzer.Length >= 3) text = Regex.Replace(text, Regex.Escape(nutzer), "<Benutzer>", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"\s+", " ").Trim();
        return text.Length > MaxTextLaenge ? text[..MaxTextLaenge] + "…" : text;
    }
}
