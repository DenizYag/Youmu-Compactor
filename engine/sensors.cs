// Liest Hardware-Sensoren aus dem Shared Memory von HWiNFO und Core Temp.
// Absichtlich in C# 5 geschrieben: wird sowohl von der Engine (PowerShell 5.1, Add-Type)
// als auch von der App (.NET 10) kompiliert.
using System;
using System.Collections.Generic;
using System.IO.MemoryMappedFiles;
using System.Text;

namespace PcOpt
{
    public class SensorValue
    {
        public string Source;   // HWiNFO, Core Temp
        public string Group;    // Sensorname (z. B. "CPU [#0]: AMD Ryzen …")
        public string Label;    // Messwert (z. B. "CPU (Tctl/Tdie)")
        public string Unit;
        public string Type;     // temp, volt, fan, current, power, clock, usage, other
        public string Kind;     // cputemp, gputemp, gpuhotspot, disktemp, cpuload, cpuclock, cpupower, cpufan oder leer
        public double Value, Min, Max;
    }

    public static class Sensors
    {
        public static string LastError = "";

        public static List<SensorValue> Read()
        {
            var list = new List<SensorValue>();
            LastError = "";
            try { ReadHwInfo(list); } catch (Exception e) { LastError += "HWiNFO: " + e.Message + " "; }
            bool cpuTemp = false;
            foreach (var s in list) if (s.Kind == "cputemp") cpuTemp = true;
            if (!cpuTemp) { try { ReadCoreTemp(list); } catch (Exception e) { LastError += "Core Temp: " + e.Message; } }
            return list;
        }

        public static SensorValue Find(List<SensorValue> list, string kind)
        {
            SensorValue best = null;
            foreach (var s in list) if (s.Kind == kind && (best == null || s.Value > best.Value)) best = s;
            return best;
        }

        static string Str(MemoryMappedViewAccessor a, long off, int len)
        {
            var b = new byte[len];
            a.ReadArray(off, b, 0, len);
            int n = Array.IndexOf(b, (byte)0); if (n < 0) n = len;
            // HWiNFO schreibt neuere Felder als UTF-8, ältere als ANSI
            string s = Encoding.UTF8.GetString(b, 0, n);
            if (s.IndexOf('�') >= 0) s = Encoding.Default.GetString(b, 0, n);
            return s.Trim();
        }

        // ------------------------------------------------------------ HWiNFO
        static void ReadHwInfo(List<SensorValue> list)
        {
            MemoryMappedFile mmf = null;
            foreach (var name in new[] { "Global\\HWiNFO_SENS_SM2", "HWiNFO_SENS_SM2" })
            {
                try { mmf = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.Read); break; } catch { }
            }
            if (mmf == null) throw new Exception("nicht aktiv (HWiNFO mit »Shared Memory Support« starten)");
            using (mmf)
            using (var a = mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
            {
                uint sig = a.ReadUInt32(0);
                if (sig == 0x44414544) throw new Exception("Shared Memory abgelaufen/abgeschaltet");
                uint offS = a.ReadUInt32(20), sizeS = a.ReadUInt32(24), numS = a.ReadUInt32(28);
                uint offR = a.ReadUInt32(32), sizeR = a.ReadUInt32(36), numR = a.ReadUInt32(40);
                var groups = new string[numS];
                for (uint i = 0; i < numS; i++) groups[i] = Str(a, offS + i * sizeS + 136, 128);
                string[] types = { "none", "temp", "volt", "fan", "current", "power", "clock", "usage", "other" };
                for (uint i = 0; i < numR; i++)
                {
                    long o = offR + (long)i * sizeR;
                    uint t = a.ReadUInt32(o);
                    uint si = a.ReadUInt32(o + 4);
                    var v = new SensorValue
                    {
                        Source = "HWiNFO",
                        Group = si < groups.Length ? groups[si] : "",
                        Label = Str(a, o + 140, 128),
                        Unit = Str(a, o + 268, 16),
                        Type = t < types.Length ? types[t] : "other",
                        Value = a.ReadDouble(o + 284),
                        Min = a.ReadDouble(o + 292),
                        Max = a.ReadDouble(o + 300)
                    };
                    v.Kind = Classify(v);
                    list.Add(v);
                }
            }
        }

        static string Classify(SensorValue v)
        {
            string l = v.Label.ToLowerInvariant(), g = v.Group.ToLowerInvariant();
            if (v.Type == "temp")
            {
                if (l == "cpu (tctl/tdie)" || l == "cpu package" || l == "cpu (tdie)" || l == "cpu die (average)") return "cputemp";
                if (l.StartsWith("gpu temperature")) return "gputemp";
                if (l.StartsWith("gpu hot spot") || l.StartsWith("gpu hotspot")) return "gpuhotspot";
                if (l.StartsWith("drive temperature") || (g.Contains("s.m.a.r.t") && l.Contains("temperature"))) return "disktemp";
            }
            if (v.Type == "usage" && l == "total cpu usage") return "cpuload";
            if (v.Type == "clock" && (l == "core clocks (avg)" || l == "average effective clock")) return "cpuclock";
            if (v.Type == "power" && (l == "cpu package power" || l == "cpu ppt")) return "cpupower";
            if (v.Type == "fan" && l.StartsWith("cpu")) return "cpufan";
            return "";
        }

        // ------------------------------------------------------------ Core Temp
        static void ReadCoreTemp(List<SensorValue> list)
        {
            MemoryMappedFile mmf = null;
            foreach (var name in new[] { "CoreTempMappingObjectEx", "CoreTempMappingObject" })
            {
                try { mmf = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.Read); break; } catch { }
            }
            if (mmf == null) throw new Exception("nicht aktiv");
            using (mmf)
            using (var a = mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
            {
                uint cores = a.ReadUInt32(1536), cpus = a.ReadUInt32(1540);
                int n = (int)Math.Min(256, Math.Max(1, cores * Math.Max(1, cpus)));
                uint tj = a.ReadUInt32(1024);
                bool fahr = a.ReadByte(2684) != 0, delta = a.ReadByte(2685) != 0;
                string cpu = Str(a, 2584, 100);
                double max = double.MinValue, loadSum = 0;
                for (int i = 0; i < n; i++)
                {
                    double t = a.ReadSingle(1544 + i * 4);
                    if (delta) t = tj - t;
                    if (fahr) t = (t - 32) * 5 / 9;
                    if (t > max) max = t;
                    list.Add(new SensorValue { Source = "Core Temp", Group = cpu, Label = "Kern " + i, Unit = "°C", Type = "temp", Value = t, Min = t, Max = t });
                    loadSum += a.ReadUInt32(i * 4);
                }
                list.Add(new SensorValue { Source = "Core Temp", Group = cpu, Label = "CPU (heißester Kern)", Unit = "°C", Type = "temp", Kind = "cputemp", Value = max, Min = max, Max = max });
                list.Add(new SensorValue { Source = "Core Temp", Group = cpu, Label = "CPU-Last", Unit = "%", Type = "usage", Kind = "cpuload", Value = loadSum / n });
                double clk = a.ReadSingle(2572);
                if (clk > 0) list.Add(new SensorValue { Source = "Core Temp", Group = cpu, Label = "CPU-Takt", Unit = "MHz", Type = "clock", Kind = "cpuclock", Value = clk });
                list.Add(new SensorValue { Source = "Core Temp", Group = cpu, Label = "TjMax", Unit = "°C", Type = "temp", Value = tj });
            }
        }
    }
}
