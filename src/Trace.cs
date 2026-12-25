using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace IpScanner
{
    class Hop
    {
        public int Number;
        public IPAddress Ip;    // null = uzel neodpověděl
        public string Name = "";
        public double? Ms;
        public bool Target;

        public string Zone
        {
            get
            {
                if (Ip == null) return L.T("neodpovídá");
                if (Target) return L.T("cíl");
                uint v = Util.ToUInt(Ip);
                return L.T(v >> 22 == 0x191 ? "síť poskytovatele" : Util.IsPrivate(v) ? "místní nebo vnitřní síť" : "internet");
            }
        }
    }

    /// <summary>Trasování: zjistí, přes které routery vede cesta k cíli.</summary>
    static class Trace
    {
        public static async Task<bool> Run(string host, Action<Hop> found, CancellationToken ct)
        {
            IPAddress target;
            try
            {
                target = (await Dns.GetHostAddressesAsync(host)).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
            }
            catch (SocketException) { target = null; }
            if (target == null) throw new Exception("Adresa „" + host + "“ nebyla nalezena.");

            return await Task.Run(() =>
            {
                int silent = 0;
                for (int ttl = 1; ttl <= 30 && silent < 6; ttl++)
                {
                    Hop h = Probe(target, ttl, ct);
                    silent = h.Ip == null ? silent + 1 : 0;
                    found(h);
                    if (h.Target) return true;
                }
                return false;
            });
        }

        static Hop Probe(IPAddress target, int ttl, CancellationToken ct)
        {
            var h = new Hop { Number = ttl };
            var data = new byte[32];
            using (var p = new Ping())
            {
                for (int i = 0; i < 3; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        var sw = Stopwatch.StartNew(); // Windows u mezilehlých uzlů čas nevrací
                        PingReply r = p.Send(target, 1000, data, new PingOptions(ttl, true));
                        double ms = sw.Elapsed.TotalMilliseconds;
                        if (r.Status != IPStatus.TtlExpired && r.Status != IPStatus.TimeExceeded && r.Status != IPStatus.Success) continue;
                        h.Ip = r.Address;
                        h.Target = r.Status == IPStatus.Success;
                        if (h.Ms == null || ms < h.Ms) h.Ms = ms;
                    }
                    catch (PingException) { }
                }
            }
            if (h.Ip != null)
            {
                Task<string> name = Task.Run(() => Scanner.DnsName(h.Ip));
                if (name.Wait(1500)) h.Name = name.Result;
            }
            return h;
        }
    }
}
