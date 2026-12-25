using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using ShapePath = System.IO.Path;

namespace IpScanner
{
    // Řádky tabulek; veřejné vlastnosti kvůli datovým vazbám WPF
    public class FactRow { public string Key { get; set; } public string Value { get; set; } }

    public class HostRow
    {
        internal HostInfo Host;
        public string Glyph { get; set; }
        public string Kind { get; set; }
        public string Title { get; set; }
        public string Ip { get; set; }
        public uint Sort { get; set; }
        public string Vendor { get; set; }
        public string Mac { get; set; }
        public string Ping { get; set; }
        public long PingSort { get; set; }
        public string Ports { get; set; }
        public Brush Picture { get; set; } // vlastní obrázek, jinak null a zobrazí se ikona
    }

    public class PortRow { public int Port { get; set; } public string Service { get; set; } public string Address { get; set; } public string Program { get; set; } }

    public class RadioRow
    {
        public string Name { get; set; }
        public string Address { get; set; }
        public string Kind { get; set; }
        public string Type { get; set; }
        public string Vendor { get; set; }
        public string Signal { get; set; }
        public int SignalSort { get; set; }
        public double Bar { get; set; }
        public int Channel { get; set; }
        public string State { get; set; }
    }

    public class HopRow
    {
        public int Number { get; set; }
        public string Title { get; set; }
        public string Sub { get; set; }
        public string Zone { get; set; }
        public double Bar { get; set; }
        public string Time { get; set; }
        public Brush Fill { get; set; }
    }

    class MainWindow
    {
        const int PageMap = 1, PageHosts = 2, PageTrace = 3, PagePorts = 4, PageBt = 5, PageWifi = 6;
        static readonly Brush Card = Hex("#191919"), Node = Hex("#2b2b2b"), Wire = Hex("#474747"), Ink = Hex("#efefef"), Muted = Hex("#9c9c9c"), Blue = Hex("#338ced"), Deep = Hex("#2070c4");

        public readonly Window Win;
        readonly TrafficChart chart = new TrafficChart();
        readonly ObservableCollection<HostRow> hosts = new ObservableCollection<HostRow>();
        readonly ObservableCollection<PortRow> ports = new ObservableCollection<PortRow>();
        readonly ObservableCollection<FactRow> pcFacts = new ObservableCollection<FactRow>();
        readonly Dictionary<string, CancellationTokenSource> running = new Dictionary<string, CancellationTokenSource>();
        List<NicInfo> nics = new List<NicInfo>();
        string publicIp = "";
        HostInfo selected;
        bool scanned, editing;
        readonly Dictionary<string, Brush> pictures = new Dictionary<string, Brush>(); // načtené obrázky podle klíče zařízení

        // Živý přenos
        NetworkInterface trafficNic;
        long lastIn, lastOut;
        DateTime lastTime;

        static Brush Hex(string s)
        {
            var b = (Brush)new BrushConverter().ConvertFromString(s);
            b.Freeze();
            return b;
        }

        T Get<T>(string name) where T : class { return (T)Win.FindName(name); }
        void Click(string name, Action a) { Get<Button>(name).Click += (s, e) => a(); }
        void SetText(string name, string text) { Get<TextBlock>(name).Text = text; }
        void Post(Action a) { Win.Dispatcher.BeginInvoke(a); }

        public MainWindow()
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("window.xaml"))
                Win = (Window)XamlReader.Load(s);
            L.Translate(Win);
            // Zvolený jazyk má modré tlačítko, druhý šedé; přepnutí program spustí znovu
            Style soft = (Style)Win.FindResource("Soft");
            (L.En ? Get<Button>("LangCs") : Get<Button>("LangEn")).Style = soft;
            Click("LangCs", () => SwitchLanguage(false));
            Click("LangEn", () => SwitchLanguage(true));

            Get<Border>("ChartHost").Child = chart;
            Get<DataGrid>("Hosts").ItemsSource = hosts;
            Get<DataGrid>("Ports").ItemsSource = ports;
            Get<ItemsControl>("PcFacts").ItemsSource = pcFacts;

            Get<ListBox>("Nav").SelectionChanged += (s, e) => ShowPage();
            var auto = Get<CheckBox>("Auto");
            auto.IsChecked = Store.AutoMeasure;
            auto.Click += (s, e) => Store.AutoMeasure = auto.IsChecked == true;

            Click("Measure", () => Measure(8));
            Click("Bench", Benchmark);
            Click("MapScan", ScanHosts);
            Click("Scan", ScanHosts);
            Click("Csv", SaveCsv);
            Click("TraceGo", TraceRoute);
            foreach (string n in new[] { "TraceA", "TraceB", "TraceC" })
            {
                var b = Get<Button>(n);
                b.Click += (s, e) => { Get<TextBox>("TraceHost").Text = (string)b.Content; TraceRoute(); };
            }
            Click("PortScan", ScanPorts);
            Click("LocalPorts", ShowLocalPorts);
            Click("BtScan", ScanBluetooth);
            Click("WifiScan", ScanWifi);
            OnEnter("Range", ScanHosts);
            OnEnter("TraceHost", TraceRoute);
            OnEnter("PortHost", ScanPorts);
            OnEnter("PortRange", ScanPorts);

