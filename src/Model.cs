using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;

namespace IpScanner
{
    class LocalPort { public string Address, Process; public int Port, Pid; }

    class WifiInfo
    {
        public string Ssid, Bssid, Vendor, Band, Security;
        public int Rssi, Quality, Channel;
        public bool Connected;
    }

    class BtInfo
    {
        public string Address = "", Name = "", Kind = "", Type = "", Vendor = "";
        public int? Rssi;
        public bool Paired, Connected;
    }

    class HostInfo
    {
        public IPAddress Ip;
        public string Name = "", Mac = "", Vendor = "", Note = "";
        public long? Ping;
        public List<int> Ports; // null = porty se nezjišťovaly
        public int? Ttl;
        public DeviceKind Kind = DeviceKind.Unknown;
        public readonly List<string[]> Facts = new List<string[]>(); // co o sobě zařízení prozradilo: popis, hodnota

        /// <summary>Uloží údaj od zařízení; vyřadí prázdné, opakované a řídicí znaky.</summary>
        public void Fact(string key, string value)
        {
            value = System.Text.RegularExpressions.Regex.Replace(value ?? "", @"[\p{C}\s]+", " ").Trim();
            if (Ip != null) value = value.Replace(" (" + Ip + ")", "");
            if (value.Length > 160) value = value.Substring(0, 160) + "…";
            if (value != "" && !Facts.Exists(f => f[0] == key && f[1] == value)) Facts.Add(new[] { key, value });
        }

        string First(string key)
        {
            string[] f = Facts.Find(x => x[0] == key);
            return f == null ? "" : f[1];
        }

        /// <summary>Klíč pro vlastní název a obrázek: MAC adresa, bez ní IP adresa.</summary>
        public string Key { get { return Mac != "" ? Mac : "IP " + Ip; } }

        /// <summary>Název, který zařízení dal uživatel, jinak nejsrozumitelnější zjištěný.</summary>
        public string Title
        {
            get
            {
                string own = Labels.Name(Key);
                return own != "" ? own : AutoTitle;
            }
        }

        /// <summary>Nejsrozumitelnější zjištěný název.</summary>
        public string AutoTitle
        {
            get
            {
                string s = First("Název");
                if (s == "") s = Name.EndsWith(".local") || Name.EndsWith(".home") ? Name.Substring(0, Name.LastIndexOf('.')) : Name;
                if (s == "") s = First("Model");
                if (s == "" && Kind != DeviceKind.Unknown) s = Kind.Label;
                if (s == "" && Vendor != "" && Vendor[0] != '(') s = Vendor;
                return s == "" ? L.T("Neznámé zařízení") : s;
            }
        }
    }

    static class Util
    {
        public static string Mac(byte[] m) { return BitConverter.ToString(m).Replace('-', ':'); }
        public static string Mac(ulong a) { return Mac(MacBytes(a)); }

        public static byte[] MacBytes(ulong a)
        {
            var m = new byte[6];
            for (int i = 0; i < 6; i++) m[i] = (byte)(a >> (8 * (5 - i)));
            return m;
        }

        public static uint ToUInt(IPAddress ip)
        {
            byte[] b = ip.GetAddressBytes();
            return (uint)b[0] << 24 | (uint)b[1] << 16 | (uint)b[2] << 8 | b[3];
        }

        public static IPAddress FromUInt(uint v)
        {
            return new IPAddress(new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v });
        }

        /// <summary>Soukromé rozsahy včetně 100.64.0.0/10 (Tailscale) a link-local.</summary>
        public static bool IsPrivate(uint v)
        {
            return v >> 24 == 10 || v >> 24 == 127 || v >> 20 == 0xAC1 || v >> 16 == 0xC0A8 || v >> 22 == 0x191 || v >> 16 == 0xA9FE;
        }

        static bool ParseIp(string s, out uint v)
        {
            v = 0;
            IPAddress ip;
            s = s.Trim();
            if (s.Split('.').Length != 4 || !IPAddress.TryParse(s, out ip)) return false;
            v = ToUInt(ip);
            return true;
        }

