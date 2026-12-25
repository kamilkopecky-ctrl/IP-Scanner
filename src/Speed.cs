using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Security.Cryptography;
using System.Threading;

namespace IpScanner
{
    /// <summary>Údaje o hardwaru, test výkonu počítače.</summary>
    static class Speed
    {
        static IEnumerable<ManagementObject> Wmi(string query)
        {
            using (var s = new ManagementObjectSearcher(query))
                foreach (ManagementObject o in s.Get()) yield return o;
        }

        public static List<string[]> Hardware()
        {
            var r = new List<string[]>();
            foreach (ManagementObject o in Wmi("SELECT Name,NumberOfCores,NumberOfLogicalProcessors,MaxClockSpeed FROM Win32_Processor"))
            {
                r.Add(new[] { "Procesor", o["Name"].ToString().Trim() });
                double ghz = Convert.ToDouble(o["MaxClockSpeed"]) / 1000;
                string now = "";
                try
                {
                    foreach (ManagementObject c in Wmi("SELECT PercentProcessorPerformance FROM Win32_PerfFormattedData_Counters_ProcessorInformation WHERE Name='_Total'"))
                        now = string.Format(", právě {0:0.0} GHz", ghz * Convert.ToDouble(c["PercentProcessorPerformance"]) / 100);
                }
                catch (ManagementException) { } // čítače výkonu mohou být vypnuté
                r.Add(new[] { "Jádra a takt", string.Format("jader: {0}, vláken: {1}, základ {2:0.0} GHz{3}", o["NumberOfCores"], o["NumberOfLogicalProcessors"], ghz, now) });
            }
            string ramSpeed = "";
            foreach (ManagementObject o in Wmi("SELECT ConfiguredClockSpeed FROM Win32_PhysicalMemory"))
                if (o["ConfiguredClockSpeed"] != null) ramSpeed = ", " + o["ConfiguredClockSpeed"] + " MT/s";
            foreach (ManagementObject o in Wmi("SELECT TotalVisibleMemorySize,FreePhysicalMemory,Caption,LastBootUpTime FROM Win32_OperatingSystem"))
            {
                double total = Convert.ToDouble(o["TotalVisibleMemorySize"]) / 1048576, free = Convert.ToDouble(o["FreePhysicalMemory"]) / 1048576;
                r.Add(new[] { "Paměť RAM", string.Format("{0:0} GB{1}, volných {2:0.0} GB", total, ramSpeed, free) });
                r.Add(new[] { "Systém", o["Caption"].ToString().Trim() });
                TimeSpan up = DateTime.Now - ManagementDateTimeConverter.ToDateTime(o["LastBootUpTime"].ToString());
                r.Add(new[] { "Zapnuto", string.Format("{0} d {1} h {2} min", (int)up.TotalDays, up.Hours, up.Minutes) });
            }
            int gpu = 0;
            foreach (ManagementObject o in Wmi("SELECT Name FROM Win32_VideoController"))
                r.Add(new[] { ++gpu == 1 ? "Grafika" : "Grafika " + gpu, Convert.ToString(o["Name"]) });
            foreach (DriveInfo d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
                r.Add(new[] { "Disk " + d.Name.Substring(0, 2), string.Format("{0:0} GB, volných {1:0} GB", d.TotalSize / 1e9, d.AvailableFreeSpace / 1e9) });
            return r;
        }

        static double Hash(int seconds)
        {
            var data = new byte[1 << 20];
            long n = 0;
            using (var sha = new SHA256Managed()) // čistě programový výpočet, měří procesor
            {
                var sw = Stopwatch.StartNew();
                while (sw.Elapsed.TotalSeconds < seconds) { sha.ComputeHash(data); n++; }
                return n * data.Length / 1e6 / sw.Elapsed.TotalSeconds;
            }
        }

        static double Memory()
        {
            var a = new byte[256 << 20];
            var b = new byte[256 << 20];
            Buffer.BlockCopy(a, 0, b, 0, a.Length); // první průchod jen přidělí paměť
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < 8; i++) Buffer.BlockCopy(a, 0, b, 0, a.Length);
            return 8.0 * a.Length / 1e9 / sw.Elapsed.TotalSeconds;
        }

        public static void Benchmark(Action<string, string> result)
        {
            result("Test procesoru, 1 jádro", string.Format("{0:0} MB/s (výpočet SHA-256)", Hash(2)));
            int n = Environment.ProcessorCount;
            var all = new double[n];
            Thread[] threads = Enumerable.Range(0, n).Select(i => new Thread(() => all[i] = Hash(3)) { IsBackground = true }).ToArray();
            foreach (Thread t in threads) t.Start();
            foreach (Thread t in threads) t.Join();
            result("Test procesoru, všechna jádra", string.Format("{0:0} MB/s (výpočet SHA-256)", all.Sum()));
            result("Test paměti", string.Format("{0:0.0} GB/s (kopírování)", Memory()));

            string file = Path.Combine(Path.GetTempPath(), "kami-scanner-test-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                double w = Native.DiskPass(file, true, 512), rd = Native.DiskPass(file, false, 512);
                string kind = rd < 250 ? "úroveň pevného disku (HDD)" : rd < 700 ? "úroveň SATA SSD" : "úroveň NVMe SSD";
                result("Test disku " + Path.GetPathRoot(file).Substring(0, 2), string.Format("čtení {0:0} MB/s, zápis {1:0} MB/s – {2}", rd, w, kind));
            }
            finally { File.Delete(file); }
        }
    }
}
