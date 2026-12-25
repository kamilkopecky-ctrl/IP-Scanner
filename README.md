# Kami Scanner

Program pro Windows, který změří rychlost internetu, nakreslí mapu domácí sítě a ukáže, co o sobě zařízení prozradí. Nepotřebuje instalaci ani Python nebo Node.

## Spuštění

Dvakrát klikněte na `Spustit.bat`. Při prvním spuštění se program sám sestaví (`Kami-Scanner.exe`) překladačem, který je součástí 64bitových Windows 10 a 11. Potom lze spouštět přímo `Kami-Scanner.exe`.

Po změně zdrojového kódu program zavřete a spusťte `sestavit.bat`.

## Co umí

| Stránka | Obsah |
|---|---|
| **Rychlost** | Skutečně změřené stahování a odesílání, odezva, její kolísání a ztracené pakety. Živý graf toho, co počítač právě přenáší. IP adresa, IP adresa VPN, veřejná IP adresa, údaje o počítači a test jeho výkonu. |
| **Mapa sítě** | Internet, router a zařízení kolem něj. Kliknutím na zařízení se otevřou podrobnosti. |
| **Zařízení** | Stejná zařízení v tabulce: název, druh, výrobce, MAC adresa, odezva a otevřené porty. Lze uložit do CSV. |
| **Trasa** | Trasování: přes které routery vede cesta k webu nebo zařízení a jak rychle odpovídají. |
| **Porty** | Sken portů vybraného zařízení (například `1-1024` nebo `80,443`) a programy, které na tomto počítači čekají na připojení. |
| **Bluetooth** | Spárovaná zařízení a zařízení v okolí, klasická i LE. |
| **Wi-Fi** | Wi-Fi sítě v okolí: signál, pásmo, kanál a zabezpečení. |

## Jak program zjišťuje podrobnosti o zařízeních

Čte jen to, co zařízení v síti sama zveřejňují: ohlášené služby (UPnP, Bonjour), informace Google Cast a Philips Hue, název úvodní webové stránky, certifikát a úvodní řádek serverů SSH a FTP. Nikam se nepřihlašuje. Druh zařízení a operační systém jsou odhad podle těchto údajů.

## Dobré vědět

- Skenovat lze jen soukromé sítě. Skenujte pouze sítě, které vám patří nebo ke kterým máte svolení.
- Uspané telefony a tablety se nemusí ohlásit. Sken stačí po chvíli zopakovat.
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
- Poslední měření se ukládají jen v počítači, ve složce `%LOCALAPPDATA%\Kami-Scanner`.

Výsledky skenů program nikam neposílá.

## Výpis do souboru

```
Kami-Scanner.exe --report report.txt
```

Provede všechny testy a skeny bez okna a výsledek uloží jako text. Trvá přibližně minutu.

Databáze výrobců `data/oui.txt` vychází z veřejného [registru IEEE](https://standards-oui.ieee.org/oui/oui.csv).
