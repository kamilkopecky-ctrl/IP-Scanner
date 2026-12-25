using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Enumeration;
using Windows.Foundation;

namespace IpScanner
{
    static class BluetoothScan
    {
        public static async Task<List<BtInfo>> Scan()
        {
            var map = new Dictionary<string, BtInfo>();
            var sync = new object();

            BluetoothAdapter adapter = await Wait(BluetoothAdapter.GetDefaultAsync());
            if (adapter == null) throw new Exception(L.T("Bluetooth není k dispozici. Zkontrolujte, že je v počítači a že je zapnutý."));

            Task<List<BtInfo>> classic = Task.Factory.StartNew(() => Native.ClassicBluetooth(), TaskCreationOptions.LongRunning);

            // Bluetooth LE: posloucháme, co zařízení v okolí sama vysílají
            var watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
            watcher.Received += (s, e) =>
            {
                lock (sync)
                {
                    string addr = Util.Mac(e.BluetoothAddress);
                    BtInfo b;
                    if (!map.TryGetValue(addr, out b))
                        map[addr] = b = new BtInfo { Address = addr, Kind = "LE" };
                    b.Rssi = e.RawSignalStrengthInDBm;
                    if (!string.IsNullOrEmpty(e.Advertisement.LocalName)) b.Name = e.Advertisement.LocalName;
                    foreach (BluetoothLEManufacturerData m in e.Advertisement.ManufacturerData)
                        if (b.Vendor == "") b.Vendor = Company(m.CompanyId);
                }
            };
            watcher.Start();
            try { await Task.Delay(11000); }
            finally { watcher.Stop(); }

            List<BtInfo> found = await classic;
            string[] props = { "System.Devices.Aep.DeviceAddress", "System.Devices.Aep.IsConnected" };
            DeviceInformationCollection paired = await Wait(DeviceInformation.FindAllAsync(
                BluetoothLEDevice.GetDeviceSelectorFromPairingState(true), props, DeviceInformationKind.AssociationEndpoint));

            lock (sync)
            {
                foreach (DeviceInformation d in paired)
                {
                    object a, c;
                    if (!d.Properties.TryGetValue(props[0], out a) || a == null) continue;
                    string addr = a.ToString().ToUpperInvariant();
                    BtInfo b;
                    if (!map.TryGetValue(addr, out b)) map[addr] = b = new BtInfo { Address = addr, Kind = "LE" };
                    if (d.Name != "") b.Name = d.Name;
                    b.Paired = true;
                    b.Connected = d.Properties.TryGetValue(props[1], out c) && c is bool && (bool)c;
                }
                foreach (BtInfo f in found)
                {
                    BtInfo b;
                    if (map.TryGetValue(f.Address, out b))
                    {
                        f.Kind = L.T("Klasický + LE");
                        f.Rssi = b.Rssi;
                        if (f.Name == "") f.Name = b.Name;
                        if (f.Vendor == "") f.Vendor = b.Vendor;
                        f.Paired |= b.Paired;
                        f.Connected |= b.Connected;
                    }
                    map[f.Address] = f;
                }
                return map.Values.OrderByDescending(b => b.Connected).ThenByDescending(b => b.Paired)
                    .ThenBy(b => b.Name == "").ThenByDescending(b => b.Rssi ?? -999).ToList();
            }
        }

        /// <summary>Převod operace Windows Runtime na Task (vestavěný převod vyžaduje Windows SDK).</summary>
        static Task<T> Wait<T>(IAsyncOperation<T> op)
        {
            var tcs = new TaskCompletionSource<T>();
            op.Completed = (o, s) =>
            {
                if (s == AsyncStatus.Completed) tcs.TrySetResult(o.GetResults());
                else tcs.TrySetException(o.ErrorCode ?? new Exception(L.T("Hledání Bluetooth bylo přerušeno.")));
            };
            return tcs.Task;
        }

        static string Company(ushort id)
        {
            switch (id)
            {
                case 0x0006: return "Microsoft";
                case 0x004C: return "Apple";
                case 0x0075: return "Samsung";
                case 0x00E0: return "Google";
                case 0x0087: return "Garmin";
                case 0x009E: return "Bose";
                case 0x012D: return "Sony";
                case 0x0157: return "Huami / Amazfit";
                case 0x027D: return "Huawei";
                case 0x038F: return "Xiaomi";
                default: return "";
            }
        }
    }
}
