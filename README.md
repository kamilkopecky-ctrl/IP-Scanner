# Kami Scanner

Program pro Windows, který ukáže, co se děje v domácí síti. Změří skutečnou rychlost internetu, nakreslí mapu sítě, vypíše všechna zařízení a zjistí o nich, co se dá. Zařízením můžete dát vlastní názvy a obrázky.

Nepotřebuje instalaci ani Python nebo Node. Stačí Windows 10 nebo 11 (64bitové).

## Spuštění

Dvakrát klikněte na `Spustit.bat`. Při prvním spuštění se program sám sestaví (`Kami-Scanner.exe`) překladačem, který je součástí Windows. Potom lze spouštět přímo `Kami-Scanner.exe`.

Po změně zdrojového kódu program zavřete a spusťte `sestavit.bat`.

## Co umí

### Rychlost

- **Rychlost internetu velkým písmem.** Program ji opravdu měří: stahuje a odesílá data přes několik spojení najednou. Měří se při každém spuštění, nebo tlačítkem.
- **Odezva, její kolísání a ztracené pakety.**
- **Živý graf** toho, co počítač právě stahuje a odesílá, za poslední minutu.
- **IP adresy:** adresa počítače v síti, adresa připojené VPN a veřejná adresa, pod kterou vás vidí internet.
- **Údaje o počítači** (procesor, paměť, systém) a krátký **test jeho výkonu**.

### Mapa sítě

- Internet, router a kolem něj všechna nalezená zařízení. Každé má ikonu podle druhu (telefon, televize, reproduktor, tiskárna…) nebo obrázek, který mu dáte.
- Tento počítač je zvýrazněný modře, připojená VPN je vidět jako samostatná větev.
- Kliknutím na zařízení se otevřou jeho podrobnosti.

### Zařízení

- Stejná zařízení v tabulce: název, IP adresa, druh, výrobce, MAC adresa, odezva a otevřené porty. Řadit lze podle kteréhokoli sloupce.
- **Podrobnosti zařízení** v panelu vpravo: všechno, co o sobě zařízení prozradilo, třeba model, verzi firmwaru nebo název webové stránky.
- Tlačítka v panelu otevřou webové rozhraní zařízení, prověří jeho porty nebo vysledují trasu k němu.
- **Vlastní název:** klikněte na tužku vedle názvu, napište svůj a potvrďte klávesou Enter. Prázdný název vrátí ten zjištěný. Zjištěný název zůstane vidět v podrobnostech.
- **Vlastní obrázek:** klikněte na ikonu zařízení v panelu (nebo na **Obrázek…**) a vyberte fotku či obrázek (PNG, JPG, BMP, GIF…). Obrázek se zobrazí v kruhu v panelu, v tabulce i na mapě. Tlačítko **Odebrat obrázek** vrátí ikonu.
- Názvy a obrázky se pamatují podle MAC adresy zařízení, takže zůstanou i po dalším hledání a když zařízení dostane jinou IP adresu.
- Seznam lze uložit do CSV a otevřít v Excelu.

### Trasa

- Trasování k webu, IP adrese nebo zařízení: přes které routery cesta vede, jak se jmenují a jak rychle odpovídají. Pruh u každého kroku ukazuje odezvu.

### Porty

- Sken portů vybraného zařízení, například `1-1024` nebo `80,443`. U známých portů je napsané, k čemu slouží.
- Seznam portů, na kterých programy v tomto počítači čekají na připojení, i s názvem programu.

### Bluetooth

- Spárovaná zařízení a zařízení v okolí, klasická i Bluetooth LE: název, druh, výrobce, signál a stav. Hledat se začne samo při otevření stránky.

### Wi-Fi

- Wi-Fi sítě v okolí: síla signálu, pásmo (2,4 / 5 / 6 GHz), kanál, zabezpečení a výrobce vysílače. Síť, ke které je počítač připojený, je označená. Hledat se začne samo při otevření stránky.

## Jak program zjišťuje podrobnosti o zařízeních

Čte jen to, co zařízení v síti sama zveřejňují: ohlášené služby (UPnP, Bonjour), informace Google Cast a Philips Hue, název úvodní webové stránky, certifikát a úvodní řádek serverů SSH a FTP. Výrobce pozná podle MAC adresy. Nikam se nepřihlašuje. Druh zařízení a operační systém jsou odhad podle těchto údajů.

## Dobré vědět

- Skenovat lze jen soukromé sítě. Skenujte pouze sítě, které vám patří nebo ke kterým máte svolení.
- Uspané telefony a tablety se nemusí ohlásit. Sken stačí po chvíli zopakovat.
- Některé telefony používají pro každou Wi-Fi síť jinou (soukromou) MAC adresu. Když ji telefon změní, vlastní název a obrázek je potřeba nastavit znovu.
- Mapa ukazuje spojení s routerem. Přepínače a Wi-Fi vysílače po cestě nejdou na dálku zjistit.
- Zařízení připojená k routeru přes Wi-Fi najdete na stránkách **Mapa sítě** a **Zařízení**. Stránka Wi-Fi ukazuje vysílače, ne zařízení, která jsou k nim připojená.
- Mnoho Bluetooth zařízení název nevysílá a svou adresu pravidelně mění.
- Když se Wi-Fi sítě nenačtou, zapněte ve Windows **Nastavení → Soukromí a zabezpečení → Poloha**.
- VPN se pozná podle typu a názvu síťového adaptéru. VPN, která je jen rozšířením prohlížeče, program nevidí.

## Spojení s internetem

- Při spuštění se program zeptá služby Cloudflare na veřejnou IP adresu.
- Rychlost se měří při každém spuštění. Program stahuje ze serverů Hetzner (záložně OVH a Clouvider) a odesílá na Cloudflare (záložně Sharktech a SOX).
- Na gigabitové lince přenese krátké měření při spuštění asi 1 GB dat, měření tlačítkem asi 2 GB. Na omezeném připojení vypněte volbu **Měřit při spuštění**.
- Při velmi častém měření mohou servery dočasně odmítat.
- Trasování posílá dotazy zadanému cíli a routerům po cestě.

Výsledky skenů, názvy ani obrázky program nikam neposílá.

## Kde jsou uložená data

Vše jen v tomto počítači, ve složce `%LOCALAPPDATA%\Kami-Scanner`:

| Soubor | Obsah |
|---|---|
| `rychlost.csv` | historie měření rychlosti |
| `zarizeni.txt` | vlastní názvy zařízení a jejich obrázky |
| `obrazky\` | zmenšené kopie vybraných obrázků |

## Výpis do souboru

```
Kami-Scanner.exe --report report.txt
```

Provede všechny testy a skeny bez okna a výsledek uloží jako text. Trvá přibližně minutu. Vlastní názvy zařízení se použijí i tady.

Databáze výrobců `data/oui.txt` vychází z veřejného [registru IEEE](https://standards-oui.ieee.org/oui/oui.csv).
