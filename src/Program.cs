using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.Versioning;
using System.Text;
using System.Threading;
using System.Windows;

[assembly: AssemblyTitle("Kami Scanner")]
[assembly: AssemblyVersion("2.0.0.0")]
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
            new Application().Run(new MainWindow().Win);
            Scanner.WaitForPings();
        }
    }

    /// <summary>Texty společné pro okno a výpis do souboru.</summary>
    static class Report
    {
        public static List<string[]> Network(List<NicInfo> nics)
        {
            var r = new List<string[]>();
            NicInfo main = nics.FirstOrDefault(n => !n.Vpn);
            r.Add(new[] { "IP adresa", main == null ? L.T("nepřipojeno") : main.Ip + " (" + L.T(main.Kind) + ", " + main.Name + ")" });
            List<NicInfo> vpn = nics.Where(n => n.Vpn).ToList();
            r.Add(new[] { "IP adresa VPN", vpn.Count == 0 ? L.T("VPN není připojena") : string.Join("\n", vpn.Select(v => v.Ip + " (" + v.Name + ")")) });
            r.Add(new[] { "Název počítače", Environment.MachineName });
            if (main != null)
            {
                r.Add(new[] { "Router", main.Gateway == null ? "–" : main.Gateway.ToString() });
                r.Add(new[] { "DNS servery", string.Join(", ", main.Dns) });
                r.Add(new[] { "MAC adresa", Util.Mac(main.MacBytes) });
                r.Add(new[] { "Síťová linka", string.Format("{0:0} Mb/s", main.Speed / 1e6) });
            }
            foreach (NicInfo n in nics.Where(n => !n.Vpn && n != main))
                r.Add(new[] { L.F("Adaptér {0}", n.Name), n.Ip + " (" + L.T(n.Kind) + ")" });
            return r;
        }

        public static string Public(string[] p, List<NicInfo> nics)
        {
            if (p == null) return L.T("nezjištěna (není internet?)");
            return L.F("{0} (země: {1})", p[0], p[1]) + (nics.Any(n => n.Vpn) ? L.T(", VPN je zapnutá, může jít o její adresu") : "");
        }

        public static string Bind(string a)
        {
            return a == "0.0.0.0" || a == "::" ? a + L.T(" (všechny sítě)") : a == "127.0.0.1" || a == "::1" ? a + L.T(" (jen tento počítač)") : a;
        }

        public static string BtState(BtInfo b) { return L.T(b.Connected ? "Připojeno" : b.Paired ? "Spárováno" : "V okolí"); }
        public static string PingText(HostInfo h) { return h.Ping == null ? "–" : h.Ping == 0 ? "<1 ms" : h.Ping + " ms"; }

        public static string PortText(HostInfo h)
        {
            return h.Ports == null ? "" : h.Ports.Count == 0 ? L.T("žádné běžné") : string.Join(", ", h.Ports.Select(PortNames.Label));
        }

        public static List<string[]> Facts(HostInfo h)
        {
            var r = new List<string[]> { new[] { "IP adresa", h.Ip.ToString() } };
            if (h.Title != h.AutoTitle) r.Add(new[] { "Zjištěný název", h.AutoTitle });
            if (h.Name != "" && h.Name != h.Title && h.Name != h.AutoTitle) r.Add(new[] { "Síťový název", h.Name });
            if (h.Mac != "") r.Add(new[] { "MAC adresa", h.Mac });
            if (h.Vendor != "") r.Add(new[] { "Výrobce", h.Vendor });
            r.Add(new[] { "Odezva", h.Ping == null ? "na ping neodpovídá" : PingText(h) });
            r.AddRange(h.Facts);
            if (h.Ports != null) r.Add(new[] { "Otevřené porty", PortText(h).Replace(", ", "\n") });
            return r;
        }

        /// <summary>Spustí všechny funkce bez okna a výsledek uloží do textového souboru.</summary>
        public static void Write(string path)
        {
            using (var w = new StreamWriter(path, false, new UTF8Encoding(true)) { AutoFlush = true })
            {
                List<NicInfo> nics = NetInfo.Adapters();
                Action<string, string> kv = (k, v) => w.WriteLine(L.T(k) + ": " + L.T(v));
                Part(w, "POČÍTAČ", () =>
                {
                    foreach (string[] x in Network(nics)) kv(x[0], x[1]);
                    kv("Veřejná IP adresa", Public(NetInfo.PublicIp(), nics));
                    foreach (string[] x in Speed.Hardware()) kv(x[0], x[1]);
                });
                Part(w, "TEST POČÍTAČE", () => Speed.Benchmark(kv));
                Part(w, "RYCHLOST INTERNETU", () =>
                {
                    SpeedResult r = Internet.Measure(6, (p, v) => { }, CancellationToken.None);
                    kv("Stahování", r.Down.ToString("0.0") + " Mb/s");
                    kv("Odesílání", (r.Up == null ? L.T("nezměřeno") : r.Up.Value.ToString("0.0") + " Mb/s"));
                    kv("Odezva / kolísání / při stahování", string.Format("{0:0.0} / {1:0.0} / {2:0.0} ms", r.Ping, r.Jitter, r.LoadedPing));
                    kv("Ztracené pakety", r.Loss + " %");
                });
                Part(w, "TRASA K SEZNAM.CZ", () => Trace.Run("seznam.cz", h =>
                    w.WriteLine(h.Number + " | " + h.Ip + " | " + h.Name + " | " + (h.Ms == null ? "–" : h.Ms.Value.ToString("0.0") + " ms") + " | " + h.Zone), CancellationToken.None).Wait());
                Part(w, "ZAŘÍZENÍ V SÍTI", () =>
                {
                    NicInfo main = nics.FirstOrDefault(n => !n.Vpn);
                    if (main == null) return;
                    var found = new List<HostInfo>();
                    Scanner.Scan(Util.ParseRange(main.Range), true, h => { lock (found) found.Add(h); }, n => { }, CancellationToken.None).Wait();
                    foreach (HostInfo h in found.OrderBy(h => Util.ToUInt(h.Ip)))
                    {
                        w.WriteLine(h.Title + " [" + h.Kind.Label + "] " + L.T(h.Note));
                        foreach (string[] f in Facts(h)) w.WriteLine("    " + L.T(f[0]) + ": " + L.T(f[1]).Replace("\n", ", "));
                    }
                });
                Part(w, "PORTY TOHOTO POČÍTAČE", () =>
                {
                    foreach (LocalPort p in Native.ListeningPorts()) w.WriteLine(PortNames.Label(p.Port) + " | " + Bind(p.Address) + " | " + p.Process);
                });
                Part(w, "BLUETOOTH", () =>
                {
                    foreach (BtInfo b in BluetoothScan.Scan().Result)
                        w.WriteLine(string.Join(" | ", b.Name, b.Address, b.Kind, b.Type, b.Vendor, b.Rssi, BtState(b)));
                });
                Part(w, "WI-FI", () =>
                {
                    foreach (WifiInfo x in Native.ScanWifi())
                        w.WriteLine(string.Join(" | ", x.Ssid, x.Bssid, x.Vendor, x.Rssi + " dBm", x.Band, L.F("kanál {0}", x.Channel), x.Security));
                });
            }
        }

        static void Part(StreamWriter w, string title, Action a)
        {
            w.WriteLine();
            w.WriteLine("=== " + L.T(title) + " ===");
            try { a(); }
            catch (AggregateException e) { w.WriteLine(L.T("CHYBA: ") + e.Flatten().InnerException.Message); }
            catch (Exception e) { w.WriteLine(L.T("CHYBA: ") + e.Message); }
        }
    }
}
