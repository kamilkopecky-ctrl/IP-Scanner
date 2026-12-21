using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace IpScanner
{
    /// <summary>Hledání zařízení v síti, jejich názvů a otevřených portů.</summary>
    static class Scanner
    {
        public static async Task Scan(List<IPAddress> ips, bool ports, Action<HostInfo> found, Action<int> progress, CancellationToken ct)
        {
            Task<Dictionary<string, List<string[]>>> ssdp = Task.Run(() => Ssdp(ct)), bonjour = Task.Run(() => Identify.Bonjour(ct));
            var own = new Dictionary<string, NicInfo>();
            foreach (NicInfo n in NetInfo.Adapters()) own[n.Ip.ToString()] = n;

            int done = 0;
            var gate = new SemaphoreSlim(64); // neuvolňuje se: po zastavení ho ještě dokončují rozběhnuté dotazy
            {
                var tasks = new List<Task>();
                foreach (IPAddress ip in ips)
                {
                    IPAddress addr = ip;
                    tasks.Add(Task.Run(async () =>
                    {
                        await gate.WaitAsync(ct);
                        try
                        {
                            HostInfo h = await Probe(addr, own, ct);
                            if (h != null)
                            {
                                h.Name = await ResolveName(addr);
                                if (Regex.IsMatch(h.Name, "^([0-9a-fA-F]{2}:){5}[0-9a-fA-F]{2}$"))
                                {
                                    // Některé routery vracejí místo názvu MAC adresu
                                    if (h.Mac == "")
                                    {
                                        h.Mac = h.Name.ToUpperInvariant();
                                        h.Vendor = Oui.Lookup(h.Mac.Split(':').Select(x => Convert.ToByte(x, 16)).ToArray());
                                    }
                                    h.Name = "";
                                }
                                if (ports) h.Ports = await ScanPorts(addr, PortNames.Common, 700, 50, null, null, ct);
                                foreach (Dictionary<string, List<string[]>> source in new[] { await ssdp, await bonjour })
                                {
                                    List<string[]> facts;
                                    if (source.TryGetValue(addr.ToString(), out facts))
                                        foreach (string[] f in facts) h.Fact(f[0], f[1]);
                                }
                                await Task.Run(() => Identify.Enrich(h));
                                h.Kind = Identify.Classify(h);
                                ct.ThrowIfCancellationRequested();
                                found(h);
                            }
                        }
                        finally
                        {
                            gate.Release();
                            int d = Interlocked.Increment(ref done);
                            if (!ct.IsCancellationRequested) progress(d);
                        }
                    }));
                }
                // Zastavení nečeká na rozběhnuté dotazy, jejich výsledky se zahodí
                var stop = new TaskCompletionSource<bool>();
                using (ct.Register(() => stop.TrySetResult(true)))
                {
                    Task all = Task.WhenAll(tasks);
                    await Task.WhenAny(all, stop.Task);
                    ct.ThrowIfCancellationRequested();
                    await all;
                }
            }
        }

        static int pings;

        /// <summary>
        /// Počká na rozběhnuté pingy. Kdyby proces skončil dřív, Windows by odpovědi zapsal do uvolněné paměti
        /// a program by spadl.
        /// </summary>
        public static void WaitForPings()
        {
            SpinWait.SpinUntil(() => Volatile.Read(ref pings) == 0, 3000);
        }

        static async Task<HostInfo> Probe(IPAddress ip, Dictionary<string, NicInfo> own, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var h = new HostInfo { Ip = ip };
            NicInfo mine;
            bool isMine = own.TryGetValue(ip.ToString(), out mine);
            bool alive = isMine;

            using (var ping = new Ping())
            {
                for (int i = 0; i < 2 && h.Ping == null && !ct.IsCancellationRequested; i++)
                {
                    Interlocked.Increment(ref pings);
                    try
                    {
                        PingReply r = await ping.SendPingAsync(ip, 800);
                        if (r.Status == IPStatus.Success)
                        {
                            h.Ping = r.RoundtripTime;
                            if (r.Options != null && !isMine) h.Ttl = r.Options.Ttl;
                        }
                    }
                    catch (PingException) { }
                    finally { Interlocked.Decrement(ref pings); }
                }
            }
            ct.ThrowIfCancellationRequested();
            alive |= h.Ping != null;

            // ARP najde i zařízení, která na ping neodpovídají (mobily, Windows s firewallem)
            byte[] mac = null;
            if (isMine) mac = mine.MacBytes;
            else if (own.Values.Any(n => n.Contains(ip)))
                mac = await Task.Factory.StartNew(() => Native.Arp(ip), TaskCreationOptions.LongRunning);
            for (int i = 0; i < 3 && mac == null && h.Ping != null && own.Values.Any(n => n.Contains(ip)); i++)
                mac = await Task.Factory.StartNew(() => Native.Arp(ip), TaskCreationOptions.LongRunning); // úsporná zařízení odpovídají na více pokusů
            if (mac != null && mac.Length == 6)
            {
                alive = true;
                h.Mac = Util.Mac(mac);
                h.Vendor = Oui.Lookup(mac);
            }
            if (!alive) return null;

            if (isMine) h.Note = "Tento počítač";
            else if (own.Values.Any(n => n.Gateway != null && n.Gateway.Equals(ip))) h.Note = "Router (výchozí brána)";
            return h;
        }

        // ---------- Názvy ----------
        static async Task<string> ResolveName(IPAddress ip)
        {
            Task<string> dns = Task.Run(() => DnsName(ip));
            Task<string> nb = Task.Run(() => NetBiosName(ip));
            Task<string> md = Task.Run(() => MdnsName(ip));
            await Task.WhenAny(dns, Task.Delay(4000));
            string name = dns.IsCompleted ? dns.Result : "";
            if (name == "") name = await nb;
            if (name == "") name = await md;
            return name;
        }

        internal static string DnsName(IPAddress ip)
        {
            try
            {
                string n = Dns.GetHostEntry(ip).HostName;
                return n == ip.ToString() ? "" : n;
            }
            catch (SocketException) { return ""; }
        }

        static byte[] Ask(IPAddress ip, int port, byte[] query)
        {
            try
            {
                using (var u = new UdpClient(AddressFamily.InterNetwork))
                {
                    u.Client.ReceiveTimeout = 1200;
                    u.Connect(ip, port); // přijme odpověď jen od dotázaného zařízení
                    u.Send(query, query.Length);
                    IPEndPoint ep = null;
                    return u.Receive(ref ep);
                }
            }
            catch (SocketException) { return null; }
        }

        static string NetBiosName(IPAddress ip)
        {
            var q = new byte[50];
            q[1] = 1; q[5] = 1; q[12] = 32; q[13] = (byte)'C'; q[14] = (byte)'K';
            for (int i = 15; i < 45; i++) q[i] = (byte)'A';
            q[47] = 0x21; q[49] = 1;
            byte[] r = Ask(ip, 137, q);
            if (r == null || r.Length < 57) return "";
            int count = r[56];
            for (int i = 0; i < count && 57 + i * 18 + 18 <= r.Length; i++)
            {
                int o = 57 + i * 18;
                bool group = (r[o + 16] & 0x80) != 0;
                if (r[o + 15] == 0 && !group) return Encoding.ASCII.GetString(r, o, 15).Trim();
            }
            return "";
        }

        static string MdnsName(IPAddress ip)
        {
            var q = new List<byte> { 0, 1, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
            foreach (string label in ip.ToString().Split('.').Reverse().Concat(new[] { "in-addr", "arpa" }))
            {
                q.Add((byte)label.Length);
                q.AddRange(Encoding.ASCII.GetBytes(label));
            }
            q.AddRange(new byte[] { 0, 0, 12, 0, 1 });
            byte[] r = Ask(ip, 5353, q.ToArray());
            if (r == null || r.Length < 12) return "";
            try
            {
                int pos = 12;
                for (int i = 0; i < (r[4] << 8 | r[5]); i++) { ReadName(r, ref pos); pos += 4; }
                for (int i = 0; i < (r[6] << 8 | r[7]); i++)
                {
                    ReadName(r, ref pos);
                    int type = r[pos] << 8 | r[pos + 1], len = r[pos + 8] << 8 | r[pos + 9];
                    pos += 10;
                    int data = pos;
                    if (type == 12) return ReadName(r, ref data);
                    pos += len;
                }
            }
            catch (IndexOutOfRangeException) { }      // poškozená odpověď
            catch (ArgumentException) { }
            return "";
        }

        internal static string ReadName(byte[] r, ref int pos)
        {
            var parts = new List<string>();
            int p = pos, jumps = 0;
            bool jumped = false;
            while (r[p] != 0)
            {
                if ((r[p] & 0xC0) == 0xC0)
                {
                    int target = (r[p] & 0x3F) << 8 | r[p + 1];
                    if (!jumped) pos = p + 2;
                    jumped = true;
                    if (++jumps > 10) break;
                    p = target;
                    continue;
                }
                parts.Add(Encoding.UTF8.GetString(r, p + 1, r[p]));
                p += r[p] + 1;
            }
            if (!jumped) pos = p + 1;
            return string.Join(".", parts);
        }

        /// <summary>UPnP: televize, routery, reproduktory a podobně samy ohlásí název a model.</summary>
        static Dictionary<string, List<string[]>> Ssdp(CancellationToken ct)
        {
            var locations = new Dictionary<string, HashSet<string>>();
            byte[] msg = Encoding.ASCII.GetBytes("M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\nST: upnp:rootdevice\r\n\r\n");
            foreach (NicInfo nic in NetInfo.Adapters())
            {
                try
                {
                    using (var u = new UdpClient(new IPEndPoint(nic.Ip, 0)))
                    {
                        u.Client.ReceiveTimeout = 500;
                        var target = new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900);
                        u.Send(msg, msg.Length, target);
                        u.Send(msg, msg.Length, target);
                        DateTime end = DateTime.UtcNow.AddSeconds(3);
                        while (DateTime.UtcNow < end && !ct.IsCancellationRequested)
                        {
                            try
                            {
                                IPEndPoint ep = null;
                                string text = Encoding.UTF8.GetString(u.Receive(ref ep));
                                Match m = Regex.Match(text, @"^LOCATION:\s*(\S+)", RegexOptions.IgnoreCase | RegexOptions.Multiline);
                                Uri uri;
                                // Popis se stahuje jen přímo ze zařízení, které odpovědělo
                                if (m.Success && Uri.TryCreate(m.Groups[1].Value, UriKind.Absolute, out uri) && uri.Scheme == "http" && uri.Host == ep.Address.ToString())
                                {
                                    HashSet<string> set;
                                    if (!locations.TryGetValue(uri.Host, out set)) locations[uri.Host] = set = new HashSet<string>();
                                    if (set.Count < 3) set.Add(uri.ToString());
                                }
                            }
                            catch (SocketException e) { if (e.SocketErrorCode != SocketError.TimedOut) break; }
                        }
                    }
                }
                catch (SocketException) { } // adaptér bez multicastu (některé VPN)
            }

            var result = new ConcurrentDictionary<string, List<string[]>>();
            Parallel.ForEach(locations, kv =>
            {
                foreach (string url in kv.Value)
                {
                    List<string[]> d = Describe(url);
                    if (d.Count > 0) { result[kv.Key] = d; break; }
                }
            });
            return new Dictionary<string, List<string[]>>(result);
        }

        static List<string[]> Describe(string url)
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Timeout = req.ReadWriteTimeout = 2000;
                req.AllowAutoRedirect = false;
                req.Proxy = null;
                using (WebResponse resp = req.GetResponse())
                using (var r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    var buf = new char[65536];
                    string xml = new string(buf, 0, r.ReadBlock(buf, 0, buf.Length));
                    return new[]
                    {
                        new[] { "Název", Tag(xml, "friendlyName") }, new[] { "Výrobce zařízení", Tag(xml, "manufacturer") }, new[] { "Model", Tag(xml, "modelName") },
                        new[] { "Popis", Tag(xml, "modelDescription") }, new[] { "Číslo modelu", Tag(xml, "modelNumber") }
                    }.Where(f => f[1] != "").ToList();
                }
            }
            catch (WebException) { return new List<string[]>(); }
            catch (IOException) { return new List<string[]>(); }
        }

        static string Tag(string xml, string tag)
        {
            Match m = Regex.Match(xml, "<" + tag + @">\s*([^<]*?)\s*</" + tag + ">");
            return m.Success ? WebUtility.HtmlDecode(m.Groups[1].Value) : "";
        }

        // ---------- Porty ----------
        public static async Task<List<int>> ScanPorts(IPAddress ip, List<int> ports, int timeout, int parallel, Action<int> open, Action<int> progress, CancellationToken ct)
        {
            var result = new ConcurrentBag<int>();
            int next = -1, done = 0;
            var workers = Enumerable.Range(0, Math.Min(parallel, ports.Count)).Select(async _ =>
            {
                int i;
                while ((i = Interlocked.Increment(ref next)) < ports.Count)
                {
                    ct.ThrowIfCancellationRequested();
                    if (await IsOpen(ip, ports[i], timeout).ConfigureAwait(false))
                    {
                        result.Add(ports[i]);
                        if (open != null) open(ports[i]);
                    }
                    int d = Interlocked.Increment(ref done);
                    if (progress != null) progress(d);
                }
            }).ToList();
            await Task.WhenAll(workers).ConfigureAwait(false);
            return result.OrderBy(p => p).ToList();
        }

        static Task<bool> IsOpen(IPAddress ip, int port, int timeout)
        {
            var tcs = new TaskCompletionSource<bool>();
            var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            var e = new SocketAsyncEventArgs { RemoteEndPoint = new IPEndPoint(ip, port) };
            var timer = new Timer(_ => tcs.TrySetResult(false), null, timeout, Timeout.Infinite);
            e.Completed += (o, a) => tcs.TrySetResult(a.SocketError == SocketError.Success);
            try
            {
                if (!s.ConnectAsync(e)) tcs.TrySetResult(e.SocketError == SocketError.Success);
            }
            catch (SocketException) { tcs.TrySetResult(false); }
            return tcs.Task.ContinueWith(t =>
            {
                timer.Dispose();
                s.Dispose();
                e.Dispose();
                return t.Result;
            }, TaskScheduler.Default);
        }
    }
}