        /// <summary>Přijme „192.168.1.0/24“, „192.168.1.1-192.168.1.50“, „192.168.1.1-50“ nebo jednu adresu.</summary>
        public static List<IPAddress> ParseRange(string text)
        {
            uint a, b;
            string t = text.Trim();
            var bad = new Exception(L.T("Neplatný rozsah. Příklady: 192.168.1.0/24, 192.168.1.1-50, 192.168.1.10"));
            if (t.Contains("/"))
            {
                string[] p = t.Split('/');
                int bits;
                if (p.Length != 2 || !ParseIp(p[0], out a) || !int.TryParse(p[1], out bits) || bits < 1 || bits > 32) throw bad;
                uint mask = uint.MaxValue << (32 - bits);
                b = a | ~mask;
                a &= mask;
                if (bits < 31) { a++; b--; } // bez adresy sítě a broadcastu
            }
            else if (t.Contains("-"))
            {
                string[] p = t.Split('-');
                if (p.Length != 2 || !ParseIp(p[0], out a)) throw bad;
                byte last;
                if (!ParseIp(p[1], out b))
                {
                    if (!byte.TryParse(p[1].Trim(), out last)) throw bad;
                    b = (a & 0xFFFFFF00) | last;
                }
            }
            else
            {
                if (!ParseIp(t, out a)) throw bad;
                b = a;
            }
            if (b < a) throw bad;
            if (b - a >= 4096) throw new Exception(L.T("Rozsah je příliš velký, najednou lze projít nejvýše 4096 adres (síť /20)."));
            if (!IsPrivate(a) || !IsPrivate(b)) throw new Exception(L.T("Skenovat lze jen místní (soukromé) sítě, ne adresy na internetu."));
            var list = new List<IPAddress>();
            for (uint v = a; ; v++) { list.Add(FromUInt(v)); if (v == b) break; }
            return list;
        }

        public static List<int> ParsePorts(string text)
        {
            var set = new SortedSet<int>();
            foreach (string part in text.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] p = part.Split('-');
                int a, b;
                if (p.Length > 2 || !int.TryParse(p[0], out a) || !int.TryParse(p[p.Length - 1], out b) || a < 1 || b > 65535 || b < a)
                    throw new Exception(L.T("Neplatné porty. Příklady: 1-1024 nebo 80,443,8000-8100"));
                for (int i = a; i <= b; i++) set.Add(i);
            }
            if (set.Count == 0) throw new Exception(L.T("Zadejte porty, například 1-1024."));
            return new List<int>(set);
        }
    }

    /// <summary>Výrobce podle MAC adresy (databáze IEEE vložená do programu).</summary>
    static class Oui
    {
        static readonly Lazy<Dictionary<string, string>> Table = new Lazy<Dictionary<string, string>>(Load);

        static Dictionary<string, string> Load()
        {
            var d = new Dictionary<string, string>();
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("oui.txt"))
            using (var r = new StreamReader(s))
            {
                string line;
                while ((line = r.ReadLine()) != null)
                    if (line.Length > 7) d[line.Substring(0, 6)] = line.Substring(7);
            }
            return d;
        }

        public static string Lookup(byte[] mac)
        {
            string v;
            if (Table.Value.TryGetValue(BitConverter.ToString(mac, 0, 3).Replace("-", ""), out v)) return v;
            return (mac[0] & 2) != 0 ? L.T("(náhodná / soukromá MAC)") : "";
        }
    }

    static class PortNames
    {
        static readonly Dictionary<int, string> Names = new Dictionary<int, string>
        {
            {21,"FTP"},{22,"SSH"},{23,"Telnet"},{25,"SMTP"},{53,"DNS"},{80,"HTTP"},{110,"POP3"},{135,"Windows RPC"},{139,"NetBIOS"},
            {143,"IMAP"},{443,"HTTPS"},{445,L.T("Sdílení souborů (SMB)")},{515,L.T("Tisk LPD")},{548,"AFP"},{554,L.T("Kamera RTSP")},{587,"SMTP"},
            {631,L.T("Tisk IPP")},{902,"VMware"},{993,"IMAPS"},{995,"POP3S"},{1400,"Sonos"},{1433,"MS SQL"},{1883,"MQTT"},{1900,"UPnP"},{2049,"NFS"},
            {3000,L.T("Web (vývoj)")},{3306,"MySQL"},{3389,L.T("Vzdálená plocha")},{5000,"Synology / UPnP"},{5001,"Synology HTTPS"},{5040,"Windows CDP"},{5060,"SIP"},
            {5357,"Windows WSD"},{5432,"PostgreSQL"},{5555,"Android ADB"},{5900,"VNC"},{5985,"WinRM"},{6379,"Redis"},{7000,"AirPlay"},{7680,"Windows Update"},
            {8000,"HTTP"},{8008,"Chromecast"},{8009,"Chromecast"},{8080,"HTTP"},{8123,"Home Assistant"},{8443,"HTTPS"},{8888,"HTTP"},
            {9000,"HTTP"},{9100,L.T("Tiskárna")},{27017,"MongoDB"},{32400,"Plex"},{62078,"iPhone / iPad"}
        };

        public static readonly List<int> Common = new List<int>
        {
            21,22,23,25,53,80,110,135,139,143,443,445,515,548,554,631,993,1400,1433,1883,2049,3000,3306,3389,5000,5001,5060,5357,5432,
            5555,5900,5985,6379,7000,8000,8008,8009,8080,8123,8443,8888,9000,9100,27017,32400,62078
        };

        public static string Get(int port) { string s; return Names.TryGetValue(port, out s) ? s : ""; }
        public static string Label(int port) { string s = Get(port); return s == "" ? port.ToString() : port + " " + s; }
    }
}
