using System.Diagnostics;
using System.Security.Principal;

namespace YoumuCompactor;

static class Program
{
    public static bool IsAdmin => new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    [STAThread]
    static void Main(string[] args)
    {
        // Icon aus dem Chibi-Gesicht (nur mit eingebettetem youmu.png): Youmu-Compactor --make-youmu-icon app\assets\youmu.ico
        if (args.Length == 2 && args[0] == "--make-youmu-icon")
        {
            if (!YoumuArt.Has) { Console.Error.WriteLine("youmu.png nicht eingebettet"); Environment.Exit(2); }
            IconArt.WriteIco(args[1], YoumuArt.RenderIcon); using var b = YoumuArt.RenderIcon(256); b.Save(Path.ChangeExtension(args[1], ".preview.png")); using var s16 = YoumuArt.RenderIcon(24); using var big = new Bitmap(s16, 96, 96); big.Save(Path.ChangeExtension(args[1], ".small.preview.png")); return; // Vorschau, überschreibt nie youmu.png
        }
        if (args.Length == 2 && args[0] == "--make-icon") { IconArt.WriteIco(args[1]); using var b = IconArt.Render(256); b.Save(Path.ChangeExtension(args[1], ".png")); return; }

        // Ohne Adminrechte einmal neu starten und nachfragen (ablehnen = eingeschränkter Modus)
        if (!IsAdmin && !args.Contains("--noadmin"))
        {
            try
            {
                Process.Start(new ProcessStartInfo(Environment.ProcessPath!, string.Join(" ", args.Append("--elevated").Select(a => a.Contains(' ') ? $"\"{a}\"" : a))) { UseShellExecute = true, Verb = "runas" });
                return;
            }
            catch (Exception ex) { Protokoll.Fehler("Start: Adminrechte abgelehnt", ex); }   // UAC abgelehnt → eingeschränkter Modus
        }

        // Arbeitsordner anlegen und sichern, bevor etwas hineingeschrieben wird (auch das Protokoll)
        var altFehler = AlteDatenUebernehmen();
        try { AppPaths.Vorbereiten(); }
        catch (Exception ex)
        {
            MessageBox.Show($"Der geschützte Arbeitsordner lässt sich nicht sicher anlegen ({ex.GetType().Name}).\n\nOrdner als Administrator löschen oder umbenennen: {Path.GetDirectoryName(AppPaths.WorkDir)}",
                "Youmu Compactor", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (altFehler != null) Protokoll.Fehler("Start: alte Daten übernehmen", altFehler);

        // Unbehandelte Fehler: in crash.log schreiben, kurz melden und weiterlaufen statt den Standard-Dialog zu zeigen
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ReportCrash(e.Exception, true);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => ReportCrash(e.ExceptionObject as Exception, false);
        TaskScheduler.UnobservedTaskException += (_, e) => { ReportCrash(e.Exception, false); e.SetObserved(); };

        ApplicationConfiguration.Initialize();
        Application.SetColorMode(SystemColorMode.Dark);
        var form = new MainForm();
        // Fenster-/Taskleisten-Icon direkt aus der eingebetteten .ico (alle Größen) statt nur 32 px aus der exe
        try { using var s = typeof(Program).Assembly.GetManifestResourceStream("app.ico"); if (s != null) form.Icon = new Icon(s); } catch (Exception ex) { Protokoll.Fehler("Start: Symbol", ex); }
        Application.Run(form);
    }

    /// Daten des früheren Programmnamens (PCOptimizer) einmalig in den Ordner YoumuCompactor kopieren; der Fehler wird zurückgegeben,
    /// weil das Protokoll erst nach dem Sichern des Arbeitsordners schreiben darf.
    static Exception? AlteDatenUebernehmen()
    {
        try
        {
            var la = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string oldDir = Path.Combine(la, "PCOptimizer"), newDir = Path.Combine(la, "YoumuCompactor");
            if (Directory.Exists(oldDir) && !Directory.Exists(newDir))
            {
                Directory.CreateDirectory(newDir);
                foreach (var f in Directory.GetFiles(oldDir, "*.json")) File.Copy(f, Path.Combine(newDir, Path.GetFileName(f)));
                if (Directory.Exists(Path.Combine(oldDir, "reports"))) { Directory.CreateDirectory(Path.Combine(newDir, "reports")); foreach (var f in Directory.GetFiles(Path.Combine(oldDir, "reports"))) File.Copy(f, Path.Combine(newDir, "reports", Path.GetFileName(f))); }
            }
            return null;
        }
        catch (Exception ex) { return ex; }
    }

    static int crashes;
    static void ReportCrash(Exception? ex, bool canContinue)
    {
        if (ex == null) return;
        try
        {
            Directory.CreateDirectory(AppPaths.WorkDir);
            File.AppendAllText(AppPaths.In("crash.log"), $"──── {DateTime.Now:yyyy-MM-dd HH:mm:ss}  {(canContinue ? "UI" : "Hintergrund")}\r\n{ex}\r\n\r\n");
        }
        catch (Exception e) { Protokoll.Fehler("Absturzbericht schreiben", e); }
        if (!canContinue || Interlocked.Increment(ref crashes) > 3) return; // nicht in eine Fehlerschleife aus Meldungen geraten
        try
        {
            MessageBox.Show($"Ein interner Fehler ist aufgetreten, die App läuft weiter.\n\n{ex.GetType().Name}: {ex.Message}\n\nDetails stehen in crash.log im Ordner {AppPaths.WorkDir}.",
                "Youmu Compactor", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (Exception e) { Protokoll.Fehler("Absturzmeldung anzeigen", e); }
    }
}