            Get<DataGrid>("Hosts").SelectionChanged += (s, e) =>
            {
                var row = Get<DataGrid>("Hosts").SelectedItem as HostRow;
                if (row != null) Select(row.Host);
            };
            Click("DetailClose", () => Select(null));
            Click("DetailWeb", () => Process.Start(WebUrl(selected)));
            Click("DetailPorts", () => { Get<TextBox>("PortHost").Text = selected.Ip.ToString(); Get<TextBox>("PortRange").Text = "1-10000"; Go(PagePorts); ScanPorts(); });
            Click("DetailTrace", () => { Get<TextBox>("TraceHost").Text = selected.Ip.ToString(); Go(PageTrace); TraceRoute(); });
            Click("Support", () => Process.Start("https://buymeacoffee.com/kopeckyk"));
            Click("DetailRename", StartRename);
            Click("DetailPicture", ChoosePicture);
            Click("DetailNoPicture", () => { Change(selected, () => Labels.RemovePicture(selected.Key)); });
            Get<Grid>("DetailPic").MouseLeftButtonUp += (s, e) => ChoosePicture();
            var edit = Get<TextBox>("DetailEdit");
            edit.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) { FinishRename(true); e.Handled = true; }
                else if (e.Key == Key.Escape) { FinishRename(false); e.Handled = true; }
            };
            edit.LostKeyboardFocus += (s, e) => FinishRename(true);

            Get<ScrollViewer>("MapScroll").SizeChanged += (s, e) => DrawMap();
            Win.SourceInitialized += (s, e) => DarkTitle();
            Win.Loaded += (s, e) => Start();
            Win.Closed += (s, e) => { foreach (CancellationTokenSource c in running.Values.ToList()) c.Cancel(); };
        }

        void SwitchLanguage(bool en)
        {
            if (en == L.En) return;
            try
            {
                L.Save(en);
                Process.Start(Assembly.GetExecutingAssembly().Location);
                Win.Close();
            }
            catch (Exception e) { Status(L.F("Nepodařilo se: {0}", e.Message)); }
        }

        void OnEnter(string box, Action a) { Get<TextBox>(box).KeyDown += (s, e) => { if (e.Key == Key.Enter) a(); }; }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        void DarkTitle()
        {
            int on = 1;
            DwmSetWindowAttribute(new WindowInteropHelper(Win).Handle, 20, ref on, 4);
        }

        void Start()
        {
            SpeedResult last = Store.Last();
            if (last != null)
            {
                ShowSpeed(last.Down, last.Up);
                SetText("MeasureText", L.F("Poslední měření: {0}", L.Date(last.Time)));
            }
            else SetText("MeasureText", L.T("Zatím nezměřeno."));

            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            t.Tick += (s, e) => Traffic();
            t.Start();

            // Připojení VPN nebo přechod na jinou síť se promítne samo
            var changed = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            changed.Tick += (s, e) => { changed.Stop(); LoadNetwork(); };
            NetworkAddressChangedEventHandler handler = (s, e) => Post(() => { changed.Stop(); changed.Start(); });
            NetworkChange.NetworkAddressChanged += handler;
            Win.Closed += (s, e) => { NetworkChange.NetworkAddressChanged -= handler; t.Stop(); };

            LoadNetwork();
            LoadHardware();
            if (Store.AutoMeasure) Measure(4);
        }

        // ---------- Stránky a stav ----------
        void Go(int page) { Get<ListBox>("Nav").SelectedIndex = page; }

        void ShowPage()
        {
            int page = Get<ListBox>("Nav").SelectedIndex;
            UIElementCollection pages = Get<Grid>("Pages").Children;
            for (int i = 0; i < pages.Count; i++) pages[i].Visibility = i == page ? Visibility.Visible : Visibility.Collapsed;
            ShowDetail();
            if ((page == PageMap || page == PageHosts) && !scanned) ScanHosts();
            // Při první návštěvě začne hledat sám, jinak by stránka zůstala prázdná a dole by visel stav jiné stránky
            if (page == PageBt && Get<DataGrid>("Bt").ItemsSource == null && Get<Button>("BtScan").IsEnabled) ScanBluetooth();
            if (page == PageWifi && Get<DataGrid>("Wifi").ItemsSource == null && Get<Button>("WifiScan").IsEnabled) ScanWifi();
        }

        void Status(string text) { SetText("Status", text); }

        void Progress(double? value)
        {
            var bar = Get<ProgressBar>("Progress");
            bar.Visibility = running.Keys.Any(k => k != "Measure") ? Visibility.Visible : Visibility.Hidden;
            bar.IsIndeterminate = value == null;
            if (value != null) bar.Value = value.Value;
        }

        /// <summary>Spustí úlohu tlačítka; další kliknutí ji zastaví. Chyby vypíše do stavového řádku.</summary>
        async void Run(string button, Func<CancellationToken, Task> work, params string[] sameJob)
        {
            CancellationTokenSource old;
            if (running.TryGetValue(button, out old)) { old.Cancel(); return; }
            var cts = running[button] = new CancellationTokenSource();
            List<Button> buttons = new[] { button }.Concat(sameJob).Select(Get<Button>).ToList();
            List<object> labels = buttons.Select(b => b.Content).ToList();
            foreach (Button b in buttons) b.Content = L.T("Zastavit");
            Progress(null);
            try { await work(cts.Token); }
            catch (OperationCanceledException) { Status(L.T("Zastaveno")); }
            catch (Exception e)
            {
                var a = e as AggregateException;
                Status(L.F("Nepodařilo se: {0}", (a != null ? a.Flatten().InnerException : e).Message));
            }
            running.Remove(button);
            for (int i = 0; i < buttons.Count; i++) buttons[i].Content = labels[i];
            Progress(0);
        }

        // ---------- Rychlost ----------
        static string Num(double v) { return v >= 100 ? v.ToString("0") : v.ToString("0.0"); }
        static string Ms(double? v) { return v == null ? "–" : v.Value.ToString("0.0") + " ms"; }

        void ShowSpeed(double down, double? up)
        {
            SetText("Down", Num(down));
            SetText("Up", up == null ? "–" : Num(up.Value));
        }

        void Measure(double seconds)
        {
            Run("Measure", async ct =>
            {
                foreach (string n in new[] { "Down", "Up", "PingT", "JitterT", "LoadedT", "LossT" }) SetText(n, "–");
                var bar = Get<ProgressBar>("MeasureBar");
                var sw = Stopwatch.StartNew();
                double total = seconds * 2 + 1;
                try
                {
                    SpeedResult r = await Task.Run(() => Internet.Measure(seconds, (phase, v) => Post(() =>
                    {
                        if (ct.IsCancellationRequested) return;
                        bar.Value = Math.Min(98, sw.Elapsed.TotalSeconds / total * 100);
                        SetText("MeasureText", L.T(phase == "ping" ? "Měřím odezvu…" : phase == "down" ? "Měřím stahování…" : "Měřím odesílání…"));
                        if (phase == "down") SetText("Down", Num(v));
                        if (phase == "up") SetText("Up", Num(v));
                    }), ct));
                    await Win.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background); // nejdřív doběhnou průběžné údaje
                    ShowSpeed(r.Down, r.Up);
                    SetText("PingT", Ms(r.Ping));
                    SetText("JitterT", Ms(r.Jitter));
                    SetText("LoadedT", Ms(r.LoadedPing));
                    SetText("LossT", r.Loss + " %");
                    SetText("MeasureText", L.F("Změřeno {0} skutečným přenosem dat.", L.Date(r.Time)) +
                        (nics.Any(n => n.Vpn) ? L.T(" Měřeno přes připojenou VPN.") : ""));
                    if (r.Up == null) Status(L.T("Servery teď odmítají měřit odesílání, zkuste to později."));
                    else Store.Add(r);
                }
                catch
                {
                    SetText("MeasureText", L.T("Měření nebylo dokončeno."));
                    throw;
                }
                finally { bar.Value = 0; }
            });
        }

        void Traffic()
        {
            if (trafficNic == null) return;
            IPInterfaceStatistics st;
            try { st = trafficNic.GetIPStatistics(); }
            catch (NetworkInformationException) { return; } // adaptér se právě odpojil
            DateTime now = DateTime.UtcNow;
            if (lastTime != DateTime.MinValue)
            {
                double s = (now - lastTime).TotalSeconds;
                double down = Math.Max(0, (st.BytesReceived - lastIn) * 8 / 1e6 / s), up = Math.Max(0, (st.BytesSent - lastOut) * 8 / 1e6 / s);
                chart.Add(down, up);
                SetText("NowDown", L.F("Stahuje {0} Mb/s", Num(down)));
                SetText("NowUp", L.F("Odesílá {0} Mb/s", Num(up)));
            }
            lastIn = st.BytesReceived;
            lastOut = st.BytesSent;
            lastTime = now;
        }

        // ---------- Údaje o počítači ----------
        static FactRow Row(string[] kv) { return new FactRow { Key = L.T(kv[0]), Value = L.T(kv[1]) }; }

        async void LoadNetwork()
        {
            try
            {
                nics = NetInfo.Adapters();
                NicInfo main = nics.FirstOrDefault(n => !n.Vpn) ?? nics.FirstOrDefault();
                trafficNic = main == null ? null : NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n => n.Id == main.Id);
                lastTime = DateTime.MinValue;
                if (main != null)
                {
                    if (Get<TextBox>("Range").Text == "") Get<TextBox>("Range").Text = main.Range;
                    if (Get<TextBox>("PortHost").Text == "") Get<TextBox>("PortHost").Text = (main.Gateway ?? main.Ip).ToString();
                }
                List<FactRow> rows = Report.Network(nics).Select(Row).ToList();
                var pub = new FactRow { Key = L.T("Veřejná IP adresa"), Value = L.T("zjišťuji…") };
                rows.Insert(Math.Min(3, rows.Count), pub);
                Get<ItemsControl>("NetFacts").ItemsSource = rows;
                List<NicInfo> asked = nics;
                string[] p = await Task.Run(() => NetInfo.PublicIp());
                if (asked != nics) return; // mezitím se síť znovu změnila
                pub.Value = Report.Public(p, nics);
                publicIp = p == null ? "" : p[0];
                Get<ItemsControl>("NetFacts").Items.Refresh();
                DrawMap();
            }
            catch (Exception e) { Status(L.F("Nepodařilo se zjistit údaje o síti: {0}", e.Message)); }
        }

        async void LoadHardware()
        {
            try { foreach (string[] kv in await Task.Run(() => Speed.Hardware())) pcFacts.Add(Row(kv)); }
            catch (Exception e) { Status(L.F("Nepodařilo se zjistit údaje o počítači: {0}", e.Message)); }
        }

        async void Benchmark()
        {
            var b = Get<Button>("Bench");
            b.IsEnabled = false;
            b.Content = "Testuji…";
            foreach (FactRow r in pcFacts.Where(f => f.Key.StartsWith("Test ")).ToList()) pcFacts.Remove(r);
            try { await Task.Run(() => Speed.Benchmark((k, v) => Post(() => pcFacts.Add(new FactRow { Key = L.T(k), Value = v })))); }
            catch (Exception e) { Status(L.F("Test se nezdařil: {0}", e.Message)); }
            b.Content = L.T("Otestovat výkon");
            b.IsEnabled = true;
        }

        // ---------- Zařízení ----------
        void ScanHosts()
        {
            Run("Scan", async ct =>
            {
                string range = Get<TextBox>("Range").Text;
                if (range == "") throw new Exception(L.T("Počítač není připojený k žádné síti."));
                List<IPAddress> ips = Util.ParseRange(range);
                bool deep = Get<CheckBox>("Deep").IsChecked == true;
                scanned = true;
                hosts.Clear();
                Select(null);
                DrawMap();
                await Scanner.Scan(ips, deep, h => Post(() => { if (!ct.IsCancellationRequested) AddHost(h); }), n => Post(() =>
                {
                    if (ct.IsCancellationRequested) return;
                    Progress(n * 100.0 / ips.Count);
                    Status(L.F("Prohledáno {0} z {1} adres, nalezeno zařízení: {2}", n, ips.Count, hosts.Count));
                }), ct);
                await Win.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
                Status(L.F("Hotovo. Nalezeno zařízení: {0}. Uspané telefony se nemusí ohlásit, zkuste případně hledat znovu.", hosts.Count));
            }, "MapScan");
        }

        HostRow MakeRow(HostInfo h)
        {
            Brush pic = PictureOf(h);
            return new HostRow
            {
                Host = h, Glyph = pic == null ? h.Kind.Glyph : "", Picture = pic, Kind = h.Kind.Label, Title = h.Title, Ip = h.Ip.ToString(), Sort = Util.ToUInt(h.Ip),
                Vendor = h.Vendor, Mac = h.Mac, Ping = Report.PingText(h), PingSort = h.Ping ?? long.MaxValue, Ports = Report.PortText(h)
            };
        }

        /// <summary>Vlastní obrázek zařízení jako výplň kruhu, nebo null.</summary>
        Brush PictureOf(HostInfo h)
        {
            if (h == null) return null;
            Brush b;
            if (pictures.TryGetValue(h.Key, out b)) return b;
            ImageSource img = Labels.Load(h.Key, 128);
            if (img != null)
            {
                b = new ImageBrush(img) { Stretch = Stretch.UniformToFill };
                b.Freeze();
            }
            return pictures[h.Key] = b;
        }

        // ---------- Vlastní název a obrázek ----------
        void StartRename()
        {
            if (selected == null) return;
            var edit = Get<TextBox>("DetailEdit");
            edit.Text = selected.Title;
            Get<DockPanel>("DetailNameRow").Visibility = Visibility.Collapsed;
            edit.Visibility = Visibility.Visible;
            editing = true;
            edit.Focus();
            edit.SelectAll();
        }

        void FinishRename(bool save)
        {
            if (!editing) return;
            editing = false;
            Get<TextBox>("DetailEdit").Visibility = Visibility.Collapsed;
            Get<DockPanel>("DetailNameRow").Visibility = Visibility.Visible;
            if (!save || selected == null) return;
            string name = Get<TextBox>("DetailEdit").Text.Trim();
            if (name == selected.Title) return;
            // Zjištěný název nebo prázdné pole: vlastní název se smaže
            Change(selected, () => Labels.SetName(selected.Key, name == selected.AutoTitle ? "" : name));
        }

        void ChoosePicture()
        {
            if (selected == null) return;
            var d = new Microsoft.Win32.OpenFileDialog
            {
                Title = L.F("Obrázek pro {0}", selected.Title),
                Filter = L.T("Obrázky") + " (*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.ico)|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff;*.ico|" + L.T("Všechny soubory") + "|*.*"
            };
            if (d.ShowDialog(Win) != true) return;
            Change(selected, () => Labels.SetPicture(selected.Key, d.FileName));
        }

        /// <summary>Provede změnu názvu či obrázku a překreslí tabulku, mapu i podrobnosti.</summary>
        void Change(HostInfo h, Action a)
        {
            if (h == null) return;
            try { a(); }
            catch (Exception e) { Status(L.F("Nepodařilo se uložit: {0}", e.Message)); return; }
            pictures.Remove(h.Key);
            var grid = Get<DataGrid>("Hosts");
            for (int i = 0; i < hosts.Count; i++)
                if (hosts[i].Host == h)
                {
                    hosts[i] = MakeRow(h);
                    grid.SelectedItem = hosts[i];
                }
            Select(h);
            Status(L.F("Uloženo pro {0}. Název a obrázek zůstanou i po dalším hledání.", h.Ip));
        }

        void AddHost(HostInfo h)
        {
            HostRow row = MakeRow(h);
            int i = 0;
            while (i < hosts.Count && hosts[i].Sort < row.Sort) i++;
            hosts.Insert(i, row);
            DrawMap();
        }

        static string WebUrl(HostInfo h)
        {
            int port = new[] { 443, 80, 8080, 5000, 8123 }.First(p => h.Ports.Contains(p));
            return (port == 443 ? "https://" : "http://") + h.Ip + (port == 443 || port == 80 ? "" : ":" + port) + "/";
        }

        void Select(HostInfo h)
        {
            if (editing && h != selected) FinishRename(false);
            selected = h;
            if (h == null) Get<DataGrid>("Hosts").SelectedItem = null;
            else
            {
                Brush pic = PictureOf(h);
                SetText("DetailIcon", pic == null ? h.Kind.Glyph : "");
                Get<Ellipse>("DetailImage").Fill = pic;
                Get<Button>("DetailNoPicture").Visibility = pic == null ? Visibility.Collapsed : Visibility.Visible;
                SetText("DetailName", h.Title);
                SetText("DetailKind", h.Kind.Label + (h.Note == "" ? "" : " · " + L.T(h.Note)));
                Get<ItemsControl>("DetailFacts").ItemsSource = Report.Facts(h).Select(Row).ToList();
                Get<Button>("DetailWeb").Visibility = h.Ports != null && h.Ports.Any(p => p == 80 || p == 443 || p == 8080 || p == 5000 || p == 8123)
                    ? Visibility.Visible : Visibility.Collapsed;
            }
            ShowDetail();
            DrawMap();
        }

        void ShowDetail()
        {
            int page = Get<ListBox>("Nav").SelectedIndex;
            // Vedle podrobností není místo na všechny sloupce, stejné údaje jsou v panelu
            foreach (DataGridColumn c in Get<DataGrid>("Hosts").Columns.Where(c => Equals(c.Header, L.T("Výrobce")) || Equals(c.Header, L.T("MAC adresa")) || Equals(c.Header, L.T("Otevřené porty"))))
                c.Visibility = selected != null ? Visibility.Collapsed : Visibility.Visible;
            Get<Border>("Detail").Visibility = selected != null && (page == PageMap || page == PageHosts) ? Visibility.Visible : Visibility.Collapsed;
        }

        // ---------- Mapa ----------
        void DrawMap()
        {
            var map = Get<Canvas>("Map");
            var view = Get<ScrollViewer>("MapScroll");
            map.Children.Clear();
            HostInfo router = hosts.Select(h => h.Host).FirstOrDefault(h => h.Kind == DeviceKind.Router);
            List<HostInfo> others = hosts.Select(h => h.Host).Where(h => h != router).OrderBy(h => h.Kind.Label).ThenBy(h => Util.ToUInt(h.Ip)).ToList();

            const double Spacing = 122;
            double w = Math.Max(view.ActualWidth - 4, 820), hgt = Math.Max(view.ActualHeight - 4, 600);
            List<Point> spots;
            while (true)
            {
                var center = new Point(w / 2, hgt / 2 + 14);
                List<Point> outer = Ring(center, w / 2 - 75, hgt / 2 - 72, Spacing);
                List<Point> inner = Ring(center, w / 2 * 0.5, hgt / 2 * 0.47, Spacing);
                if (others.Count <= outer.Count) { spots = Spread(outer, others.Count, center, w / 2 - 75, hgt / 2 - 72); break; }
                if (others.Count <= outer.Count + inner.Count)
                {
                    int n = (int)Math.Round(others.Count * (double)outer.Count / (outer.Count + inner.Count));
                    spots = Spread(outer, n, center, w / 2 - 75, hgt / 2 - 72).Concat(Spread(inner, others.Count - n, center, w / 2 * 0.5, hgt / 2 * 0.47)).ToList();
                    break;
                }
                w *= 1.15; // příliš mnoho zařízení: plocha se zvětší a dá se posouvat
                hgt *= 1.15;
            }
            map.Width = w;
            map.Height = hgt;
            // Mapa se zmenší, aby byla vidět celá; pod 70 % by se popisky špatně četly, pak se posouvá
            double fit = Math.Max(0.7, Math.Min(1, Math.Min((view.ActualWidth - 4) / w, (view.ActualHeight - 4) / hgt)));
            map.LayoutTransform = new ScaleTransform(fit, fit);
            var c = new Point(w / 2, hgt / 2 + 14);
            var net = new Point(w / 2, 44);

            for (int i = 0; i < others.Count; i++) Connect(map, c, spots[i], others[i] == selected);
            Connect(map, net, c, false);
            List<NicInfo> vpn = nics.Where(n => n.Vpn).ToList();
            if (vpn.Count > 0)
            {
                var p = new Point(w / 2 + 170, 44);
                Connect(map, net, p, false);
                int me = others.FindIndex(h => h.Note == "Tento počítač");
                if (me >= 0) Connect(map, p, spots[me], false);
                AddNode(map, p, "\uE72E", "VPN", vpn[0].Ip.ToString(), Deep, null);
            }
            AddNode(map, net, "\uE774", "Internet", publicIp, Node, null);
            AddNode(map, c, DeviceKind.Router.Glyph, router == null ? "Router" : router.Title, router == null ? "" : router.Ip.ToString(), Deep, router);
            for (int i = 0; i < others.Count; i++)
                AddNode(map, spots[i], others[i].Kind.Glyph, others[i].Title, others[i].Note == "Tento počítač" ? L.T("tento počítač") : others[i].Ip.ToString(),
                    others[i].Note == "Tento počítač" ? Deep : Node, others[i]);
        }

        static Point OnRing(Point c, double rx, double ry, double a) { return new Point(c.X + rx * Math.Sin(a), c.Y - ry * Math.Cos(a)); }

        const double Gap = 0.42; // volné místo nahoře pro internet (v radiánech na každou stranu)

        /// <summary>Body na elipse rozmístěné tak, aby se popisky nepřekrývaly.</summary>
        static List<Point> Ring(Point c, double rx, double ry, double spacing)
        {
            var list = new List<Point>();
            double len = 0;
            Point last = OnRing(c, rx, ry, Gap);
            list.Add(last);
            for (double a = Gap; a <= 2 * Math.PI - Gap; a += 0.005)
            {
                Point p = OnRing(c, rx, ry, a);
                len += (p - last).Length;
                last = p;
                if (len >= spacing) { list.Add(p); len = 0; }
            }
            return list;
        }

        /// <summary>Rozprostře n zařízení rovnoměrně po celém obvodu.</summary>
        static List<Point> Spread(List<Point> full, int n, Point c, double rx, double ry)
        {
            if (n == 0) return new List<Point>();
            if (n >= full.Count) return full;
            double total = 0;
            Point last = OnRing(c, rx, ry, Gap);
            for (double a = Gap; a <= 2 * Math.PI - Gap; a += 0.005) { Point p = OnRing(c, rx, ry, a); total += (p - last).Length; last = p; }
            var list = new List<Point>();
            double step = total / n, len = step / 2;
            last = OnRing(c, rx, ry, Gap);
            for (double a = Gap; a <= 2 * Math.PI - Gap && list.Count < n; a += 0.005)
            {
                Point p = OnRing(c, rx, ry, a);
                len += (p - last).Length;
                last = p;
                if (len >= step) { list.Add(p); len -= step; }
            }
            while (list.Count < n) list.Add(last);
            return list;
        }

        static void Connect(Canvas map, Point a, Point b, bool active)
        {
            map.Children.Add(new Line { X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, Stroke = active ? Blue : Wire, StrokeThickness = active ? 2.5 : 1.5 });
        }

        void AddNode(Canvas map, Point p, string glyph, string title, string sub, Brush fill, HostInfo h)
        {
            const double Size = 48, Width = 116;
            Brush pic = PictureOf(h);
            var circle = new Border
            {
                Width = Size, Height = Size, CornerRadius = new CornerRadius(Size / 2), Background = pic ?? fill, HorizontalAlignment = HorizontalAlignment.Center,
                BorderThickness = new Thickness(2), BorderBrush = h != null && h == selected ? Ink : pic != null && fill == Deep ? Deep : Card,
                Child = pic != null ? null : new TextBlock { Text = glyph, FontFamily = (FontFamily)Win.FindResource("Icons"), FontSize = 21, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = title, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center });
            text.Children.Add(new TextBlock { Text = sub, FontSize = 11, Foreground = Muted, TextAlignment = TextAlignment.Center });
            var box = new StackPanel { Width = Width };
            box.Children.Add(circle);
            box.Children.Add(new Border { Child = text, Background = Card, HorizontalAlignment = HorizontalAlignment.Center, Padding = new Thickness(4, 1, 4, 1) });
            Canvas.SetLeft(box, p.X - Width / 2);
            Canvas.SetTop(box, p.Y - Size / 2);
            if (h != null)
            {
                box.Cursor = Cursors.Hand;
                box.ToolTip = h.Title + "\n" + h.Kind.Label + ", " + h.Ip;
                box.MouseLeftButtonUp += (s, e) => Select(h);
            }
            map.Children.Add(box);
        }

        // ---------- Trasa ----------
        void TraceRoute()
        {
            Run("TraceGo", async ct =>
            {
                string host = Get<TextBox>("TraceHost").Text.Trim();
                if (host == "") throw new Exception(L.T("Zadejte adresu, například seznam.cz."));
                var hops = new List<Hop>();
                Get<ItemsControl>("Hops").ItemsSource = null;
                Status(L.F("Sleduji trasu k {0}…", host));
                bool reached = await Trace.Run(host, h => Post(() =>
                {
                    if (ct.IsCancellationRequested) return;
                    hops.Add(h);
                    double max = Math.Max(1, hops.Max(x => x.Ms ?? 0));
                    Get<ItemsControl>("Hops").ItemsSource = hops.Select(x => new HopRow
                    {
                        Number = x.Number,
                        Title = x.Ip == null ? L.T("Uzel neodpovídá") : x.Name != "" ? x.Name : x.Ip.ToString(),
                        Sub = x.Ip != null && x.Name != "" ? x.Ip.ToString() : "",
                        Zone = x.Zone,
                        Bar = x.Ms == null ? 0 : Math.Max(3, x.Ms.Value / max * 230),
                        Time = x.Ms == null ? "–" : x.Ms.Value.ToString("0.0") + " ms",
                        Fill = x.Target ? Deep : Node
                    }).ToList();
                }), ct);
                Status(L.F(reached ? "Cíl {0} dosažen." : "Cíl {0} na dotazy neodpovídá, trasa je vidět jen částečně.", host));
            });
        }

        // ---------- Porty ----------
        void ScanPorts()
        {
            Run("PortScan", async ct =>
            {
                List<int> list = Util.ParsePorts(Get<TextBox>("PortRange").Text);
                string host = Get<TextBox>("PortHost").Text.Trim();
                if (host == "") throw new Exception(L.T("Zadejte IP adresu nebo název zařízení."));
                IPAddress ip;
                try { ip = (await Dns.GetHostAddressesAsync(host)).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork); }
                catch (SocketException) { ip = null; }
                if (ip == null) throw new Exception(L.F("Zařízení „{0}“ nebylo nalezeno.", host));
                if (!Util.IsPrivate(Util.ToUInt(ip))) throw new Exception(L.T("Skenovat lze jen zařízení v místní síti, ne adresy na internetu."));
                ports.Clear();
                Get<Button>("LocalPorts").IsEnabled = false;
                try
                {
                    List<int> open = await Task.Run(() => Scanner.ScanPorts(ip, list, 800, 400, null, n =>
                    {
                        if (n % 25 == 0) Post(() => { if (!ct.IsCancellationRequested) { Progress(n * 100.0 / list.Count); Status(L.F("Prověřeno {0} z {1} portů", n, list.Count)); } });
                    }, ct));
                    await Win.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
                    foreach (int p in open) ports.Add(new PortRow { Port = p, Service = PortNames.Get(p), Address = ip.ToString() });
                    Status(L.F("Hotovo. {0}: otevřených portů {1}", ip, open.Count));
                }
                finally { Get<Button>("LocalPorts").IsEnabled = true; }
            });
        }

        void ShowLocalPorts()
        {
            try
            {
                ports.Clear();
                foreach (LocalPort p in Native.ListeningPorts())
                    ports.Add(new PortRow { Port = p.Port, Service = PortNames.Get(p.Port), Address = Report.Bind(p.Address), Program = p.Process });
                Status(L.F("Porty, na kterých programy v tomto počítači čekají na připojení: {0}", ports.Count));
            }
            catch (Exception e) { Status(L.F("Nepodařilo se: {0}", e.Message)); }
        }

        // ---------- Bluetooth a Wi-Fi ----------
        async void Radio(string button, string grid, string busy, string done, Func<Task<List<RadioRow>>> work)
        {
            var b = Get<Button>(button);
            object label = b.Content;
            b.IsEnabled = false;
            b.Content = L.T("Hledám…");
            Status(L.T(busy));
            try
            {
                List<RadioRow> rows = await work();
                Get<DataGrid>(grid).ItemsSource = rows;
                Status(L.T(done) + rows.Count);
            }
            catch (Exception e) { Status(L.F("Nepodařilo se: {0}", e.Message)); }
            b.Content = label;
            b.IsEnabled = true;
        }

        void ScanBluetooth()
        {
            Radio("BtScan", "Bt", "Hledám Bluetooth zařízení, trvá to asi 12 sekund…", "Nalezeno Bluetooth zařízení: ", async () => (await BluetoothScan.Scan()).Select(b => new RadioRow
            {
                Name = b.Name == "" ? L.T("(bez názvu)") : b.Name, Address = b.Address, Kind = b.Kind, Type = b.Type, Vendor = b.Vendor,
                Signal = b.Rssi == null ? "" : b.Rssi + " dBm", SignalSort = b.Rssi ?? -999, State = Report.BtState(b)
            }).ToList());
        }

        void ScanWifi()
        {
            Radio("WifiScan", "Wifi", "Hledám Wi-Fi sítě, trvá to asi 5 sekund…", "Nalezeno Wi-Fi sítí: ", async () => (await Task.Run(() => Native.ScanWifi())).Select(w => new RadioRow
            {
                Name = w.Ssid, Address = w.Bssid, Kind = w.Band, Type = w.Security, Vendor = w.Vendor, Channel = w.Channel,
                Signal = w.Quality + " % (" + w.Rssi + ")", SignalSort = w.Rssi, Bar = w.Quality * 0.8, State = w.Connected ? L.T("Připojeno") : ""
            }).ToList());
        }

        // ---------- CSV ----------
        void SaveCsv()
        {
            var d = new Microsoft.Win32.SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "sit-" + DateTime.Now.ToString("yyyy-MM-dd-HHmm") + ".csv" };
            if (d.ShowDialog(Win) != true) return;
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine(L.T("IP adresa;Název;Druh;Výrobce;MAC adresa;Odezva;Otevřené porty;Podrobnosti"));
                foreach (HostRow r in hosts)
                    sb.AppendLine(string.Join(";", new[] { r.Ip, r.Title, r.Kind, r.Vendor, r.Mac, r.Ping, r.Ports, string.Join(", ", r.Host.Facts.Select(f => f[0] + ": " + f[1])) }.Select(Csv)));
                File.WriteAllText(d.FileName, sb.ToString(), new UTF8Encoding(true));
                Status(L.F("Uloženo: {0}", d.FileName));
            }
            catch (Exception e) { Status(L.F("Uložení se nezdařilo: {0}", e.Message)); }
        }

        static string Csv(string s)
        {
            // Názvy hlásí cizí zařízení; apostrof zabrání Excelu brát je jako vzorec
            if (s.Length > 0 && "=+-@".IndexOf(s[0]) >= 0) s = "'" + s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }
    }

    /// <summary>Graf přenosu za poslední minutu. Obě řady mají společnou osu v Mb/s.</summary>
    class TrafficChart : FrameworkElement
    {
        const int Count = 60;
        const double Left = 58, Bottom = 22;
        readonly List<double> down = new List<double>(), up = new List<double>();
        static readonly Brush Blue = B("#338ced"), Orange = B("#e76624"), Muted = B("#9c9c9c"), Ink = B("#efefef"), Tip = B("#2b2b2b"), Clear = Brushes.Transparent;
        static readonly Pen Grid = P("#303030", 1), Axis = P("#474747", 1), DownPen = P("#338ced", 2), UpPen = P("#e76624", 2);
        double? mouse;

        static Brush B(string s) { var b = (Brush)new BrushConverter().ConvertFromString(s); b.Freeze(); return b; }
        static Pen P(string s, double t) { var p = new Pen(B(s), t) { LineJoin = PenLineJoin.Round }; p.Freeze(); return p; }

        public TrafficChart()
        {
            ClipToBounds = true;
            MouseMove += (s, e) => { mouse = e.GetPosition(this).X; InvalidateVisual(); };
            MouseLeave += (s, e) => { mouse = null; InvalidateVisual(); };
        }

        public void Add(double d, double u)
        {
            down.Add(d);
            up.Add(u);
            if (down.Count > Count) { down.RemoveAt(0); up.RemoveAt(0); }
            InvalidateVisual();
        }

        static double Nice(double v)
        {
            double p = Math.Pow(10, Math.Floor(Math.Log10(v)));
            foreach (double m in new[] { 1, 2, 5, 10.0 }) if (v <= m * p) return m * p;
            return 10 * p;
        }

        FormattedText Text(string s, Brush b)
        {
            return new FormattedText(s, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, b, 1.0);
        }

        protected override void OnRender(DrawingContext g)
        {
            double w = ActualWidth - Left - 6, h = ActualHeight - Bottom - 8;
            if (w <= 0 || h <= 0) return;
            g.DrawRectangle(Clear, null, new Rect(0, 0, ActualWidth, ActualHeight)); // aby myš reagovala i mimo čáry
            double max = Nice(Math.Max(1, down.Concat(up).DefaultIfEmpty(0).Max()));
            Func<int, double> x = i => Left + w * (Count - down.Count + i) / (Count - 1);
            Func<double, double> y = v => 8 + h * (1 - v / max);

            for (int i = 0; i <= 2; i++)
            {
                double v = max * i / 2;
                g.DrawLine(i == 0 ? Axis : Grid, new Point(Left, y(v)), new Point(Left + w, y(v)));
                FormattedText t = Text(v.ToString("0.#") + (i == 2 ? " Mb/s" : ""), Muted);
                if (i == 2) g.DrawText(t, new Point(0, 0));
                else g.DrawText(t, new Point(Left - 8 - t.Width, y(v) - t.Height / 2));
            }
            g.DrawText(Text(L.T("před minutou"), Muted), new Point(Left, 8 + h + 4));
            FormattedText now = Text(L.T("teď"), Muted);
            g.DrawText(now, new Point(Left + w - now.Width, 8 + h + 4));

            Lines(g, up, UpPen, x, y);
            Lines(g, down, DownPen, x, y);

            if (mouse == null || down.Count == 0) return;
            int n = (int)Math.Round((mouse.Value - Left) / w * (Count - 1)) - (Count - down.Count);
            n = Math.Max(0, Math.Min(down.Count - 1, n));
            double px = x(n);
            g.DrawLine(Axis, new Point(px, 8), new Point(px, 8 + h));
            g.DrawEllipse(Blue, null, new Point(px, y(down[n])), 4, 4);
            g.DrawEllipse(Orange, null, new Point(px, y(up[n])), 4, 4);
            int ago = down.Count - 1 - n;
            FormattedText tip = Text(L.F("{0}\nStahování {1} Mb/s\nOdesílání {2} Mb/s", ago == 0 ? L.T("teď") : L.F("před {0} s", ago), down[n].ToString("0.0"), up[n].ToString("0.0")), Ink);
            double tx = px + 12 + tip.Width + 16 > ActualWidth ? px - 28 - tip.Width : px + 12;
            g.DrawRoundedRectangle(Tip, null, new Rect(tx, 14, tip.Width + 16, tip.Height + 12), 6, 6);
            g.DrawText(tip, new Point(tx + 8, 20));
        }

        static void Lines(DrawingContext g, List<double> v, Pen pen, Func<int, double> x, Func<double, double> y)
        {
            if (v.Count < 2) return;
            var geo = new StreamGeometry();
            using (StreamGeometryContext c = geo.Open())
            {
                c.BeginFigure(new Point(x(0), y(v[0])), false, false);
                for (int i = 1; i < v.Count; i++) c.LineTo(new Point(x(i), y(v[i])), true, true);
            }
            g.DrawGeometry(null, pen, geo);
        }
    }
}
