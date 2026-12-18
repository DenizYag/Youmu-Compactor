using System.Text.Json;

namespace YoumuCompactor;

/// Inhalt einer report.json, fertig ausgewertet (ohne Oberfläche).
sealed record BerichtDaten(
    List<Finding> Funde, int Note, Dictionary<string, (string Name, int Score, int Issues)> Kategorien,
    DateTime Zeit, int Dauer, List<(string, string)> System, string PlanText, Dictionary<string, (string Title, string Why)> Gruppen);

/// Liest report.json und fixresults.json (reine Auswertung von Text, ohne Fenster und ohne Dateizugriff außer dem Verlauf).
static class Bericht
{
    /// Wertet report.json aus. Wirft bei kaputtem JSON oder fehlendem Block »scores«; der Aufrufer zeigt dann den alten Stand weiter.
    public static BerichtDaten Lesen(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        // PowerShell 5.1 macht aus Ein-Element-Arrays ein Objekt – Arr() fängt beides ab
        var funde = Arr(r, "findings").Select(Fund).ToList();
        var sc = r.GetProperty("scores");
        var kategorien = new Dictionary<string, (string Name, int Score, int Issues)>();
        if (sc.TryGetProperty("categories", out var cs) && cs.ValueKind == JsonValueKind.Object)
            foreach (var c in cs.EnumerateObject())
            {
                int issues = c.Value.TryGetProperty("counts", out var cn) ? new[] { "critical", "high", "medium", "low" }.Sum(k => Int(cn, k)) : 0;
                kategorien[c.Name] = (Str(c.Value, "name"), Int(c.Value, "score"), issues);
            }
        var sys = r.TryGetProperty("system", out var sy) ? sy : default;
        var systemzeilen = new List<(string, string)>
        {
            ("", Str(sys, "computer")), ("", Str(sys, "os")), ("", Str(sys, "cpu")), ("", Str(sys, "ram")), ("", Str(sys, "gpu")), ("", "läuft seit " + Str(sys, "uptime"))
        }.Where(x => x.Item2.Trim().Length > 0 && x.Item2 != "läuft seit ").ToList();
        var gruppen = new Dictionary<string, (string Title, string Why)>();
        if (r.TryGetProperty("groups", out var gr) && gr.ValueKind == JsonValueKind.Object)
            foreach (var gp in gr.EnumerateObject())
            {
                if (gp.Value.ValueKind != JsonValueKind.Array) continue;
                var a = gp.Value.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() ?? "" : "").ToArray();
                if (a.Length >= 2) gruppen[gp.Name] = (a[0], a[1]);
            }
        return new BerichtDaten(funde, Int(sc, "overall"), kategorien,
            DateTime.TryParse(Str(r, "time"), out var zeit) ? zeit : DateTime.Now, Int(r, "duration"), systemzeilen,
            funde.FirstOrDefault(f => f.Id == "plan")?.Detail.Replace("\n", "     ") ?? "", gruppen);
    }

    static Finding Fund(JsonElement f)
    {
        var fixes = Arr(f, "fixes").Select(x => new FixItem(Str(x, "id"), Str(x, "label"), Bool(x, "admin"), Str(x, "risk"), Bool(x, "confirm"), Str(x, "note"), Bool(x, "available"))).ToList();
        var sev = Str(f, "sev"); var kind = Str(f, "kind");
        var pick = Str(f, "pick");
        if (kind.Length == 0) // älterer Bericht ohne Klartext-Schicht
        {
            var p = fixes.FirstOrDefault(x => !x.Id.StartsWith("open:") && !x.Id.StartsWith("run:") && !x.Id.StartsWith("start-app:"));
            pick = p?.Id ?? "";
            kind = sev is "ok" or "info" ? "info" : p != null ? "ask" : "manual";
        }
        return new Finding(Str(f, "cat"), Str(f, "id"), Str(f, "title"), sev, Str(f, "detail"), Str(f, "rec"), fixes,
            f.TryGetProperty("bytes", out var b) && b.ValueKind == JsonValueKind.Number ? b.GetInt64() : 0)
        {
            Kind = kind, Group = Str(f, "group"), STitle = Str(f, "stitle") is { Length: > 0 } st ? st : Str(f, "title"),
            SWhy = Str(f, "swhy") is { Length: > 0 } sw ? sw : Str(f, "rec"), Todo = Str(f, "todo"), Pick = pick, DefOff = f.TryGetProperty("defoff", out var dof) && dof.ValueKind == JsonValueKind.True,
            Icon = Str(f, "icon"), Sub = Str(f, "sub"), Pending = Bool(f, "pending"),
            Ready = f.TryGetProperty("ready", out var rd) ? rd.ValueKind == JsonValueKind.True : fixes.Any(x => x.Id == pick && x.Available)
        };
    }

    /// Wertet fixresults.json aus (Ergebnis je Fix-Id). Wirft bei kaputtem JSON; fehlender Block »results« ergibt eine leere Liste.
    public static Dictionary<string, FixResult> LiesErgebnisse(string json)
    {
        var erg = new Dictionary<string, FixResult>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.TryGetProperty("results", out var res) && res.ValueKind == JsonValueKind.Object)
            foreach (var p in res.EnumerateObject())
                erg[p.Name] = new FixResult(Bool(p.Value, "ok"), Str(p.Value, "msg"))
                {
                    Reboot = Bool(p.Value, "reboot"), Skipped = Bool(p.Value, "skipped"), Gestoppt = Bool(p.Value, "stopped"), Hinweis = Str(p.Value, "note"),
                    Url = SafeUrl(Str(p.Value, "url")), From = Str(p.Value, "from"), To = Str(p.Value, "to")
                };
        return erg;
    }

    /// Noch offene Einträge einer Rückgängig-Liste aus einer älteren Version, nur zum Anzeigen. Der Ordner ist für jedes Programm beschreibbar:
    /// Verknüpfungen, übergroße und kaputte Dateien ergeben eine leere Liste.
    public static List<(string Zeit, string Text)> AlteAenderungen(string datei)
    {
        var leer = new List<(string, string)>();
        try
        {
            if (datei == null || !File.Exists(datei) || (File.GetAttributes(datei) & FileAttributes.ReparsePoint) != 0 || new FileInfo(datei).Length > 5 << 20) return leer;
            using var doc = JsonDocument.Parse(File.ReadAllText(datei, System.Text.Encoding.UTF8));
            var r = doc.RootElement;
            var alle = r.ValueKind == JsonValueKind.Array ? r.EnumerateArray().ToList() : new List<JsonElement> { r };
            return alle.Where(e => e.ValueKind == JsonValueKind.Object && !Bool(e, "undone") && Str(e, "label").Length > 0).Select(e => (Str(e, "time"), Str(e, "label"))).ToList();
        }
        catch (Exception ex) { Protokoll.Fehler("Alte Rückgängig-Liste lesen", ex); return leer; }
    }

    /// Gesamtnote aus einem alten Bericht (scan-*.json); wirft, wenn JSON oder Note fehlen.
    public static int Note(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("scores").GetProperty("overall").GetInt32();
    }

    /// Noten der letzten 10 Scans, älteste zuerst. Eine kaputte Datei wird übersprungen (und gemeldet), sie leert nicht den ganzen Verlauf.
    public static List<int> Verlauf(string ordner, Action<string, Exception> fehler) =>
        Directory.GetFiles(ordner, "scan-*.json").OrderByDescending(x => x).Take(10).Reverse()
            .Select(datei =>
            {
                try { return Note(File.ReadAllText(datei, System.Text.Encoding.UTF8)); }
                catch (Exception ex) { fehler("Verlauf: Bericht lesen", ex); return -1; }
            })
            .Where(v => v >= 0).ToList();

    public static string Str(JsonElement e, string p) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) ? v.ValueKind switch
    {
        JsonValueKind.String => v.GetString() ?? "",
        JsonValueKind.Null or JsonValueKind.Undefined => "",
        JsonValueKind.Array => string.Join("\n", v.EnumerateArray().Select(x => x.ToString())),
        _ => v.ToString()
    } : "";
    public static int Int(JsonElement e, string p) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : 0;
    public static bool Bool(JsonElement e, string p) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) && (v.ValueKind == JsonValueKind.True || v.ValueKind == JsonValueKind.String && v.GetString() is "true" or "True" or "1");
    /// Nur http(s)-Links öffnen (Suchlink aus fixresults.json).
    public static string SafeUrl(string u) => Uri.TryCreate(u?.Trim() ?? "", UriKind.Absolute, out var x) && (x.Scheme == Uri.UriSchemeHttps || x.Scheme == Uri.UriSchemeHttp) ? x.AbsoluteUri : "";
    public static IEnumerable<JsonElement> Arr(JsonElement e, string p) => e.TryGetProperty(p, out var v) ? v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().ToList() : v.ValueKind == JsonValueKind.Object ? new List<JsonElement> { v } : new List<JsonElement>() : new List<JsonElement>();
}
