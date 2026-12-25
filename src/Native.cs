using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace IpScanner
{
    /// <summary>Volání Windows API: ARP, tabulka portů, Wi-Fi, klasický Bluetooth a disk.</summary>
    static class Native
    {
        // ---------- ARP ----------
        [DllImport("iphlpapi.dll")]
        static extern int SendARP(uint destIp, uint srcIp, byte[] mac, ref int macLen);

        public static byte[] Arp(IPAddress ip)
        {
            var mac = new byte[6];
            int len = 6;
            uint addr = BitConverter.ToUInt32(ip.GetAddressBytes(), 0);
            if (SendARP(addr, 0, mac, ref len) != 0 || len != 6) return null;
            foreach (byte b in mac) if (b != 0) return mac;
            return null;
        }

        // ---------- Naslouchající porty ----------
        [DllImport("iphlpapi.dll")]
        static extern int GetExtendedTcpTable(IntPtr table, ref int size, bool order, int af, int cls, int reserved);

        public static List<LocalPort> ListeningPorts()
        {
            var names = new Dictionary<int, string>();
            foreach (Process p in Process.GetProcesses())
                using (p) names[p.Id] = p.ProcessName;

            var result = new List<LocalPort>();
            ReadTcp(2, 24, names, result);   // IPv4
            ReadTcp(23, 56, names, result);  // IPv6
            result.Sort((a, b) => a.Port != b.Port ? a.Port.CompareTo(b.Port) : string.CompareOrdinal(a.Address, b.Address));
            return result;
        }

        static void ReadTcp(int af, int rowSize, Dictionary<int, string> names, List<LocalPort> result)
        {
            const int Listeners = 3;
            const int InsufficientBuffer = 122;
            int size = 0;
            int rc = GetExtendedTcpTable(IntPtr.Zero, ref size, false, af, Listeners, 0);
            while (rc == InsufficientBuffer)
            {
                size += 4096; // tabulka může mezi voláními narůst
                IntPtr buf = Marshal.AllocHGlobal(size);
                try
                {
                    rc = GetExtendedTcpTable(buf, ref size, false, af, Listeners, 0);
                    if (rc != 0) continue;
                    int count = Marshal.ReadInt32(buf);
                    for (int i = 0; i < count; i++)
                    {
                        IntPtr row = IntPtr.Add(buf, 4 + i * rowSize);
                        var addr = new byte[af == 2 ? 4 : 16];
                        Marshal.Copy(IntPtr.Add(row, af == 2 ? 4 : 0), addr, 0, addr.Length);
                        int portOff = af == 2 ? 8 : 20, pidOff = af == 2 ? 20 : 52;
                        int port = (Marshal.ReadByte(row, portOff) << 8) | Marshal.ReadByte(row, portOff + 1);
                        int pid = Marshal.ReadInt32(row, pidOff);
                        string name;
                        if (!names.TryGetValue(pid, out name)) name = "?";
                        result.Add(new LocalPort { Address = new IPAddress(addr).ToString(), Port = port, Pid = pid, Process = name });
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            if (rc != 0) throw new Win32Exception(rc);
        }

        // ---------- Wi-Fi ----------
        [DllImport("wlanapi.dll")]
        static extern int WlanOpenHandle(uint ver, IntPtr res, out uint negotiated, out IntPtr handle);
        [DllImport("wlanapi.dll")]
        static extern int WlanCloseHandle(IntPtr handle, IntPtr res);
        [DllImport("wlanapi.dll")]
        static extern int WlanEnumInterfaces(IntPtr handle, IntPtr res, out IntPtr list);
        [DllImport("wlanapi.dll")]
        static extern int WlanScan(IntPtr handle, ref Guid iface, IntPtr ssid, IntPtr ie, IntPtr res);
        [DllImport("wlanapi.dll")]
        static extern int WlanGetNetworkBssList(IntPtr handle, ref Guid iface, IntPtr ssid, int bssType, bool secure, IntPtr res, out IntPtr list);
        [DllImport("wlanapi.dll")]
        static extern int WlanGetAvailableNetworkList(IntPtr handle, ref Guid iface, uint flags, IntPtr res, out IntPtr list);
        [DllImport("wlanapi.dll")]
        static extern void WlanFreeMemory(IntPtr mem);

        static void WlanCheck(int rc)
        {
            if (rc == 0) return;
            if (rc == 5)
                throw new Exception(L.T("Windows nedovolil přístup k seznamu Wi-Fi sítí. Zapněte Nastavení → Soukromí a zabezpečení → Poloha, " +
                    "včetně volby, která přístup k poloze povoluje aplikacím klasické pracovní plochy."));
            if (rc == 1062) throw new Exception(L.T("Služba Wi-Fi (WLAN AutoConfig) neběží, nebo počítač nemá Wi-Fi kartu."));
            throw new Exception(L.F("Wi-Fi: {0} (kód {1}). Je Wi-Fi zapnutá?", new Win32Exception(rc).Message, rc));
        }

        static string ReadSsid(IntPtr p)
        {
            int len = Math.Min(32, Math.Max(0, Marshal.ReadInt32(p)));
            var b = new byte[len];
            Marshal.Copy(IntPtr.Add(p, 4), b, 0, len);
            return Encoding.UTF8.GetString(b).TrimEnd('\0');
        }

        public static List<WifiInfo> ScanWifi()
        {
            uint ver;
            IntPtr h;
            WlanCheck(WlanOpenHandle(2, IntPtr.Zero, out ver, out h));
            try
            {
                IntPtr list;
                WlanCheck(WlanEnumInterfaces(h, IntPtr.Zero, out list));
                var ifaces = new List<Guid>();
                try
                {
                    int n = Marshal.ReadInt32(list);
                    for (int i = 0; i < n; i++)
                        ifaces.Add((Guid)Marshal.PtrToStructure(IntPtr.Add(list, 8 + i * 532), typeof(Guid)));
                }
                finally { WlanFreeMemory(list); }
                if (ifaces.Count == 0) throw new Exception(L.T("V počítači nebyla nalezena Wi-Fi karta (nebo je vypnutá)."));

                var found = new Dictionary<string, WifiInfo>();
                int lastError = 0;
                bool anyOk = false;
                foreach (Guid g in ifaces)
                {
                    Guid id = g;
                    int rc = WlanScan(h, ref id, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                    if (rc != 0) { lastError = rc; continue; }
                    Thread.Sleep(4500); // Windows dokončí hledání do 4 sekund

                    var security = new Dictionary<string, string>();
                    var connected = new HashSet<string>();
                    rc = WlanGetAvailableNetworkList(h, ref id, 0, IntPtr.Zero, out list);
                    if (rc == 0)
                    {
                        try
                        {
                            int n = Marshal.ReadInt32(list);
                            for (int i = 0; i < n; i++)
                            {
                                IntPtr e = IntPtr.Add(list, 8 + i * 628);
                                string ssid = ReadSsid(IntPtr.Add(e, 512));
                                security[ssid] = Marshal.ReadInt32(e, 608) == 0 ? L.T("OTEVŘENÁ") : AuthName(Marshal.ReadInt32(e, 612));
                                if ((Marshal.ReadInt32(e, 620) & 1) != 0) connected.Add(ssid);
                            }
                        }
                        finally { WlanFreeMemory(list); }
                    }

                    rc = WlanGetNetworkBssList(h, ref id, IntPtr.Zero, 3, false, IntPtr.Zero, out list);
                    if (rc != 0) { lastError = rc; continue; }
                    anyOk = true;
                    try
                    {
                        int n = Marshal.ReadInt32(list, 4);
                        for (int i = 0; i < n; i++)
                        {
                            IntPtr e = IntPtr.Add(list, 8 + i * 360);
                            var mac = new byte[6];
                            Marshal.Copy(IntPtr.Add(e, 40), mac, 0, 6);
                            int mhz = Marshal.ReadInt32(e, 92) / 1000;
                            string ssid = ReadSsid(e), sec;
                            if (!security.TryGetValue(ssid, out sec)) sec = "?";
                            var w = new WifiInfo
                            {
                                Ssid = ssid == "" ? L.T("(skrytá síť)") : ssid,
                                Bssid = Util.Mac(mac),
                                Vendor = Oui.Lookup(mac),
                                Rssi = Marshal.ReadInt32(e, 56),
                                Quality = Marshal.ReadInt32(e, 60),
                                Band = mhz < 3000 ? "2,4 GHz" : mhz < 5925 ? "5 GHz" : "6 GHz",
                                Channel = Channel(mhz),
                                Security = sec,
                                Connected = ssid != "" && connected.Contains(ssid)
                            };
                            found[w.Bssid] = w;
                        }
                    }
                    finally { WlanFreeMemory(list); }
                }
                if (!anyOk) WlanCheck(lastError);
                var result = new List<WifiInfo>(found.Values);
                result.Sort((a, b) => b.Rssi.CompareTo(a.Rssi));
                return result;
            }
            finally { WlanCloseHandle(h, IntPtr.Zero); }
        }

        static int Channel(int mhz)
        {
            if (mhz == 2484) return 14;
            if (mhz < 3000) return (mhz - 2407) / 5;
            if (mhz < 5925) return (mhz - 5000) / 5;
            return (mhz - 5950) / 5;
        }

        static string AuthName(int a)
        {
            switch (a)
            {
                case 1: return L.T("Bez ověření / WEP");
                case 2: return "WEP";
                case 3: return "WPA Enterprise";
                case 4: return "WPA";
                case 6: return "WPA2 Enterprise";
                case 7: return "WPA2";
                case 8: return "WPA3 Enterprise";
                case 9: return "WPA3";
                case 10: return L.T("OWE (šifrovaná bez hesla)");
                case 11: return "WPA3 Enterprise";
                default: return L.F("jiné ({0})", a);
            }
        }

        // ---------- Klasický Bluetooth ----------
        [StructLayout(LayoutKind.Sequential)]
        struct BtSearch
        {
            public int Size;
            public int Authenticated, Remembered, Unknown, Connected, Inquiry;
            public byte Timeout;
            public IntPtr Radio;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct BtDevice
        {
            public int Size;
            public ulong Address;
            public uint Class;
            public int Connected, Remembered, Authenticated;
            // 2× SYSTEMTIME (32 bajtů) zapsané jako int kvůli zarovnání
            public int T1, T2, T3, T4, T5, T6, T7, T8;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)]
            public string Name;
        }

        [DllImport("bthprops.cpl", SetLastError = true)]
        static extern IntPtr BluetoothFindFirstDevice(ref BtSearch search, ref BtDevice info);
        [DllImport("bthprops.cpl", SetLastError = true)]
        static extern bool BluetoothFindNextDevice(IntPtr h, ref BtDevice info);
        [DllImport("bthprops.cpl")]
        static extern bool BluetoothFindDeviceClose(IntPtr h);

        public static List<BtInfo> ClassicBluetooth()
        {
            var result = new List<BtInfo>();
            var s = new BtSearch { Authenticated = 1, Remembered = 1, Unknown = 1, Connected = 1, Inquiry = 1, Timeout = 8 };
            s.Size = Marshal.SizeOf(s);
            var d = new BtDevice();
            d.Size = Marshal.SizeOf(typeof(BtDevice));
            IntPtr h = BluetoothFindFirstDevice(ref s, ref d);
            if (h == IntPtr.Zero)
            {
                int err = Marshal.GetLastWin32Error();
                if (err == 259 || err == 0) return result; // nic nenalezeno
                throw new Win32Exception(err);
            }
            try
            {
                do
                {
                    result.Add(new BtInfo
                    {
                        Address = Util.Mac(d.Address),
                        Name = d.Name ?? "",
                        Kind = L.T("Klasický"),
                        Type = BtClass(d.Class),
                        Vendor = Oui.Lookup(Util.MacBytes(d.Address)),
                        Paired = d.Authenticated != 0 || d.Remembered != 0,
                        Connected = d.Connected != 0
                    });
                } while (BluetoothFindNextDevice(h, ref d));
            }
            finally { BluetoothFindDeviceClose(h); }
            return result;
        }

        static string BtClass(uint c)
        {
            switch ((c >> 8) & 31)
            {
                case 1: return L.T("Počítač");
                case 2: return L.T("Telefon");
                case 3: return L.T("Síťový bod");
                case 4: return "Audio / video";
                case 5: return L.T("Klávesnice / myš / ovladač");
                case 6: return L.T("Tiskárna / foto");
                case 7: return L.T("Nositelné zařízení");
                case 8: return L.T("Hračka");
                case 9: return L.T("Zdravotní zařízení");
                default: return "";
            }
        }

        // ---------- Disk bez mezipaměti ----------
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool WriteFile(IntPtr h, IntPtr buf, int n, out int done, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ReadFile(IntPtr h, IntPtr buf, int n, out int done, IntPtr ov);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr VirtualAlloc(IntPtr addr, UIntPtr size, uint type, uint protect);
        [DllImport("kernel32.dll")]
        static extern bool VirtualFree(IntPtr addr, UIntPtr size, uint type);

        /// <summary>Vrátí rychlost v MB/s. Obchází mezipaměť Windows, aby výsledek odpovídal disku.</summary>
        public static double DiskPass(string path, bool write, int megabytes)
        {
            const int Block = 4 * 1024 * 1024;
            IntPtr buf = VirtualAlloc(IntPtr.Zero, (UIntPtr)Block, 0x3000, 4);
            if (buf == IntPtr.Zero) throw new Win32Exception();
            try
            {
                var data = new byte[Block];
                new Random(1).NextBytes(data);
                Marshal.Copy(data, 0, buf, Block);
                // NO_BUFFERING | SEQUENTIAL_SCAN, při zápisu i WRITE_THROUGH
                uint flags = 0x20000000u | 0x08000000u | (write ? 0x80000000u : 0u);
                IntPtr h = CreateFile(path, write ? 0x40000000u : 0x80000000u, 0, IntPtr.Zero, write ? 2u : 3u, flags, IntPtr.Zero);
                if (h == new IntPtr(-1)) throw new Win32Exception();
                try
                {
                    var sw = Stopwatch.StartNew();
                    long total = 0;
                    for (int i = 0; i < megabytes / 4; i++)
                    {
                        int done;
                        bool ok = write ? WriteFile(h, buf, Block, out done, IntPtr.Zero) : ReadFile(h, buf, Block, out done, IntPtr.Zero);
                        if (!ok) throw new Win32Exception();
                        total += done;
                    }
                    return total / 1e6 / sw.Elapsed.TotalSeconds;
                }
                finally { CloseHandle(h); }
            }
            finally { VirtualFree(buf, UIntPtr.Zero, 0x8000); }
        }
    }
}
