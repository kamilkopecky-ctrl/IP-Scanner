using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;

namespace IpScanner
{
    class SpeedResult
    {
        public DateTime Time;
        public double Down;                      // Mb/s
        public double? Up;                       // Mb/s, null = nezměřeno
        public double? Ping, Jitter, LoadedPing; // ms
        public int Loss;                         // %
    }

    /// <summary>Měření skutečné rychlosti internetu: přenáší data a počítá, kolik jich opravdu prošlo.</summary>
    static class Internet
    {
        // Každý server přijme jinak velký požadavek a po častém měření může odmítat, proto jsou tu záložní
        static readonly KeyValuePair<string, int>[] UploadUrls =
        {
            new KeyValuePair<string, int>("https://speed.cloudflare.com/__up", 50000000),
            new KeyValuePair<string, int>("https://amsspeed.sharktech.net/backend/empty.php", 10000000),
            new KeyValuePair<string, int>("https://speedtest1.sox.rs/librespeed/backend/empty.php", 10000000)
        };
        const string PingHost = "1.1.1.1";

        // Veřejné zdroje určené k měření rychlosti; další skupina se použije, když předchozí selže.
        // Hetzner povoluje dvě spojení na server, proto se čtyři spojení dělí mezi dva.
        static readonly string[][] DownloadUrls =
        {
            new[] { "https://nbg1-speed.hetzner.com/1GB.bin", "https://fsn1-speed.hetzner.com/1GB.bin" },
            new[] { "https://proof.ovh.net/files/1Gb.dat" },
            new[] { "https://fra.speedtest.clouvider.net/backend/garbage.php?ckSize=100" }
        };

        /// <param name="seconds">Délka stahování i odesílání.</param>
        /// <param name="live">Průběžně hlásí fázi (ping, down, up) a okamžitou rychlost.</param>
        public static SpeedResult Measure(double seconds, Action<string, double> live, CancellationToken ct)
        {
            var r = new SpeedResult { Time = DateTime.Now };
            live("ping", 0);
            var idle = new List<double>();
            const int Pings = 10;
            for (int i = 0; i < Pings; i++)
            {
                ct.ThrowIfCancellationRequested();
                double? ms = PingOnce();
                if (ms != null) idle.Add(ms.Value);
                Thread.Sleep(60);
            }
            r.Loss = (Pings - idle.Count) * 100 / Pings;
            if (idle.Count > 0) r.Ping = Median(idle);
            if (idle.Count > 1) r.Jitter = idle.Zip(idle.Skip(1), (a, b) => Math.Abs(a - b)).Average();

            // Odezva při plném vytížení linky prozradí, zda se při stahování zasekávají hovory a hry
            var loaded = new List<double>();
            bool stop = false;
            Task pinger = Task.Factory.StartNew(() =>
            {
                Thread.Sleep(1000);
                while (!Volatile.Read(ref stop))
                {
                    double? ms = PingOnce();
                    if (ms != null) loaded.Add(ms.Value);
                    Thread.Sleep(150);
                }
            }, TaskCreationOptions.LongRunning);
            try
            {
                for (int i = 0; ; i++)
                {
                    try { r.Down = Transfer(DownloadUrls[i], false, seconds, v => live("down", v), ct); break; }
                    catch (WebException) { if (i == DownloadUrls.Length - 1) throw; }
                }
            }
            finally
            {
                Volatile.Write(ref stop, true);
                pinger.Wait();
            }
            if (loaded.Count > 0) r.LoadedPing = Median(loaded);
            live("down", r.Down);
            for (int i = 0; ; i++)
            {
                try { r.Up = Transfer(new[] { UploadUrls[i].Key }, true, seconds, v => live("up", v), ct, UploadUrls[i].Value); break; }
                catch (WebException) { if (i == UploadUrls.Length - 1) break; } // stahování je změřené, výsledek platí i bez odesílání
            }
            live("up", r.Up ?? 0);
            return r;
        }

        static double? PingOnce()
        {
            using (var p = new Ping())
            {
                try
                {
                    var sw = Stopwatch.StartNew();
                    PingReply reply = p.Send(PingHost, 1000);
                    return reply.Status == IPStatus.Success ? sw.Elapsed.TotalMilliseconds : (double?)null;
                }
                catch (PingException) { return null; }
            }
        }

        static double Median(List<double> v) { return v.OrderBy(x => x).ElementAt(v.Count / 2); }

