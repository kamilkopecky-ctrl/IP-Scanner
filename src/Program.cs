using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.Versioning;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("IP Scanner")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8")]

namespace IpScanner
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            ServicePointManager.DefaultConnectionLimit = 64;
            ServicePointManager.Expect100Continue = false;
            ThreadPool.SetMinThreads(256, 64);
            if (args.Length == 2 && args[0] == "--report") { Report.Write(args[1]); return; }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    static class Report
    {
        public static List<string[]> Network(List<NicInfo> nics)
        {
            var r = new List<string[]>();
            NicInfo main = nics.FirstOrDefault(n => !n.Vpn);
            r.Add(new[] { "Název počítače", Environment.MachineName });
            r.Add(new[] { "IP adresa", main == null ? "nepřipojeno" : main.Ip + "  (" + main.Kind + ", " + main.Name + ")" });
            List<NicInfo> vpn = nics.Where(n => n.Vpn).ToList();
            r.Add(new[] { "IP adresa VPN", vpn.Count == 0 ? "VPN není připojena" : string.Join("\n", vpn.Select(v => v.Ip + "  (" + v.Name + ", " + v.Description + ")")) });
            if (main != null)
            {
                r.Add(new[] { "Router (brána)", main.Gateway == null ? "–" : main.Gateway.ToString() });
                r.Add(new[] { "DNS servery", string.Join(", ", main.Dns) });
                r.Add(new[] { "MAC adresa", Util.Mac(main.MacBytes) });
                r.Add(new[] { "Rychlost síťové linky", string.Format("{0:0} Mb/s", main.Speed / 1e6) });
            }
            foreach (NicInfo n in nics.Where(n => !n.Vpn && n != main))
                r.Add(new[] { "Další adaptér – " + n.Name, n.Ip + "  (" + n.Kind + ")" });
            return r;
        }

        public static string Public(string[] p, List<NicInfo> nics)
        {
            if (p == null) return "nezjištěna (není internet?)";
            return p[0] + "  (země: " + p[1] + ")" + (nics.Any(n => n.Vpn) ? "  – VPN je zapnutá, může jít o její adresu" : "");
        }

        public static string Bind(string a)
        {
            return a == "0.0.0.0" || a == "::" ? a + " (všechny sítě)" : a == "127.0.0.1" || a == "::1" ? a + " (jen tento počítač)" : a;
        }

        public static object[] Row(HostInfo h)
        {
            return new object[]
            {
                h.Ip.ToString(), h.Name, h.Mac, h.Vendor, h.Ping == null ? "–" : h.Ping == 0 ? "<1 ms" : h.Ping + " ms",
                h.Ports == null ? "" : h.Ports.Count == 0 ? "žádné běžné" : string.Join(", ", h.Ports.Select(PortNames.Label)), h.Note
            };
        }

        /// <summary>Spustí všechny funkce bez okna a výsledek uloží do textového souboru.</summary>
        public static void Write(string path)
        {
            using (var w = new StreamWriter(path, false, new UTF8Encoding(true)) { AutoFlush = true })
            {
                List<NicInfo> nics = NetInfo.Adapters();
                Action<string, string> kv = (k, v) => w.WriteLine(k + ": " + v);
                Part(w, "POČÍTAČ", () =>
                {
                    foreach (string[] x in Network(nics)) kv(x[0], x[1]);
                    kv("Veřejná IP adresa", Public(NetInfo.PublicIp(), nics));
                    foreach (string[] x in Speed.Hardware()) kv(x[0], x[1]);
                });
                Part(w, "TEST POČÍTAČE", () => Speed.Benchmark(kv));
                Part(w, "TEST INTERNETU", () => Speed.Internet(kv));
                Part(w, "ZAŘÍZENÍ V SÍTI", () =>
                {
                    NicInfo main = nics.FirstOrDefault(n => !n.Vpn);
                    if (main == null) return;
                    var found = new List<HostInfo>();
                    Scanner.Scan(Util.ParseRange(main.Range), true, h => { lock (found) found.Add(h); }, n => { }, CancellationToken.None).Wait();
                    foreach (HostInfo h in found.OrderBy(h => Util.ToUInt(h.Ip))) w.WriteLine(string.Join(" | ", Row(h)));
                });
                Part(w, "PORTY TOHOTO POČÍTAČE", () =>
                {
                    foreach (LocalPort p in Native.ListeningPorts()) w.WriteLine(PortNames.Label(p.Port) + " | " + Bind(p.Address) + " | " + p.Process);
                });
                Part(w, "BLUETOOTH", () =>
                {
                    foreach (BtInfo b in BluetoothScan.Scan().Result)
                        w.WriteLine(string.Join(" | ", b.Name, b.Address, b.Kind, b.Type, b.Vendor, b.Rssi, MainForm.BtState(b)));
                });
                Part(w, "WI-FI", () =>
                {
                    foreach (WifiInfo x in Native.ScanWifi())
                        w.WriteLine(string.Join(" | ", x.Ssid, x.Bssid, x.Vendor, x.Rssi + " dBm", x.Band, "kanál " + x.Channel, x.Security));
                });
            }
        }

        static void Part(StreamWriter w, string title, Action a)
        {
            w.WriteLine();
            w.WriteLine("=== " + title + " ===");
            try { a(); }
            catch (AggregateException e) { w.WriteLine("CHYBA: " + e.Flatten().InnerException.Message); }
            catch (Exception e) { w.WriteLine("CHYBA: " + e.Message); }
        }
    }
}
