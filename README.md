# IP Scanner

Program pro Windows, který ukáže údaje o počítači a zařízení v jeho okolí. Nepotřebuje instalaci ani Python nebo Node.

## Spuštění

Dvakrát klikněte na `Spustit.bat`. Při prvním spuštění se program sám sestaví (`IP-Scanner.exe`) překladačem, který je součástí 64bitových Windows 10 a 11. Potom lze spouštět přímo `IP-Scanner.exe`.

Po změně zdrojového kódu program zavřete a spusťte `sestavit.bat`.

## Co umí

| Záložka | Obsah |
|---|---|
| **Tento počítač** | IP adresa, IP adresa připojené VPN, veřejná IP adresa, router, DNS, procesor, paměť, grafika a disky. Tlačítka spustí test výkonu počítače a test rychlosti internetu. |
| **Zařízení v síti** | IP adresa, název, MAC adresa, výrobce, odezva a otevřené běžné porty. Výsledek lze uložit do CSV. |
| **Porty** | Podrobný sken portů vybraného zařízení (například `1-1024` nebo `80,443`) a přehled programů, které na tomto počítači čekají na připojení. |
| **Bluetooth** | Spárovaná zařízení a zařízení v okolí, klasická i LE. |
| **Wi-Fi** | Wi-Fi sítě v okolí: signál, pásmo, kanál a zabezpečení. |

Dvojklik na zařízení v síti ho přenese do záložky Porty.

## Dobré vědět

- Skenovat lze jen soukromé sítě. Skenujte pouze sítě, které vám patří nebo ke kterým máte svolení.
- Uspané telefony a tablety se nemusí ohlásit. Sken stačí po chvíli zopakovat.
- Zařízení připojená k routeru přes Wi-Fi najdete v záložce **Zařízení v síti**. Záložka Wi-Fi ukazuje vysílače, ne zařízení, která jsou k nim připojená.
- Mnoho Bluetooth zařízení název nevysílá a svou adresu pravidelně mění.
- Když se Wi-Fi sítě nenačtou, zapněte ve Windows **Nastavení → Soukromí a zabezpečení → Poloha**.
- VPN se pozná podle typu a názvu síťového adaptéru. VPN, která je jen rozšířením prohlížeče, program nevidí.

## Spojení s internetem

- Při spuštění se program zeptá služby Cloudflare na veřejnou IP adresu.
- Test internetu stahuje ze serveru Hetzner (záložně OVH) a odesílá na Cloudflare. Na rychlé lince přenese i přes 1 GB dat.

Výsledky skenů program nikam neposílá.

## Výpis do souboru

```
IP-Scanner.exe --report report.txt
```

Provede všechny testy a skeny bez okna a výsledek uloží jako text. Trvá přibližně minutu.

Databáze výrobců `data/oui.txt` vychází z veřejného [registru IEEE](https://standards-oui.ieee.org/oui/oui.csv).
