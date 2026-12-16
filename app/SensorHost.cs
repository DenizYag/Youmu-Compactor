using System.Diagnostics;
using System.Runtime.InteropServices;
using PcOpt;

namespace YoumuCompactor;

/// Sorgt automatisch für eine CPU-Temperaturquelle: startet Core Temp unsichtbar im Hintergrund
/// (nur mit Adminrechten, ohne dessen Einstellungen zu ändern) und beendet es mit der App wieder.
static class SensorHost
{
    const string CoreTemp = @"C:\Program Files\Core Temp\Core Temp.exe";
    static Process started;
    public static string State { get; private set; } = "";

    public static bool HasCpuTemp()
    {
        try { return Sensors.Find(Sensors.Read(), "cputemp") != null; } catch { return false; }
    }

    public static void EnsureAsync() => Task.Run(Ensure);

    static void Ensure()
    {
        if (HasCpuTemp()) { State = "ok"; return; }
        if (Process.GetProcessesByName("Core Temp").Length > 0) { State = "ok"; return; }
        var exe = File.Exists(CoreTemp) ? CoreTemp : null;
        if (exe == null) { State = "missing"; return; }
        if (!Program.IsAdmin) { State = "needadmin"; return; }
        try
        {
            started = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Path.GetDirectoryName(exe)! });
            // Fenster (und evtl. Update-Hinweise) 15 s lang konsequent ausblenden
            var until = DateTime.Now.AddSeconds(15);
            while (DateTime.Now < until && started is { HasExited: false })
            {
                HideWindowsOf(started.Id);
                RemoveTrayIcons(started.Id);
                if (HasCpuTemp()) State = "ok";
                Thread.Sleep(150);
            }
            State = HasCpuTemp() ? "ok" : "failed";
            // Core Temp legt pro Kern ein Tray-Symbol an – die entfernen wir dauerhaft (nur bei unserer eigenen Instanz)
            while (started is { HasExited: false }) { RemoveTrayIcons(started.Id); HideWindowsOf(started.Id); Thread.Sleep(4000); }
        }
        catch { State = "failed"; }
    }

    public static void Shutdown()
    {
        try { if (started is { HasExited: false }) { RemoveTrayIcons(started.Id); started.Kill(); } } catch { }
    }

    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr p);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    delegate bool EnumProc(IntPtr h, IntPtr p);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct NOTIFYICONDATA
    {
        public uint cbSize; public IntPtr hWnd; public uint uID, uFlags, uCallbackMessage; public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState, dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags; public Guid guidItem; public IntPtr hBalloonIcon;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIcon(uint msg, ref NOTIFYICONDATA d);

    static void RemoveTrayIcons(int pid)
    {
        var wins = new List<IntPtr>();
        EnumWindows((h, _) => { GetWindowThreadProcessId(h, out var p); if (p == pid) wins.Add(h); return true; }, IntPtr.Zero);
        foreach (var h in wins)
            for (uint id = 0; id < 64; id++)
            {
                var d = new NOTIFYICONDATA { cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATA>(), hWnd = h, uID = id };
                Shell_NotifyIcon(2, ref d); // NIM_DELETE
            }
    }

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
