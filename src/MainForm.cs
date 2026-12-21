using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace IpScanner
{
    class MainForm : Form
    {
        static readonly Color Accent = Color.FromArgb(0, 95, 184), Line = Color.FromArgb(225, 228, 232);
        readonly TabControl tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(14, 6) };
        readonly ToolStripStatusLabel status = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
        readonly ToolStripProgressBar bar = new ToolStripProgressBar { Visible = false, Width = 220 };

        readonly DataGridView info, hosts, ports, bt, wifi;
        readonly TextBox range = new TextBox { Width = 210 }, portHost = new TextBox { Width = 150 }, portRange = new TextBox { Width = 170, Text = "1-1024" };
        readonly CheckBox withPorts = new CheckBox { Text = "Zjistit i otevřené porty", Checked = true, AutoSize = true };
        readonly TabPage portPage;
        CancellationTokenSource hostCts, portCts;

        public MainForm()
        {
            Text = "IP Scanner";
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(1120, 680);
            MinimumSize = new Size(800, 480);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.White;

            info = Grid("Údaj:30", "Hodnota:70");
            hosts = Grid("IP adresa:12", "Název:20", "MAC adresa:14", "Výrobce:18", "Odezva:7", "Otevřené porty:30", "Poznámka:18");
            ports = Grid("Port:10", "Služba:25", "Adresa:25", "Program:25", "PID:10");
            bt = Grid("Název:25", "Adresa:15", "Typ:11", "Druh:18", "Výrobce:18", "Signál:9", "Stav:14");
            wifi = Grid("Síť (SSID):24", "Vysílač (BSSID):16", "Výrobce:20", "Signál:13", "Pásmo:8", "Kanál:7", "Zabezpečení:14", "Stav:9");

            Button refresh = Btn("Obnovit"), bench = Btn("Test počítače"), net = Btn("Test internetu");
            refresh.Click += async (s, e) => { refresh.Enabled = false; await LoadInfo(); refresh.Enabled = true; };
            bench.Click += (s, e) => RunTest(new[] { refresh, bench, net }, "Testuji procesor, paměť a disk (asi 10–20 s)…", Speed.Benchmark);
            net.Click += (s, e) => RunTest(new[] { refresh, bench, net }, "Měřím rychlost internetu (asi 20 s)…", Speed.Internet);
            Page("Tento počítač", info, refresh, bench, net);

            Button scan = Btn("Skenovat síť"), csv = Btn("Uložit CSV");
            scan.Click += async (s, e) => await ScanHosts(scan);
            csv.Click += (s, e) => SaveCsv(hosts);
            hosts.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex < 0) return;
                portHost.Text = Convert.ToString(hosts.Rows[e.RowIndex].Cells[0].Value);
                tabs.SelectedTab = portPage;
            };
            hosts.SortCompare += (s, e) =>
            {
                if (e.Column.Index != 0) return;
                e.SortResult = Util.ToUInt(IPAddress.Parse(e.CellValue1.ToString())).CompareTo(Util.ToUInt(IPAddress.Parse(e.CellValue2.ToString())));
                e.Handled = true;
            };
            Page("Zařízení v síti", hosts, Lbl("Rozsah:"), range, withPorts, scan, csv);

            Button pscan = Btn("Skenovat porty"), local = Btn("Porty tohoto počítače");
            pscan.Click += async (s, e) =>
            {
                local.Enabled = false;
                await ScanPorts(pscan);
                local.Enabled = portCts == null;
            };
            local.Click += (s, e) => ShowLocalPorts();
            ports.SortCompare += (s, e) =>
            {
                if (e.Column.Index != 0 && e.Column.Index != 4) return;
                int a, b;
                int.TryParse(Convert.ToString(e.CellValue1), out a);
                int.TryParse(Convert.ToString(e.CellValue2), out b);
                e.SortResult = a.CompareTo(b);
                e.Handled = true;
            };
            portPage = Page("Porty", ports, Lbl("Zařízení:"), portHost, Lbl("Porty:"), portRange, pscan, local);

            Button bscan = Btn("Hledat Bluetooth zařízení");
            bscan.Click += async (s, e) => await Simple(bscan, "Hledám Bluetooth zařízení v okolí (asi 12 s)…", async () =>
            {
                List<BtInfo> list = await BluetoothScan.Scan();
                bt.Rows.Clear();
                foreach (BtInfo b in list)
                    bt.Rows.Add(b.Name == "" ? "(bez názvu)" : b.Name, b.Address, b.Kind, b.Type, b.Vendor, b.Rssi == null ? "" : b.Rssi + " dBm", BtState(b));
                return "Nalezeno Bluetooth zařízení: " + list.Count;
            });
            Page("Bluetooth", bt, bscan);

            Button wscan = Btn("Hledat Wi-Fi sítě");
            wscan.Click += async (s, e) => await Simple(wscan, "Hledám Wi-Fi sítě v okolí (asi 5 s)…", async () =>
            {
                List<WifiInfo> list = await Task.Run(() => Native.ScanWifi());
                wifi.Rows.Clear();
                foreach (WifiInfo w in list)
                    wifi.Rows.Add(w.Ssid, w.Bssid, w.Vendor, w.Quality + " % (" + w.Rssi + " dBm)", w.Band, w.Channel, w.Security, w.Connected ? "Připojeno" : "");
                return "Nalezeno Wi-Fi vysílačů: " + list.Count;
            });
            Page("Wi-Fi", wifi, wscan);

            var strip = new StatusStrip { BackColor = Color.White, SizingGrip = false };
            strip.Items.Add(status);
            strip.Items.Add(bar);
            Controls.Add(tabs);
            Controls.Add(strip);
            Shown += async (s, e) => await LoadInfo();
            FormClosing += (s, e) => { if (hostCts != null) hostCts.Cancel(); if (portCts != null) portCts.Cancel(); };
        }

        public static string BtState(BtInfo b) { return b.Connected ? "Připojeno" : b.Paired ? "Spárováno" : "V okolí"; }

        // ---------- Stavba okna ----------
        static Button Btn(string t)
        {
            var b = new Button { Text = t, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = Accent, ForeColor = Color.White, Padding = new Padding(8, 2, 8, 2), Margin = new Padding(4) };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        static Label Lbl(string t) { return new Label { Text = t, AutoSize = true }; }

        static DataGridView Grid(params string[] cols)
        {
            var g = new DataGridView
            {
                Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
                RowHeadersVisible = false, BackgroundColor = Color.White, BorderStyle = BorderStyle.None, GridColor = Line,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal, ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells, EnableHeadersVisualStyles = false,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
                ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithoutHeaderText
            };
            g.ColumnHeadersDefaultCellStyle.BackColor = g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(243, 245, 248);
            g.ColumnHeadersDefaultCellStyle.Padding = new Padding(4);
            g.DefaultCellStyle.Padding = new Padding(4);
            g.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(204, 228, 247);
            g.DefaultCellStyle.SelectionForeColor = Color.Black;
            foreach (string c in cols)
            {
                string[] p = c.Split(':');
                g.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = p[0], FillWeight = int.Parse(p[1]) });
            }
            return g;
        }

        TabPage Page(string title, DataGridView grid, params Control[] tools)
        {
            var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6) };
            foreach (Control c in tools)
            {
                c.Anchor = AnchorStyles.Left; // svislé zarovnání na střed řádku
                top.Controls.Add(c);
            }
            var page = new TabPage(title) { BackColor = Color.White };
            page.Controls.Add(grid);
            page.Controls.Add(top);
            tabs.TabPages.Add(page);
            return page;
        }

        void Ui(Action a)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(a); } catch (InvalidOperationException) { } // okno se právě zavírá
        }

        void Error(Exception e)
        {
            if (IsDisposed) return;
            status.Text = "Nepodařilo se dokončit.";
            MessageBox.Show(this, e.Message, "IP Scanner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        // ---------- Tento počítač ----------
        void Set(string key, string value)
        {
            foreach (DataGridViewRow r in info.Rows)
                if ((string)r.Cells[0].Value == key) { r.Cells[1].Value = value; return; }
            info.Rows.Add(key, value);
        }

        async Task LoadInfo()
        {
            try
            {
                status.Text = "Zjišťuji údaje o počítači…";
                List<NicInfo> nics = NetInfo.Adapters();
                info.Rows.Clear();
                foreach (string[] kv in Report.Network(nics)) Set(kv[0], kv[1]);
                info.Rows[1].DefaultCellStyle.Font = info.Rows[2].DefaultCellStyle.Font = new Font(Font, FontStyle.Bold);
                Set("Veřejná IP adresa", "zjišťuji…");
                NicInfo main = nics.FirstOrDefault(n => !n.Vpn) ?? nics.FirstOrDefault();
                if (range.Text == "" && main != null) range.Text = main.Range;
                if (portHost.Text == "" && main != null) portHost.Text = (main.Gateway ?? main.Ip).ToString();

                Task<string[]> pub = Task.Run(() => NetInfo.PublicIp());
                foreach (string[] kv in await Task.Run(() => Speed.Hardware())) Set(kv[0], kv[1]);
                Set("Veřejná IP adresa", Report.Public(await pub, nics));
                status.Text = "Připraveno";
            }
            catch (Exception e) { Error(e); }
        }

        async void RunTest(Button[] buttons, string text, Action<Action<string, string>> test)
        {
            foreach (Button b in buttons) b.Enabled = false;
            Busy(text);
            try
            {
                await Task.Run(() => test((k, v) => Ui(() =>
                {
                    Set(k, v);
                    info.FirstDisplayedScrollingRowIndex = info.Rows.Count - 1;
                })));
                status.Text = "Test dokončen";
            }
            catch (Exception e) { Error(e); }
            bar.Visible = false;
            foreach (Button b in buttons) b.Enabled = true;
        }

        void Busy(string text)
        {
            status.Text = text;
            bar.Style = ProgressBarStyle.Marquee;
            bar.Visible = true;
        }

        // ---------- Síť ----------
        async Task ScanHosts(Button b)
        {
            if (hostCts != null) { hostCts.Cancel(); return; }
            List<IPAddress> ips;
            try { ips = Util.ParseRange(range.Text); }
            catch (Exception e) { Error(e); return; }

            hostCts = new CancellationTokenSource();
            CancellationToken ct = hostCts.Token;
            string label = b.Text;
            b.Text = "Zastavit";
            hosts.Rows.Clear();
            StartBar(ips.Count);
            try
            {
                await Scanner.Scan(ips, withPorts.Checked,
                    h => Ui(() =>
                    {
                        hosts.Rows.Add(Report.Row(h));
                        hosts.Sort(hosts.Columns[0], ListSortDirection.Ascending);
                    }),
                    n => Ui(() => Progress(n, "Prohledáno " + n + " z " + ips.Count + " adres, nalezeno " + hosts.Rows.Count)), ct);
                Ui(() => status.Text = "Hotovo. Nalezeno zařízení: " + hosts.Rows.Count + ". Dvojklik otevře podrobný sken portů.");
            }
            catch (OperationCanceledException) { Ui(() => status.Text = "Zastaveno"); }
            catch (Exception e) { Error(e); }
            hostCts = null;
            b.Text = label;
            Ui(() => bar.Visible = false);
        }

        void StartBar(int max)
        {
            bar.Style = ProgressBarStyle.Continuous;
            bar.Value = 0;
            bar.Maximum = Math.Max(1, max);
            bar.Visible = true;
        }

        void Progress(int n, string text)
        {
            if (n < bar.Value || n > bar.Maximum) return; // hlášení mohou přijít mimo pořadí
            bar.Value = n;
            status.Text = text;
        }

        // ---------- Porty ----------
        async Task ScanPorts(Button b)
        {
            if (portCts != null) { portCts.Cancel(); return; }
            string label = b.Text;
            portCts = new CancellationTokenSource();
            CancellationToken ct = portCts.Token;
            b.Text = "Zastavit";
            try
            {
                List<int> list = Util.ParsePorts(portRange.Text);
                string host = portHost.Text.Trim();
                if (host == "") throw new Exception("Zadejte IP adresu nebo název zařízení.");
                IPAddress ip = (await Dns.GetHostAddressesAsync(host)).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
                if (ip == null) throw new Exception("Zařízení „" + host + "“ nemá IPv4 adresu.");
                if (!Util.IsPrivate(Util.ToUInt(ip))) throw new Exception("Skenovat lze jen zařízení v místní síti, ne adresy na internetu.");
                ports.Rows.Clear();
                StartBar(list.Count);
                List<int> open = await Task.Run(() => Scanner.ScanPorts(ip, list, 800, 200,
                    p => Ui(() => ports.Rows.Add(p, PortNames.Get(p), ip.ToString(), "", "")),
                    n => { if (n % 25 == 0) Ui(() => Progress(n, "Prověřeno " + n + " z " + list.Count + " portů")); }, ct));
                Ui(() =>
                {
                    ports.Sort(ports.Columns[0], ListSortDirection.Ascending);
                    status.Text = "Hotovo. " + ip + ": otevřených portů " + open.Count;
                });
            }
            catch (OperationCanceledException) { Ui(() => status.Text = "Zastaveno"); }
            catch (SocketException) { Error(new Exception("Zařízení „" + portHost.Text + "“ nebylo nalezeno.")); }
            catch (Exception e) { Error(e); }
            portCts = null;
            b.Text = label;
            Ui(() => bar.Visible = false);
        }

        void ShowLocalPorts()
        {
            try
            {
                ports.Rows.Clear();
                foreach (LocalPort p in Native.ListeningPorts())
                    ports.Rows.Add(p.Port, PortNames.Get(p.Port), Report.Bind(p.Address), p.Process, p.Pid);
                status.Text = "Porty, na kterých programy v tomto počítači čekají na připojení (TCP): " + ports.Rows.Count;
            }
            catch (Exception e) { Error(e); }
        }

        async Task Simple(Button b, string text, Func<Task<string>> work)
        {
            b.Enabled = false;
            Busy(text);
            try { status.Text = await work(); }
            catch (Exception e) { Error(e); }
            bar.Visible = false;
            b.Enabled = true;
        }

        void SaveCsv(DataGridView g)
        {
            using (var d = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "sit-" + DateTime.Now.ToString("yyyy-MM-dd-HHmm") + ".csv" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var sb = new StringBuilder();
                    sb.AppendLine(string.Join(";", g.Columns.Cast<DataGridViewColumn>().Select(c => Csv(c.HeaderText))));
                    foreach (DataGridViewRow r in g.Rows)
                        sb.AppendLine(string.Join(";", r.Cells.Cast<DataGridViewCell>().Select(c => Csv(Convert.ToString(c.Value)))));
                    File.WriteAllText(d.FileName, sb.ToString(), new UTF8Encoding(true));
                    status.Text = "Uloženo: " + d.FileName;
                }
                catch (Exception e) { Error(e); }
            }
        }

        static string Csv(string s)
        {
            // Názvy hlásí cizí zařízení; apostrof zabrání Excelu brát je jako vzorec
            if (s.Length > 0 && "=+-@".IndexOf(s[0]) >= 0) s = "'" + s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }
    }
}
