using System.Diagnostics;
using System.Runtime.InteropServices;
using PcOpt;

namespace YoumuCompactor;

/// Sorgt automatisch für eine CPU-Temperaturquelle: startet Core Temp unsichtbar im Hintergrund
/// (nur mit Adminrechten, ohne dessen Einstellungen zu ändern) und beendet es mit der App wieder.
static class SensorHost
{
    static readonly object Sperre = new();
    static Process started;
    static bool laeuft, beendet;
    static volatile string state = "";
    public static string State => state;

    /// Installationsort von Core Temp; der Programme-Ordner kommt vom System, nicht fest aus "C:".
    internal static string CoreTempPfad(string programme) => Path.Combine(programme, "Core Temp", "Core Temp.exe");

    public static bool HasCpuTemp()
    {
        try { return Sensors.Find(Sensors.Read(), "cputemp") != null; }
        catch (Exception ex) { Protokoll.Fehler("SensorHost.HasCpuTemp", ex); return false; }
    }

    /// Startet höchstens einen Hintergrundlauf; weitere Aufrufe (z. B. nach der Installation) werden ignoriert, solange er läuft.
    public static void EnsureAsync()
    {
        lock (Sperre) { if (laeuft || beendet) return; laeuft = true; }
        Task.Run(() => { try { Ensure(); } finally { lock (Sperre) laeuft = false; } });
    }

    static void Ensure()
    {
        if (HasCpuTemp() || Process.GetProcessesByName("Core Temp").Length > 0) { state = "ok"; return; }
        var exe = CoreTempPfad(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        if (!File.Exists(exe)) { state = "missing"; return; }
        if (!Program.IsAdmin) { state = "needadmin"; return; }
        try
        {
            Process p;
            lock (Sperre)
            {
                if (beendet) return;
                p = started = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Path.GetDirectoryName(exe)! });
            }
            // Fenster (und evtl. Update-Hinweise) 15 s lang ausblenden; das Tray-Symbol bleibt, wie vom Hersteller vorgesehen
            var until = DateTime.Now.AddSeconds(15);
            while (DateTime.Now < until && !p.HasExited)
            {
                HideWindowsOf(p.Id);
                if (HasCpuTemp()) state = "ok";   // sofort melden, aber das Fenster weiter die vollen 15 s ausblenden
                Thread.Sleep(150);
            }
            state = HasCpuTemp() ? "ok" : "failed";
            p.WaitForExit();   // Hintergrundlauf endet mit Core Temp; Shutdown beendet es mit der App
        }
        catch (Exception ex) { state = "failed"; Protokoll.Fehler("SensorHost.Ensure", ex); }
    }

    public static void Shutdown()
    {
        lock (Sperre) beendet = true;
        try { if (started is { HasExited: false }) started.Kill(); }
        catch (Exception ex) { Protokoll.Fehler("SensorHost.Shutdown", ex); }
    }

    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr p);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    delegate bool EnumProc(IntPtr h, IntPtr p);

    static void HideWindowsOf(int pid)
    {
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out var p);
            if (p == pid && IsWindowVisible(h)) ShowWindow(h, 0);
            return true;
        }, IntPtr.Zero);
    }
}
