# Kami Scanner

[Česky](#česky) · [English](#english)

<a href="https://buymeacoffee.com/kopeckyk"><img src="https://img.shields.io/badge/Buy%20me%20a%20coffee-podpořit%20%2F%20support-e76624?logo=buymeacoffee&logoColor=white" alt="Buy me a coffee"></a>

---

## Česky

Program pro Windows, který ukáže, co se děje v domácí síti. Změří skutečnou rychlost internetu, nakreslí mapu sítě, vypíše všechna zařízení a zjistí o nich, co se dá. Zařízením můžete dát vlastní názvy a obrázky.

Nepotřebuje instalaci ani Python nebo Node. Stačí Windows 10 nebo 11 (64bitové).

Program je česky i anglicky. Jazyk přepnete tlačítky **CZ / EN** vlevo dole, program se pak znovu spustí. Při prvním spuštění se jazyk vybere podle jazyka Windows.

### Spuštění

Stáhněte **Kami-Scanner.exe** z [posledního vydání (Releases)](../../releases/latest) a spusťte ho. Je to celý program v jednom souboru, nic se neinstaluje.

Windows u programu staženého z internetu může zobrazit okno „Systém Windows ochránil váš počítač“. Klikněte na **Další informace** a pak na **Přesto spustit**.

Kdo má stažený celý projekt, může také dvakrát kliknout na `Spustit.bat`. Pokud `Kami-Scanner.exe` chybí, sestaví ho překladačem, který je součástí Windows.

Po změně zdrojového kódu program zavřete a spusťte `sestavit.bat`. Po každém nahrání změn programu na GitHub se exe samo sestaví a vydá jako nový Release (GitHub Actions, `.github/workflows/release.yml`).

### Co umí

**Rychlost**

- **Rychlost internetu velkým písmem.** Program ji opravdu měří: stahuje a odesílá data přes několik spojení najednou. Měří se při každém spuštění, nebo tlačítkem.
- **Odezva, její kolísání a ztracené pakety.**
- **Živý graf** toho, co počítač právě stahuje a odesílá, za poslední minutu.
- **IP adresy:** adresa počítače v síti, adresa připojené VPN a veřejná adresa, pod kterou vás vidí internet.
- **Údaje o počítači** (procesor, paměť, systém) a krátký **test jeho výkonu**.

**Mapa sítě**

- Internet, router a kolem něj všechna nalezená zařízení. Každé má ikonu podle druhu (telefon, televize, reproduktor, tiskárna…) nebo obrázek, který mu dáte.
- Tento počítač je zvýrazněný modře, připojená VPN je vidět jako samostatná větev.
- Kliknutím na zařízení se otevřou jeho podrobnosti.

**Zařízení**

- Stejná zařízení v tabulce: název, IP adresa, druh, výrobce, MAC adresa, odezva a otevřené porty. Řadit lze podle kteréhokoli sloupce.
- **Podrobnosti zařízení** v panelu vpravo: všechno, co o sobě zařízení prozradilo, třeba model, verzi firmwaru nebo název webové stránky.
- Tlačítka v panelu otevřou webové rozhraní zařízení, prověří jeho porty nebo vysledují trasu k němu.
- **Vlastní název:** klikněte na tužku vedle názvu, napište svůj a potvrďte klávesou Enter. Prázdný název vrátí ten zjištěný. Zjištěný název zůstane vidět v podrobnostech.
- **Vlastní obrázek:** klikněte na ikonu zařízení v panelu (nebo na **Obrázek…**) a vyberte fotku či obrázek (PNG, JPG, BMP, GIF…). Obrázek se zobrazí v kruhu v panelu, v tabulce i na mapě. Tlačítko **Odebrat obrázek** vrátí ikonu.
- Názvy a obrázky se pamatují podle MAC adresy zařízení, takže zůstanou i po dalším hledání a když zařízení dostane jinou IP adresu.
- Seznam lze uložit do CSV a otevřít v Excelu.

**Trasa**

- Trasování k webu, IP adrese nebo zařízení: přes které routery cesta vede, jak se jmenují a jak rychle odpovídají. Pruh u každého kroku ukazuje odezvu.

**Porty**

- Sken portů vybraného zařízení, například `1-1024` nebo `80,443`. U známých portů je napsané, k čemu slouží.
- Seznam portů, na kterých programy v tomto počítači čekají na připojení, i s názvem programu.

**Bluetooth**

- Spárovaná zařízení a zařízení v okolí, klasická i Bluetooth LE: název, druh, výrobce, signál a stav. Hledat se začne samo při otevření stránky.

**Wi-Fi**

- Wi-Fi sítě v okolí: síla signálu, pásmo (2,4 / 5 / 6 GHz), kanál, zabezpečení a výrobce vysílače. Síť, ke které je počítač připojený, je označená. Hledat se začne samo při otevření stránky.

### Jak program zjišťuje podrobnosti o zařízeních

Čte jen to, co zařízení v síti sama zveřejňují: ohlášené služby (UPnP, Bonjour), informace Google Cast a Philips Hue, název úvodní webové stránky, certifikát a úvodní řádek serverů SSH a FTP. Výrobce pozná podle MAC adresy. Nikam se nepřihlašuje. Druh zařízení a operační systém jsou odhad podle těchto údajů.

### Dobré vědět

- Skenovat lze jen soukromé sítě. Skenujte pouze sítě, které vám patří nebo ke kterým máte svolení.
- Uspané telefony a tablety se nemusí ohlásit. Sken stačí po chvíli zopakovat.
- Některé telefony používají pro každou Wi-Fi síť jinou (soukromou) MAC adresu. Když ji telefon změní, vlastní název a obrázek je potřeba nastavit znovu.
- Mapa ukazuje spojení s routerem. Přepínače a Wi-Fi vysílače po cestě nejdou na dálku zjistit.
- Zařízení připojená k routeru přes Wi-Fi najdete na stránkách **Mapa sítě** a **Zařízení**. Stránka Wi-Fi ukazuje vysílače, ne zařízení, která jsou k nim připojená.
- Mnoho Bluetooth zařízení název nevysílá a svou adresu pravidelně mění.
- Když se Wi-Fi sítě nenačtou, zapněte ve Windows **Nastavení → Soukromí a zabezpečení → Poloha**.
- VPN se pozná podle typu a názvu síťového adaptéru. VPN, která je jen rozšířením prohlížeče, program nevidí.

### Spojení s internetem

- Při spuštění se program zeptá služby Cloudflare na veřejnou IP adresu.
- Rychlost se měří při každém spuštění. Program stahuje ze serverů Hetzner (záložně OVH a Clouvider) a odesílá na Cloudflare (záložně Sharktech a SOX).
- Na gigabitové lince přenese krátké měření při spuštění asi 1 GB dat, měření tlačítkem asi 2 GB. Na omezeném připojení vypněte volbu **Měřit při spuštění**.
- Při velmi častém měření mohou servery dočasně odmítat.
- Trasování posílá dotazy zadanému cíli a routerům po cestě.

Výsledky skenů, názvy ani obrázky program nikam neposílá.

### Kde jsou uložená data

Vše jen v tomto počítači, ve složce `%LOCALAPPDATA%\Kami-Scanner`:

| Soubor | Obsah |
|---|---|
| `rychlost.csv` | historie měření rychlosti |
| `zarizeni.txt` | vlastní názvy zařízení a jejich obrázky |
| `jazyk.txt` | zvolený jazyk (cs / en) |
| `obrazky\` | zmenšené kopie vybraných obrázků |

### Výpis do souboru

```
Kami-Scanner.exe --report report.txt
```

Provede všechny testy a skeny bez okna a výsledek uloží jako text. Trvá přibližně minutu. Vlastní názvy zařízení se použijí i tady.

### Podpora

Kami Scanner je zdarma. Pokud vám pomáhá a chcete podpořit jeho další vývoj, můžete mi koupit kávu na **[buymeacoffee.com/kopeckyk](https://buymeacoffee.com/kopeckyk)**. Odkaz najdete i v programu, tlačítkem **Podpořit autora** vlevo dole. Děkuji!

---

## English

A Windows program that shows what is going on in your home network. It measures your real internet speed, draws a network map, lists every device and finds out as much about each one as it can. You can give devices your own names and pictures.

No installation, no Python or Node needed. Just Windows 10 or 11 (64-bit).

The program is in English and Czech. Switch the language with the **CZ / EN** buttons at the bottom left; the program then restarts. On first start the language follows your Windows language.

### Getting started

Download **Kami-Scanner.exe** from the [latest release](../../releases/latest) and run it. It is the whole program in a single file, nothing gets installed.

For a program downloaded from the internet, Windows may show “Windows protected your PC”. Click **More info** and then **Run anyway**.

If you have the whole project, you can also double-click `Spustit.bat`. If `Kami-Scanner.exe` is missing, it builds it with the C# compiler that ships with Windows.

After changing the source code, close the program and run `sestavit.bat`. Every push of program changes to GitHub builds the exe and publishes it as a new release automatically (GitHub Actions, `.github/workflows/release.yml`).

### Features

**Speed** (Rychlost)

- **Internet speed in big numbers.** It is really measured: data is downloaded and uploaded over several connections at once. Measured on every start, or with a button.
- **Latency, jitter and packet loss.**
- **Live chart** of what the computer is downloading and uploading over the last minute.
- **IP addresses:** the computer's local address, the address of a connected VPN, and the public address the internet sees.
- **Computer details** (CPU, memory, system) and a short **performance test**.

**Network map** (Mapa sítě)

- The internet, the router and all devices found around it. Each one has an icon by its type (phone, TV, speaker, printer…) or a picture you give it.
- This computer is highlighted in blue, a connected VPN appears as a separate branch.
- Click a device to open its details.

**Devices** (Zařízení)

- The same devices in a table: name, IP address, type, manufacturer, MAC address, latency and open ports. Sortable by any column.
- **Device details** in the right-hand panel: everything the device revealed about itself, such as model, firmware version or web page title.
- Panel buttons open the device's web interface, scan its ports or trace the route to it.
- **Custom name:** click the pencil next to the name, type your own and press Enter. An empty name restores the detected one, which stays visible in the details.
- **Custom picture:** click the device icon in the panel (or **Picture…**) and pick a photo or image (PNG, JPG, BMP, GIF…). It is shown in a circle in the panel, the table and the map. **Remove picture** brings the icon back.
- Names and pictures are remembered by the device's MAC address, so they survive new scans and IP address changes.
- The list can be saved as CSV and opened in Excel.

**Route** (Trasa)

- Traceroute to a website, IP address or device: which routers the path goes through, their names and how fast they respond. A bar on every hop shows the latency.

**Ports** (Porty)

- Port scan of a chosen device, for example `1-1024` or `80,443`. Well-known ports are labelled with what they are used for.
- Ports on which programs on this computer are listening, including the program name.

**Bluetooth**

- Paired and nearby devices, both classic and Bluetooth LE: name, type, manufacturer, signal and state. Scanning starts automatically when the page is opened.

**Wi-Fi**

- Nearby Wi-Fi networks: signal strength, band (2.4 / 5 / 6 GHz), channel, security and access point manufacturer. The network the computer is connected to is marked. Scanning starts automatically when the page is opened.

### How device details are found

The program only reads what devices publish on the network themselves: announced services (UPnP, Bonjour), Google Cast and Philips Hue information, the title of the device's web page, its certificate and the greeting line of SSH and FTP servers. The manufacturer is looked up by MAC address. It never logs in anywhere. Device type and operating system are an educated guess based on this information.

### Good to know

- Only private networks can be scanned. Scan only networks you own or have permission to scan.
- Sleeping phones and tablets may not respond. Just scan again a little later.
- Some phones use a different (private) MAC address for each Wi-Fi network. If a phone changes it, its custom name and picture need to be set again.
- The map shows connections to the router. Switches and Wi-Fi access points along the way cannot be detected remotely.
- Devices connected to the router over Wi-Fi are on the **Network map** and **Devices** pages. The Wi-Fi page shows access points, not the devices connected to them.
- Many Bluetooth devices do not broadcast a name and change their address regularly.
- If Wi-Fi networks do not load, turn on **Settings → Privacy & security → Location** in Windows.
- A VPN is recognised by the type and name of its network adapter. A VPN that is only a browser extension is not visible to the program.

### Internet connections

- On start the program asks Cloudflare for your public IP address.
- Speed is measured on every start. The program downloads from Hetzner servers (falling back to OVH and Clouvider) and uploads to Cloudflare (falling back to Sharktech and SOX).
- On a gigabit line the short start-up test transfers about 1 GB of data, the button test about 2 GB. On a metered connection turn off **Measure on start**.
- When tests are run very often, the servers may refuse for a while.
- Traceroute sends probes to the chosen target and the routers along the way.

Scan results, names and pictures are never sent anywhere.

### Where data is stored

Only on this computer, in `%LOCALAPPDATA%\Kami-Scanner`:

| File | Contents |
|---|---|
| `rychlost.csv` | speed test history |
| `zarizeni.txt` | custom device names and their pictures |
| `jazyk.txt` | chosen language (cs / en) |
| `obrazky\` | resized copies of the chosen pictures |

### Text report

```
Kami-Scanner.exe --report report.txt
```

Runs all tests and scans without a window and saves the result as text. Takes about a minute. Custom device names are used here too.

### Support

Kami Scanner is free. If you find it useful and would like to support its further development, you can buy me a coffee at **[buymeacoffee.com/kopeckyk](https://buymeacoffee.com/kopeckyk)**. The link is also in the program, under the **Support the author** button at the bottom left. Thank you!

---

The manufacturer database `data/oui.txt` is based on the public [IEEE registry](https://standards-oui.ieee.org/oui/oui.csv) / Databáze výrobců vychází z veřejného registru IEEE.
