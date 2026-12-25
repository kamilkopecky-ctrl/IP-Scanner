using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace IpScanner
{
    /// <summary>
    /// Jazyk programu. Texty jsou ve zdrojovém kódu česky, T() je v angličtině přeloží podle slovníku.
    /// Jazyk se zvolí při spuštění (uložená volba, jinak podle jazyka Windows) a za běhu se nemění.
    /// </summary>
    static class L
    {
        static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kami-Scanner");
        static readonly string Setting = Path.Combine(Dir, "jazyk.txt");

        public static readonly bool En = Load();

        static bool Load()
        {
            try
            {
                if (File.Exists(Setting)) return File.ReadAllText(Setting).Trim() == "en";
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            string ui = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            return ui != "cs" && ui != "sk";
        }

        public static void Save(bool en)
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(Setting, en ? "en" : "cs");
        }

        /// <summary>Přeloží český text; neznámý text vrátí beze změny.</summary>
        public static string T(string cs)
        {
            if (!En || cs == null) return cs;
            string en;
            return Map.TryGetValue(cs, out en) ? en : cs;
        }

        /// <summary>Přeloží formátovací řetězec a doplní do něj hodnoty.</summary>
        public static string F(string format, params object[] args) { return string.Format(T(format), args); }

        public static string Date(DateTime t) { return t.ToString(En ? "d MMM yyyy H:mm" : "d. M. yyyy H:mm", En ? CultureInfo.InvariantCulture : CultureInfo.CurrentCulture); }

        /// <summary>Přeloží texty prvků okna (nadpisy, tlačítka, záhlaví sloupců, nápovědy).</summary>
        public static void Translate(DependencyObject o)
        {
            if (!En || o == null) return;
            var fe = o as FrameworkElement;
            if (fe != null && fe.ToolTip is string) fe.ToolTip = T((string)fe.ToolTip);
            var tb = o as TextBlock;
            if (tb != null && tb.Inlines.Count <= 1 && BindingOperations_IsUnbound(tb)) tb.Text = T(tb.Text);
            var cc = o as ContentControl;
            if (cc != null && cc.Content is string) cc.Content = T((string)cc.Content);
            var grid = o as DataGrid;
            if (grid != null)
                foreach (DataGridColumn c in grid.Columns)
                    if (c.Header is string) c.Header = T((string)c.Header);
            foreach (object child in LogicalTreeHelper.GetChildren(o))
                Translate(child as DependencyObject);
        }

        static bool BindingOperations_IsUnbound(TextBlock tb) { return !System.Windows.Data.BindingOperations.IsDataBound(tb, TextBlock.TextProperty); }

        static readonly Dictionary<string, string> Map = new Dictionary<string, string>
        {
            // Okno
            {"Podpořit autora","Support the author"},
            {"buymeacoffee.com/kopeckyk – otevře se v prohlížeči","buymeacoffee.com/kopeckyk – opens in your browser"},
            {"Rychlost","Speed"}, {"Mapa sítě","Network map"}, {"Zařízení","Devices"}, {"Trasa","Route"}, {"Porty","Ports"},
            {"Měřit při spuštění","Measure on start"}, {"Změřit rychlost","Measure speed"}, {"Rychlost internetu","Internet speed"},
            {"Stahování","Download"}, {"Odesílání","Upload"}, {"Odezva","Latency"}, {"Kolísání odezvy","Jitter"},
            {"Odezva při stahování","Latency under load"}, {"Ztracené pakety","Packet loss"},
            {"Co počítač právě přenáší","What this computer is transferring now"}, {"Připojení","Connection"},
            {"Otestovat výkon","Run benchmark"}, {"Počítač","Computer"}, {"Prohledat síť","Scan network"},
            {"Kliknutím na zařízení zobrazíte podrobnosti. Mapa ukazuje spojení s routerem; přepínače a Wi-Fi vysílače po cestě nejdou na dálku zjistit.",
             "Click a device to see its details. The map shows connections to the router; switches and Wi-Fi access points along the way cannot be detected remotely."},
            {"Zařízení v síti","Devices on the network"}, {"Zjistit porty a podrobnosti","Find ports and details"}, {"Uložit CSV","Save CSV"},
            {"Název","Name"}, {"IP adresa","IP address"}, {"Druh","Type"}, {"Výrobce","Manufacturer"}, {"MAC adresa","MAC address"},
            {"Otevřené porty","Open ports"}, {"Trasa k cíli","Route to target"}, {"Vysledovat trasu","Trace route"},
            {"Každý řádek je jeden router po cestě, pruh ukazuje jeho odezvu. Uzel, který neodpovídá, nemusí být porucha: mnoho routerů na tyto dotazy záměrně mlčí.",
             "Each row is one router along the way, the bar shows its latency. A node that does not respond is not necessarily a fault: many routers deliberately ignore these requests."},
            {"IP adresa nebo název zařízení","IP address or device name"}, {"Například 1-1024 nebo 80,443","For example 1-1024 or 80,443"},
            {"Skenovat porty","Scan ports"}, {"Porty tohoto počítače","This computer's ports"}, {"Služba","Service"}, {"Adresa","Address"},
            {"Hledat zařízení","Find devices"}, {"Bluetooth v okolí","Bluetooth nearby"}, {"Typ","Technology"}, {"Signál","Signal"}, {"Stav","State"},
            {"Hledat sítě","Find networks"}, {"Wi-Fi v okolí","Wi-Fi nearby"}, {"Síť","Network"}, {"Pásmo","Band"}, {"Kanál","Channel"},
            {"Zabezpečení","Security"}, {"Vysílač","Access point"}, {"Zavřít","Close"},
            {"Klikněte a vyberte obrázek zařízení","Click to choose a picture for the device"}, {"Přejmenovat","Rename"},
            {"Enter uloží, Esc zruší. Prázdný název vrátí zjištěný.","Enter saves, Esc cancels. An empty name restores the detected one."},
            {"Otevřít web","Open web"}, {"Obrázek…","Picture…"}, {"Odebrat obrázek","Remove picture"},
            {"Program se znovu spustí v češtině","The program will restart in Czech"}, {"Program se znovu spustí v angličtině","The program will restart in English"},

            // Hlášky
            {"Poslední měření: {0}","Last measured: {0}"}, {"Zatím nezměřeno.","Not measured yet."}, {"Nepodařilo se: {0}","Failed: {0}"},
            {"Zastavit","Stop"}, {"Zastaveno","Stopped"},
            {"Měřím odezvu…","Measuring latency…"}, {"Měřím stahování…","Measuring download…"}, {"Měřím odesílání…","Measuring upload…"},
            {"Změřeno {0} skutečným přenosem dat.","Measured {0} by transferring real data."},
            {" Měřeno přes připojenou VPN."," Measured through the connected VPN."},
            {"Servery teď odmítají měřit odesílání, zkuste to později.","The servers are refusing upload tests right now, try again later."},
            {"Měření nebylo dokončeno.","The measurement was not completed."},
            {"Stahuje {0} Mb/s","Downloading {0} Mb/s"}, {"Odesílá {0} Mb/s","Uploading {0} Mb/s"},
            {"Veřejná IP adresa","Public IP address"}, {"zjišťuji…","checking…"},
            {"Nepodařilo se zjistit údaje o síti: {0}","Could not read network details: {0}"},
            {"Nepodařilo se zjistit údaje o počítači: {0}","Could not read computer details: {0}"},
            {"Test se nezdařil: {0}","The test failed: {0}"},
            {"Počítač není připojený k žádné síti.","The computer is not connected to any network."},
            {"Prohledáno {0} z {1} adres, nalezeno zařízení: {2}","Scanned {0} of {1} addresses, devices found: {2}"},
            {"Hotovo. Nalezeno zařízení: {0}. Uspané telefony se nemusí ohlásit, zkuste případně hledat znovu.",
             "Done. Devices found: {0}. Sleeping phones may not respond, try scanning again later."},
            {"Obrázek pro {0}","Picture for {0}"}, {"Obrázky","Images"}, {"Všechny soubory","All files"},
            {"Nepodařilo se uložit: {0}","Could not save: {0}"},
            {"Uloženo pro {0}. Název a obrázek zůstanou i po dalším hledání.","Saved for {0}. The name and picture will stay after the next scan."},
            {"tento počítač","this computer"}, {"Tento počítač","This computer"}, {"Router (výchozí brána)","Router (default gateway)"},
            {"Zadejte adresu, například seznam.cz.","Enter an address, for example seznam.cz."},
            {"Sleduji trasu k {0}…","Tracing route to {0}…"}, {"Uzel neodpovídá","Node does not respond"},
            {"Cíl {0} dosažen.","Reached {0}."}, {"Cíl {0} na dotazy neodpovídá, trasa je vidět jen částečně.","{0} does not respond to probes, the route is only partly visible."},
            {"Zadejte IP adresu nebo název zařízení.","Enter an IP address or device name."},
            {"Zařízení „{0}“ nebylo nalezeno.","Device “{0}” was not found."},
            {"Skenovat lze jen zařízení v místní síti, ne adresy na internetu.","Only devices on the local network can be scanned, not internet addresses."},
            {"Prověřeno {0} z {1} portů","Checked {0} of {1} ports"}, {"Hotovo. {0}: otevřených portů {1}","Done. {0}: open ports: {1}"},
            {"Porty, na kterých programy v tomto počítači čekají na připojení: {0}","Ports on which programs on this computer are listening: {0}"},
            {"Hledám…","Searching…"},
            {"Hledám Bluetooth zařízení, trvá to asi 12 sekund…","Searching for Bluetooth devices, this takes about 12 seconds…"},
            {"Nalezeno Bluetooth zařízení: ","Bluetooth devices found: "}, {"(bez názvu)","(no name)"},
            {"Hledám Wi-Fi sítě, trvá to asi 5 sekund…","Searching for Wi-Fi networks, this takes about 5 seconds…"},
            {"Nalezeno Wi-Fi sítí: ","Wi-Fi networks found: "}, {"Připojeno","Connected"}, {"Spárováno","Paired"}, {"V okolí","Nearby"},
            {"IP adresa;Název;Druh;Výrobce;MAC adresa;Odezva;Otevřené porty;Podrobnosti","IP address;Name;Type;Manufacturer;MAC address;Latency;Open ports;Details"},
            {"Uloženo: {0}","Saved: {0}"}, {"Uložení se nezdařilo: {0}","Saving failed: {0}"},
            {"před minutou","a minute ago"}, {"teď","now"}, {"před {0} s","{0} s ago"},
            {"{0}\nStahování {1} Mb/s\nOdesílání {2} Mb/s","{0}\nDownload {1} Mb/s\nUpload {2} Mb/s"},

            // Druhy zařízení
            {"Notebook","Laptop"}, {"Telefon","Phone"}, {"Televize","TV"}, {"Reproduktor / asistent","Speaker / assistant"},
            {"Tiskárna","Printer"}, {"Síťové úložiště","Network storage"}, {"Kamera","Camera"}, {"Osvětlení","Lighting"},
            {"Herní konzole","Game console"}, {"Chytrá domácnost","Smart home"}, {"Neznámé zařízení","Unknown device"},

            // Údaje o zařízeních
            {"Systém (odhad)","System (guess)"}, {"síťový prvek","network device"}, {"Webová stránka","Web page"}, {"Webový server","Web server"},
            {"Certifikát","Certificate"}, {"Výrobce zařízení","Device manufacturer"}, {"Verze softwaru","Software version"},
            {"Ohlášené služby","Announced services"}, {"Popis","Description"}, {"Číslo modelu","Model number"},
            {"sdílené složky","shared folders"}, {"Apple zařízení","Apple device"}, {"počítač","computer"}, {"informace o zařízení","device information"},
            {"Zjištěný název","Detected name"}, {"Síťový název","Network name"}, {"na ping neodpovídá","does not answer ping"}, {"žádné běžné","no common ones"},
            {"(náhodná / soukromá MAC)","(random / private MAC)"},

            // Porty
            {"Sdílení souborů (SMB)","File sharing (SMB)"}, {"Tisk LPD","LPD printing"}, {"Kamera RTSP","Camera RTSP"}, {"Tisk IPP","IPP printing"},
            {"Web (vývoj)","Web (development)"}, {"Vzdálená plocha","Remote Desktop"},

            // Rozsahy a porty
            {"Neplatný rozsah. Příklady: 192.168.1.0/24, 192.168.1.1-50, 192.168.1.10","Invalid range. Examples: 192.168.1.0/24, 192.168.1.1-50, 192.168.1.10"},
            {"Rozsah je příliš velký, najednou lze projít nejvýše 4096 adres (síť /20).","The range is too large, at most 4096 addresses (a /20 network) can be scanned at once."},
            {"Skenovat lze jen místní (soukromé) sítě, ne adresy na internetu.","Only local (private) networks can be scanned, not internet addresses."},
            {"Neplatné porty. Příklady: 1-1024 nebo 80,443,8000-8100","Invalid ports. Examples: 1-1024 or 80,443,8000-8100"},
            {"Zadejte porty, například 1-1024.","Enter ports, for example 1-1024."},

            // Wi-Fi a Bluetooth
            {"Windows nedovolil přístup k seznamu Wi-Fi sítí. Zapněte Nastavení → Soukromí a zabezpečení → Poloha, včetně volby, která přístup k poloze povoluje aplikacím klasické pracovní plochy.",
             "Windows denied access to the list of Wi-Fi networks. Turn on Settings → Privacy & security → Location, including the option that lets desktop apps access your location."},
            {"Služba Wi-Fi (WLAN AutoConfig) neběží, nebo počítač nemá Wi-Fi kartu.","The Wi-Fi service (WLAN AutoConfig) is not running, or the computer has no Wi-Fi adapter."},
            {"Wi-Fi: {0} (kód {1}). Je Wi-Fi zapnutá?","Wi-Fi: {0} (code {1}). Is Wi-Fi turned on?"},
            {"V počítači nebyla nalezena Wi-Fi karta (nebo je vypnutá).","No Wi-Fi adapter was found in this computer (or it is turned off)."},
            {"OTEVŘENÁ","OPEN"}, {"(skrytá síť)","(hidden network)"}, {"Bez ověření / WEP","No authentication / WEP"},
            {"OWE (šifrovaná bez hesla)","OWE (encrypted, no password)"}, {"jiné ({0})","other ({0})"},
            {"Klasický","Classic"}, {"Klasický + LE","Classic + LE"}, {"Síťový bod","Network access point"},
            {"Klávesnice / myš / ovladač","Keyboard / mouse / controller"}, {"Tiskárna / foto","Printer / imaging"},
            {"Nositelné zařízení","Wearable"}, {"Hračka","Toy"}, {"Zdravotní zařízení","Health device"},
            {"Bluetooth není k dispozici. Zkontrolujte, že je v počítači a že je zapnutý.","Bluetooth is not available. Check that the computer has it and that it is turned on."},
            {"Hledání Bluetooth bylo přerušeno.","The Bluetooth search was interrupted."},

            // Síť a počítač
            {"nepřipojeno","not connected"}, {"VPN není připojena","No VPN connected"}, {"IP adresa VPN","VPN IP address"},
            {"Název počítače","Computer name"}, {"DNS servery","DNS servers"}, {"Síťová linka","Link speed"}, {"Adaptér {0}","Adapter {0}"},
            {"Kabel","Wired"}, {"Virtuální","Virtual"},
            {"nezjištěna (není internet?)","unknown (no internet?)"}, {"{0} (země: {1})","{0} (country: {1})"},
            {", VPN je zapnutá, může jít o její adresu",", VPN is on, this may be its address"},
            {" (všechny sítě)"," (all networks)"}, {" (jen tento počítač)"," (this computer only)"},
            {"Procesor","Processor"}, {"Jádra a takt","Cores and clock"}, {", právě {0:0.0} GHz",", now {0:0.0} GHz"},
            {"jader: {0}, vláken: {1}, základ {2:0.0} GHz{3}","cores: {0}, threads: {1}, base {2:0.0} GHz{3}"},
            {"Paměť RAM","RAM"}, {"{0:0} GB{1}, volných {2:0.0} GB","{0:0} GB{1}, {2:0.0} GB free"}, {"Systém","System"}, {"Zapnuto","Uptime"},
            {"Grafika","Graphics"}, {"Grafika {0}","Graphics {0}"}, {"{0:0} GB, volných {1:0} GB","{0:0} GB, {1:0} GB free"},
            {"Test procesoru, 1 jádro","CPU test, 1 core"}, {"Test procesoru, všechna jádra","CPU test, all cores"},
            {"{0:0} MB/s (výpočet SHA-256)","{0:0} MB/s (SHA-256 hashing)"}, {"Test paměti","Memory test"}, {"{0:0.0} GB/s (kopírování)","{0:0.0} GB/s (copying)"},
            {"úroveň pevného disku (HDD)","hard disk level (HDD)"}, {"úroveň SATA SSD","SATA SSD level"}, {"úroveň NVMe SSD","NVMe SSD level"},
            {"Test disku {0}","Disk test {0}"}, {"čtení {0:0} MB/s, zápis {1:0} MB/s – {2}","read {0:0} MB/s, write {1:0} MB/s – {2}"},

            // Trasa
            {"neodpovídá","no response"}, {"cíl","target"}, {"síť poskytovatele","provider network"}, {"místní nebo vnitřní síť","local or internal network"},

            // Měření
            {"Měření rychlosti selhalo","Speed test failed"}, {": server neodpovídá.",": the server is not responding."},

            // Výpis do souboru
            {"POČÍTAČ","COMPUTER"}, {"TEST POČÍTAČE","COMPUTER TEST"}, {"RYCHLOST INTERNETU","INTERNET SPEED"}, {"TRASA K SEZNAM.CZ","ROUTE TO SEZNAM.CZ"},
            {"ZAŘÍZENÍ V SÍTI","DEVICES ON THE NETWORK"}, {"PORTY TOHOTO POČÍTAČE","PORTS OF THIS COMPUTER"}, {"CHYBA: ","ERROR: "},
            {"nezměřeno","not measured"}, {"Odezva / kolísání / při stahování","Latency / jitter / under load"}, {"kanál {0}","channel {0}"},
        };
    }
}
