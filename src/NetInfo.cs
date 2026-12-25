using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace IpScanner
{
    class NicInfo
    {
        public string Id, Name, Description, Kind;
        public IPAddress Ip, Gateway;
        public int Prefix;
        public byte[] MacBytes;
        public long Speed;
        public bool Vpn;
        public List<IPAddress> Dns;

        uint Mask { get { return Prefix == 0 ? 0 : uint.MaxValue << (32 - Prefix); } }
        public bool Contains(IPAddress ip) { return (Util.ToUInt(ip) & Mask) == (Util.ToUInt(Ip) & Mask); }

        /// <summary>Rozsah k prohledání; velké sítě se zúží na /24 kolem vlastní adresy.</summary>
        public string Range
        {
            get
            {
                int p = Prefix < 20 ? 24 : Prefix;
                return Util.FromUInt(Util.ToUInt(Ip) & (uint.MaxValue << (32 - p))) + "/" + p;
            }
        }
    }

    static class NetInfo
    {
        static readonly Regex VpnName = new Regex(
            @"vpn|wireguard|wintun|\btap\b|tap-|\btun\b|nordlynx|tailscale|zerotier|fortinet|forticlient|anyconnect|cisco secure client|proton|mullvad|" +
            @"globalprotect|pangp|juniper|pulse secure|sonicwall|check point|cloudflare warp|hamachi|radmin|softether",
            RegexOptions.IgnoreCase);

        /// <summary>Aktivní adaptéry s IPv4 adresou, hlavní připojení první.</summary>
        public static List<NicInfo> Adapters()
        {
            var list = new List<NicInfo>();
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                IPInterfaceProperties p = n.GetIPProperties();
                foreach (UnicastIPAddressInformation u in p.UnicastAddresses)
                {
                    if (u.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    if (Util.ToUInt(u.Address) >> 16 == 0xA9FE) continue; // 169.254.x.x = bez připojení
                    // Typ 53 = virtuální adaptér, používá ho WireGuard a další VPN
                    bool vpn = n.NetworkInterfaceType == NetworkInterfaceType.Ppp || n.NetworkInterfaceType == NetworkInterfaceType.Tunnel ||
                               (int)n.NetworkInterfaceType == 53 || VpnName.IsMatch(n.Name + " " + n.Description);
                    list.Add(new NicInfo
                    {
                        Id = n.Id,
                        Name = n.Name,
                        Description = n.Description,
                        Kind = vpn ? "VPN" : n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" :
                               Regex.IsMatch(n.Description, "hyper-v|vmware|virtualbox", RegexOptions.IgnoreCase) ? "Virtuální" : "Kabel",
                        Vpn = vpn,
                        Ip = u.Address,
                        Prefix = u.PrefixLength,
                        MacBytes = n.GetPhysicalAddress().GetAddressBytes(),
                        Speed = n.Speed,
                        Gateway = p.GatewayAddresses.Select(g => g.Address)
                            .FirstOrDefault(g => g.AddressFamily == AddressFamily.InterNetwork && !g.Equals(IPAddress.Any)),
                        Dns = p.DnsAddresses.Where(d => d.AddressFamily == AddressFamily.InterNetwork).ToList()
                    });
                }
            }
            return list.OrderBy(n => n.Vpn).ThenBy(n => n.Gateway == null).ToList();
        }

        /// <summary>Veřejná adresa a kód země tak, jak je vidí internet. Se zapnutou VPN jde obvykle o adresu VPN.</summary>
        public static string[] PublicIp()
        {
            foreach (string url in new[] { "https://1.1.1.1/cdn-cgi/trace", "https://www.cloudflare.com/cdn-cgi/trace" })
            {
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create(url);
                    req.Timeout = 6000;
                    req.UserAgent = "Kami-Scanner";
                    using (WebResponse resp = req.GetResponse())
                    using (var r = new StreamReader(resp.GetResponseStream()))
                    {
                        string t = r.ReadToEnd();
                        Match ip = Regex.Match(t, @"^ip=(\S+)", RegexOptions.Multiline), loc = Regex.Match(t, @"^loc=(\S+)", RegexOptions.Multiline);
                        if (ip.Success) return new[] { ip.Groups[1].Value, loc.Groups[1].Value };
                    }
                }
                catch (WebException) { }
            }
            return null;
        }
    }
}
