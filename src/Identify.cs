using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace IpScanner
{
    class DeviceKind
    {
        public string Label, Glyph;
        DeviceKind(string label, string glyph) { Label = label; Glyph = glyph; }

        // Znaky z písma Segoe Fluent Icons / Segoe MDL2 Assets
        public static readonly DeviceKind
            Router = new DeviceKind("Router", "\uE968"), Pc = new DeviceKind(L.T("Počítač"), "\uE977"), Laptop = new DeviceKind(L.T("Notebook"), "\uE7F8"),
            Phone = new DeviceKind(L.T("Telefon"), "\uE8EA"), Tablet = new DeviceKind(L.T("Tablet"), "\uE70A"), Tv = new DeviceKind(L.T("Televize"), "\uE7F4"),
            Speaker = new DeviceKind(L.T("Reproduktor / asistent"), "\uE7F5"), Printer = new DeviceKind(L.T("Tiskárna"), "\uE749"),
            Nas = new DeviceKind(L.T("Síťové úložiště"), "\uEDA2"), Camera = new DeviceKind(L.T("Kamera"), "\uE722"), Light = new DeviceKind(L.T("Osvětlení"), "\uEA80"),
            Game = new DeviceKind(L.T("Herní konzole"), "\uE7FC"), Home = new DeviceKind(L.T("Chytrá domácnost"), "\uE80F"), Unknown = new DeviceKind(L.T("Neznámé zařízení"), "\uE9CE");
    }

    /// <summary>Čte jen to, co zařízení sama zveřejňují: popisy, názvy stránek, ohlášené služby. Nikam se nepřihlašuje.</summary>
    static class Identify
    {
        // ---------- Přímé dotazy na zařízení ----------
        public static void Enrich(HostInfo h)
        {
            if (h.Ttl != null)
                h.Fact("Systém (odhad)", h.Ttl > 128 ? L.T("síťový prvek") : h.Ttl > 64 ? "Windows" : "Linux / Android / Apple");
            if (h.Ports == null) return;
            var jobs = new List<Action>();
            string ip = h.Ip.ToString();
            var facts = new SortedDictionary<int, List<string[]>>(); // pevné pořadí bez ohledu na rychlost odpovědí
            Action<int, Action<List<string[]>>> add = (order, work) =>
            {
                var list = new List<string[]>();
                facts[order] = list;
                jobs.Add(() => work(list));
            };
            if (h.Ports.Contains(8008)) add(0, f => Cast(ip, f));
            if (h.Vendor.IndexOf("Philips Light", StringComparison.OrdinalIgnoreCase) >= 0 || h.Vendor.IndexOf("Signify", StringComparison.OrdinalIgnoreCase) >= 0)
                add(1, f => Hue(ip, f));
            foreach (int port in new[] { 80, 443, 8080, 5000, 8123 }.Where(h.Ports.Contains))
            {
                int p = port;
                add(10 + p, f => Web(ip, p, f));
            }
            foreach (int port in new[] { 21, 22, 25 }.Where(h.Ports.Contains))
            {
                int p = port;
                add(100000 + p, f => f.Add(new[] { PortNames.Get(p) + " server", Banner(h.Ip, p) }));
            }
            Parallel.ForEach(jobs, j => j());
            foreach (List<string[]> list in facts.Values)
                foreach (string[] kv in list) h.Fact(kv[0], kv[1]);
        }

        static string Get(string url, Action<string> server, Action<string> cert)
        {
            for (int hop = 0; hop < 3; hop++)
            {
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create(url);
                    req.Timeout = req.ReadWriteTimeout = 2500;
                    req.Proxy = null;
                    req.AllowAutoRedirect = false;
                    // Domácí zařízení mívají vlastní certifikát; nic se jim neposílá, jen se čte úvodní stránka
                    req.ServerCertificateValidationCallback = (s, c, chain, err) =>
                    {
                        if (cert != null && c != null) cert(new X509Certificate2(c).GetNameInfo(X509NameType.SimpleName, false));
                        return true;
                    };
                    HttpWebResponse resp;
                    try { resp = (HttpWebResponse)req.GetResponse(); }
                    catch (WebException e)
                    {
                        resp = e.Response as HttpWebResponse; // i chybová stránka může nést název
                        if (resp == null) return "";
                    }
                    using (resp)
                    {
                        if (server != null) server(resp.Headers["Server"] ?? "");
                        string loc = resp.Headers["Location"];
                        Uri next;
                        if ((int)resp.StatusCode / 100 == 3 && loc != null && Uri.TryCreate(new Uri(url), loc, out next) && next.Host == new Uri(url).Host)
                        {
                            url = next.ToString();
                            continue;
                        }
                        using (var r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                        {
                            var buf = new char[65536];
                            return new string(buf, 0, r.ReadBlock(buf, 0, buf.Length));
                        }
                    }
                }
                catch (WebException) { return ""; }
                catch (IOException) { return ""; }
            }
            return "";
        }

        static void Web(string ip, int port, List<string[]> f)
        {
            bool https = port == 443;
            string server = "", cert = "";
            string html = Get((https ? "https://" : "http://") + ip + ":" + port + "/", s => server = s, c => cert = c);
            Match m = Regex.Match(html, @"<title[^>]*>\s*([^<]+?)\s*</title>", RegexOptions.IgnoreCase);
            if (m.Success) f.Add(new[] { "Webová stránka", WebUtility.HtmlDecode(m.Groups[1].Value) });
            f.Add(new[] { "Webový server", server });
            f.Add(new[] { "Certifikát", cert });
        }

        static string Json(string json, string key)
        {
            Match m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : "";
        }

        static void Cast(string ip, List<string[]> f)
        {
            string j = Get("http://" + ip + ":8008/setup/eureka_info?params=name,build_info,device_info", null, null);
            if (j == "") return;
            f.Add(new[] { "Název", Json(j, "name") });
            f.Add(new[] { "Výrobce zařízení", Json(j, "manufacturer") });
            f.Add(new[] { "Model", Json(j, "model_name") });
            f.Add(new[] { "Verze Google Cast", Json(j, "cast_build_revision") });
        }

        static void Hue(string ip, List<string[]> f)
        {
            string j = Get("http://" + ip + "/api/config", null, null);
            if (j == "") return;
            f.Add(new[] { "Název", Json(j, "name") });
            f.Add(new[] { "Model", "Philips Hue Bridge " + Json(j, "modelid") });
            f.Add(new[] { "Verze softwaru", Json(j, "swversion") });
        }

        static string Banner(IPAddress ip, int port)
        {
            try
            {
                using (var c = new TcpClient())
                {
                    if (!c.ConnectAsync(ip, port).Wait(1500)) return "";
                    NetworkStream s = c.GetStream();
                    s.ReadTimeout = 2000;
                    var buf = new byte[256];
                    int n = s.Read(buf, 0, buf.Length);
                    return Encoding.ASCII.GetString(buf, 0, n).Split('\r', '\n')[0];
                }
            }
            catch (AggregateException) { return ""; }
            catch (IOException) { return ""; }
        }

        // ---------- mDNS / Bonjour: služby, které zařízení ohlašují ----------
        static readonly Dictionary<string, string> Services = new Dictionary<string, string>
        {
            {"_googlecast._tcp","Google Cast"},{"_airplay._tcp","AirPlay"},{"_raop._tcp","AirPlay zvuk"},{"_ipp._tcp","tisk"},{"_printer._tcp","tisk"},
            {"_hap._tcp","Apple HomeKit"},{"_hue._tcp","Philips Hue"},{"_smb._tcp",L.T("sdílené složky")},{"_http._tcp","web"},{"_ssh._tcp","SSH"},
            {"_spotify-connect._tcp","Spotify Connect"},{"_companion-link._tcp",L.T("Apple zařízení")},{"_androidtvremote2._tcp","Android TV"},
            {"_sonos._tcp","Sonos"},{"_matter._tcp","Matter"},{"_workstation._tcp",L.T("počítač")},{"_device-info._tcp",L.T("informace o zařízení")}
        };

        /// <summary>Vrátí pro každou IP adresu ohlášené údaje.</summary>
        public static Dictionary<string, List<string[]>> Bonjour(CancellationToken ct)
        {
            var q = new List<byte> { 0, 0, 0, 0, 0, (byte)Services.Count, 0, 0, 0, 0, 0, 0 };
            foreach (string s in Services.Keys)
            {
                foreach (string label in (s + ".local").Split('.'))
                {
                    q.Add((byte)label.Length);
                    q.AddRange(Encoding.ASCII.GetBytes(label));
                }
                q.AddRange(new byte[] { 0, 0, 12, 0x80, 1 }); // PTR, odpověď přímo nám
            }
            byte[] msg = q.ToArray();
            var services = new Dictionary<string, SortedSet<string>>();
            var txt = new Dictionary<string, List<string[]>>();
            foreach (NicInfo nic in NetInfo.Adapters())
            {
                try
                {
                    using (var u = new UdpClient(new IPEndPoint(nic.Ip, 0)))
                    {
                        u.Client.ReceiveTimeout = 400;
                        var target = new IPEndPoint(IPAddress.Parse("224.0.0.251"), 5353);
                        for (int round = 0; round < 2 && !ct.IsCancellationRequested; round++)
                        {
                            u.Send(msg, msg.Length, target);
                            DateTime end = DateTime.UtcNow.AddSeconds(1.8);
                            while (DateTime.UtcNow < end && !ct.IsCancellationRequested)
                            {
                                try
                                {
                                    IPEndPoint ep = null;
                                    byte[] r = u.Receive(ref ep);
                                    string ip = ep.Address.ToString();
                                    if (!services.ContainsKey(ip)) { services[ip] = new SortedSet<string>(); txt[ip] = new List<string[]>(); }
                                    Parse(r, services[ip], txt[ip]);
                                }
                                catch (SocketException e) { if (e.SocketErrorCode != SocketError.TimedOut) break; }
                            }
                        }
                    }
                }
                catch (SocketException) { } // adaptér bez multicastu (některé VPN)
            }
            foreach (KeyValuePair<string, SortedSet<string>> kv in services)
                txt[kv.Key].Add(new[] { "Ohlášené služby", string.Join(", ", kv.Value) });
            return txt;
        }

        static void Parse(byte[] r, SortedSet<string> services, List<string[]> txt)
        {
            try
            {
                int pos = 12;
                for (int i = 0; i < (r[4] << 8 | r[5]); i++) { Scanner.ReadName(r, ref pos); pos += 4; }
                int records = (r[6] << 8 | r[7]) + (r[8] << 8 | r[9]) + (r[10] << 8 | r[11]);
                for (int i = 0; i < records && pos < r.Length; i++)
                {
                    string name = Scanner.ReadName(r, ref pos);
                    int type = r[pos] << 8 | r[pos + 1], len = r[pos + 8] << 8 | r[pos + 9];
                    pos += 10;
                    foreach (KeyValuePair<string, string> s in Services)
                        if (name.EndsWith(s.Key + ".local", StringComparison.OrdinalIgnoreCase)) services.Add(s.Value);
                    if (type == 16)
                        for (int p = pos; p < pos + len; p += r[p] + 1)
                        {
                            string[] kv = Encoding.UTF8.GetString(r, p + 1, r[p]).Split(new[] { '=' }, 2);
                            if (kv.Length < 2) continue;
                            switch (kv[0].ToLowerInvariant())
                            {
                                case "fn": txt.Add(new[] { "Název", kv[1] }); break;
                                case "md": case "model": case "am": case "ty": txt.Add(new[] { "Model", kv[1] }); break;
                                case "manufacturer": case "usb_mfg": txt.Add(new[] { "Výrobce zařízení", kv[1] }); break;
                            }
                        }
                    pos += len;
                }
            }
            catch (IndexOutOfRangeException) { } // poškozená odpověď
            catch (ArgumentException) { }
        }

        // ---------- Druh zařízení ----------
        static bool Has(string text, string pattern) { return Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase); }

        public static DeviceKind Classify(HostInfo h)
        {
            if (h.Note.StartsWith("Router")) return DeviceKind.Router;
            string t = h.Name + " | " + h.Vendor + " | " + string.Join(" | ", h.Facts.Select(f => f[1]));
            Func<int, bool> port = p => h.Ports != null && h.Ports.Contains(p);

            if (Has(t, @"ipad|galaxy tab|\btablet\b")) return DeviceKind.Tablet;
            if (Has(t, @"playstation|\bps[345]\b|xbox|nintendo")) return DeviceKind.Game;
            if (Has(t, @"nest mini|google home|nest audio|nest hub|homepod|sonos|\becho\b|lenovocd-|soundbar|google-nest")) return DeviceKind.Speaker;
            if (Has(t, @"webos|\btv\b|bravia|roku|appletv|apple tv|chromecast|android tv")) return DeviceKind.Tv;
            if (Has(t, @"philips light|signify|\bhue\b|yeelight|nanoleaf")) return DeviceKind.Light;
            if (Has(t, @"mycloud|my cloud|synology|diskstation|qnap|truenas|western digital")) return DeviceKind.Nas;
            if (port(9100) || Has(t, @"laserjet|officejet|deskjet|epson|brother ind|canon inc|kyocera|\btisk\b")) return DeviceKind.Printer;
            if (port(554) || Has(t, @"hikvision|dahua|reolink|\bipcam|webcam")) return DeviceKind.Camera;
            if (port(62078) || Has(t, @"iphone|redmi|\bpoco\b|galaxy|android-|huawei|honor|oneplus|\bpixel\b|xiaomi comm")) return DeviceKind.Phone;
            if (Has(t, @"macbook|-air\b|-pro\b|laptop|notebook|thinkpad")) return DeviceKind.Laptop;
            if (Has(t, @"espressif|tuya|shelly|sonoff|tapo|home assistant|homekit|\bmatter\b|tado|netatmo")) return DeviceKind.Home;
            if (port(135) || port(445) || port(3389) || Has(t, @"desktop-|-pc\b|imac|\bwindows\b")) return DeviceKind.Pc;
            return port(8008) ? DeviceKind.Speaker : DeviceKind.Unknown;
        }
    }
}