        static double Transfer(string[] urls, bool upload, double seconds, Action<double> live, CancellationToken ct, int chunk = 0)
        {
            const double Warmup = 1; // rozběh spojení se do výsledku nepočítá
            long bytes = 0;
            Exception error = null;
            bool stop = false;
            var requests = new HashSet<HttpWebRequest>();

            int alive = 4;
            ParameterizedThreadStart work = url =>
            {
                try
                {
                    var buf = new byte[65536];
                    while (!Volatile.Read(ref stop))
                    {
                        var req = (HttpWebRequest)WebRequest.Create((string)url);
                        req.UserAgent = "Kami-Scanner";
                        req.Timeout = req.ReadWriteTimeout = 10000;
                        lock (requests) requests.Add(req);
                        if (upload)
                        {
                            req.Method = "POST";
                            req.ContentType = "application/octet-stream";
                            req.AllowWriteStreamBuffering = false;
                            req.ContentLength = chunk;
                            Stream s = req.GetRequestStream();
                            for (int left = chunk; left > 0 && !Volatile.Read(ref stop);)
                            {
                                int n = Math.Min(left, buf.Length);
                                s.Write(buf, 0, n);
                                left -= n;
                                Interlocked.Add(ref bytes, n);
                            }
                            if (Volatile.Read(ref stop)) return; // nedokončený požadavek zruší Abort níže
                            req.GetResponse().Close();
                        }
                        else
                        {
                            using (WebResponse resp = req.GetResponse())
                            using (Stream s = resp.GetResponseStream())
                            {
                                int n;
                                while (!Volatile.Read(ref stop) && (n = s.Read(buf, 0, buf.Length)) > 0) Interlocked.Add(ref bytes, n);
                                if (Volatile.Read(ref stop)) req.Abort();
                            }
                        }
                        lock (requests) requests.Remove(req);
                    }
                }
                catch (Exception e) { if (!Volatile.Read(ref stop)) Interlocked.CompareExchange(ref error, e, null); }
                finally { Interlocked.Decrement(ref alive); }
            };
            Thread[] threads = Enumerable.Range(0, 4).Select(_ => new Thread(work) { IsBackground = true }).ToArray();

            var sw = Stopwatch.StartNew();
            var samples = new Queue<KeyValuePair<double, long>>(); // poslední sekunda pro živý údaj
            double t0 = -1, t = 0;
            long b0 = 0, b = 0;
            for (int i = 0; i < threads.Length; i++) threads[i].Start(urls[i % urls.Length]);
            try
            {
                while (t < seconds && Volatile.Read(ref alive) > 0) // odmítnuté spojení nevadí, dokud běží ostatní
                {
                    ct.WaitHandle.WaitOne(100);
                    ct.ThrowIfCancellationRequested();
                    t = sw.Elapsed.TotalSeconds;
                    b = Interlocked.Read(ref bytes);
                    if (t0 < 0 && t >= Warmup) { t0 = t; b0 = b; }
                    samples.Enqueue(new KeyValuePair<double, long>(t, b));
                    while (samples.Count > 10) samples.Dequeue();
                    KeyValuePair<double, long> first = samples.Peek();
                    if (t > first.Key) live((b - first.Value) * 8 / 1e6 / (t - first.Key));
                }
            }
            finally
            {
                Volatile.Write(ref stop, true);
                HttpWebRequest[] open;
                lock (requests) open = requests.ToArray();
                foreach (HttpWebRequest req in open) req.Abort();
            }
            if (t0 < 0 || t - t0 < 1.5 || b == b0)
                throw new WebException(L.T("Měření rychlosti selhalo") + (error == null ? L.T(": server neodpovídá.") : ": " + error.Message));
            return (b - b0) * 8 / 1e6 / (t - t0);
        }
    }

    /// <summary>Historie měření a nastavení ve složce uživatele.</summary>
    static class Store
    {
        static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kami-Scanner");
        static readonly string History = Path.Combine(Dir, "rychlost.csv"), NoAuto = Path.Combine(Dir, "nemerit-pri-spusteni");

        public static bool AutoMeasure
        {
            get { return !File.Exists(NoAuto); }
            set
            {
                Directory.CreateDirectory(Dir);
                if (value) File.Delete(NoAuto);
                else File.WriteAllText(NoAuto, "");
            }
        }

        public static void Add(SpeedResult r)
        {
            Directory.CreateDirectory(Dir);
            File.AppendAllText(History, string.Format(CultureInfo.InvariantCulture, "{0:s};{1:0.0};{2:0.0}\r\n", r.Time, r.Down, r.Up));
        }

        /// <summary>Poslední uložené měření, nebo null.</summary>
        public static SpeedResult Last()
        {
            if (!File.Exists(History)) return null;
            string[] p = (File.ReadLines(History).LastOrDefault() ?? "").Split(';');
            DateTime time;
            double down, up;
            if (p.Length != 3 || !DateTime.TryParse(p[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out time) ||
                !double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out down) ||
                !double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out up)) return null;
            return new SpeedResult { Time = time, Down = down, Up = up };
        }
    }
}
