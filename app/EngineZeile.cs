using System.Globalization;

namespace YoumuCompactor;

enum ZeilenArt
{
    Ignoriert,      // leer, oder eine Marke mit unbrauchbaren Feldern
    Schritte,       // @T|Name;Name;…  – Liste aller Schritte
    SchrittStart,   // @S|Index|Limit|Sekunden
    SchrittEnde,    // @E|Index|Sekunden|Zustand|Grund
    Zwischenstand,  // @P|Index|Text
    Fertig,         // @D
    Meldung,        // @L|Text
    Text            // alles andere, wird eingerückt ins Protokoll geschrieben
}

/// Eine Zeile der Engine-Ausgabe, ausgewertet (ohne Fenster). Die Marken (@T, @S, @E, @P, @D, @L) stehen so in engine\*.ps1.
sealed record EngineZeile(ZeilenArt Art)
{
    public const int StandardLimit = 600;

    public string[] Schritte { get; init; } = Array.Empty<string>();
    /// Nummer des Schritts; bei @S −1, wenn die Zeile keine gültige Nummer ≥ 0 trägt; bei @P −1, wenn die Nummer fehlt (ältere Engine).
    public int Index { get; init; } = -1;
    /// Zeitlimit des Schritts in Sekunden (@S); 0 = ohne Limit.
    public int Limit { get; init; } = StandardLimit;
    public double Sekunden { get; init; }
    /// Kleingeschrieben, ohne Leerraum (@E).
    public string Zustand { get; init; } = "";
    /// Grund (@E), Zwischenstand (@P), Meldung (@L) oder die ganze Zeile (Text).
    public string Text { get; init; } = "";

    public static EngineZeile Lesen(string zeile)
    {
        var p = zeile.Split('|');
        switch (p[0])
        {
            case "@T": return p.Length > 1 ? new(ZeilenArt.Schritte) { Schritte = p[1].Split(';') } : new(ZeilenArt.Ignoriert);
            case "@S":
                return new(ZeilenArt.SchrittStart)
                {
                    Limit = p.Length > 2 && int.TryParse(p[2], out var lim) ? lim : StandardLimit,
                    Index = p.Length > 1 && int.TryParse(p[1], out var s) && s >= 0 ? s : -1,
                    Sekunden = Zahl(p, 3)
                };
            case "@E":
                if (p.Length < 4 || !int.TryParse(p[1], out var i)) return new(ZeilenArt.Ignoriert);
                // ein »|« im Grund würde sonst als Feldtrenner gelten; es wird zu einem Leerzeichen
                return new(ZeilenArt.SchrittEnde) { Index = i, Sekunden = Zahl(p, 2), Zustand = p[3].Trim().ToLowerInvariant(), Text = p.Length > 4 ? string.Join(" ", p.Skip(4)) : "" };
            case "@P":
                // neu: @P|i|text; ältere Engine: @P|pct|text – beides landet als Zwischenstand beim laufenden Schritt
                return p.Length > 2 ? new(ZeilenArt.Zwischenstand) { Index = int.TryParse(p[1], out var pi) ? pi : -1, Text = string.Join("|", p.Skip(2)) } : new(ZeilenArt.Ignoriert);
            case "@D": return new(ZeilenArt.Fertig);
            case "@L": return new(ZeilenArt.Meldung) { Text = zeile.Length > 3 ? zeile[3..] : "" };
            default: return zeile.Trim().Length > 0 ? new(ZeilenArt.Text) { Text = zeile } : new(ZeilenArt.Ignoriert);
        }
    }

    static double Zahl(string[] a, int k) => a.Length > k && double.TryParse(a[k], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
}
