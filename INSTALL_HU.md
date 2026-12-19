# AquaTogether 1.0.0 – Telepítési útmutató (magyar)

> **Állapot:** v1.0.0 – A **Launcher**, **Szerver**, **TestClient** és **Tests** teljes mértékben lefordítva Windows 11-re.
> A játékbeli multiplayer (két valódi Subnautica kliens között) **MÉG NEM Volt tesztelve** – a Subnautica BepInEx 5 plugin fordításához a saját, legális Subnautica (2018) telepítésed szükséges.

## 1. Követelmények

### Futtatáshoz (Launcher – ajánlott)
- **Windows 10 / 11 (x64)**
- **Nincs szükség külön .NET telepítésre** – a Launcher önmagában tartalmazza a .NET 8 futtatókörnyezetet (self-contained).

### Konzolos eszközökhez (Szerver, Tesztkliens, Tesztek)
- **.NET 8 Desktop Runtime** (tartalmazza a futtatókörnyezetet): https://dotnet.microsoft.com/download/dotnet/8.0
- Vagy .NET 8 SDK, ha forráskódból akarod fordítani.

### Subnautica pluginhez (opcionális, játékbelileg)
- Saját, **legális Subnautica (2018 / Legacy, Unity Mono)** telepítés
- **BepInEx 5 (Unity Mono x64)** a Subnautica mappájában
- .NET 8 SDK a plugin fordításához

> **Nem támogatott:** Subnautica: Below Zero, IL2CPP buildek, serult telepites, jogosulatlan játékfájlok.

## 2. Gyors indítás (előre fordított programokkal)

1. Csomagold ki az `AquaTogether-1.0.0-Windows` mappát egy írható helyre, pl. `C:\AquaTogether` (ne a `Program Files`-ba, mert ott nincs írási jog).
2. Indítsd el a **WPF Launchert**:
   ```
   Release\Launcher\AquaTogether.exe
   ```
3. A Launcherről indíthatod a szervert és csatlakozhatasz hozzá egy klienssel.
4. Konzolos használat (Launcher nélkül is):
   - Szerver: `Release\run-server.bat --jelszo titok --max 4 --port 11000`
   - Két tesztkliens (két ablakban):
     `Release\run-testclient.bat 127.0.0.1 11000 Alice titok`
     `Release\run-testclient.bat 127.0.0.1 11000 Bob titok`
   - Automatizált tesztek: `Release\run-tests.bat`

## 3. Szerver létrehozása és barátod csatlakozása (Launcherrel)

### 3.1 Szerver indítása

1. Nyisd meg a Launchert (`Release\Launcher\AquaTogether.exe`).
2. Váltsd a **SZERVER LÉTREHOZÁSA** lapra.
3. Add meg:
   - **Szerver neve** (pl. "AquaTogether Server")
   - **Világ neve** (pl. "world1")
   - **Jelszó** (opcionális, de ajánlott)
   - **Max. játékos** (2–8, alapértelmezett: 4)
   - **Port** (alapértelmezett: 11000)
4. Kattints a **Szerver indítása** gombra.
   - A zöld/szürke állapotpont jelzi, hogy a szerver fut.
   - Az élő napló a képernyő alján nyomon követi a szerver tevékenysékeit.
   - A világ automatikusan mentésre kerül 5 percenként és a szerver leállításakor.

### 3.2 Csatlakozás a szerverhez (ugyanazon a gépen)

1. Váltsd a **CSATLAKOZÁS** lapra.
2. Add meg:
   - **Host/IP**: `127.0.0.1` (helyi gépről)
   - **Port**: `11000` (azonnod a szerver indításakor megadott portot)
   - **Játékos neve** (2–24 karakter)
   - **Jelszó** (ha a szerveren jelszó van beállítva)
3. Kattints a **Csatlakozás** gombra.
   - Ha sikeres, a státusz zöldre változik és megjelenik a játékoslista, ping, világidő és protokoll verzió (v2).
   - Az üzenetválasztó ablakban chatelhetsz a szerverrel és más játékossal.

### 3.3 Csatlakozás baráttal interneten keresztül

1. A szerver gépén engedélyezd a **TCP 11000** portot a Windows tűzfalon:
   - Vezérlőpult → Rendszer és biztonság → Windows Vűzfalat haladó biztonsága → Bejövő kapcsolatok → Új szabály → Port → TCP 11000 → Engedélyezés.
2. Ha router mögött vagy, állítsd be a **porttovábbítást**: TCP 11000 → a szerver gép helyi IP-címe.
3. Add a barátodnak az **ingyenes IP-címedet** (pl. https://whatismyipaddress.com) és a portot (11000).
4. Alternatív megoldás: használd a **ZeroTier** vagy **Tailscale** VPN-t, amely eltüreci a porttováfordítás igényét.
5. A barátod a Launcheren a **CSATLAKOZÁS** oldalon ad meg az IP-címed, portot, nevét és jelszót, majd csatlakozik.

## 4. Subnautica (2018) BepInEx 5 plugin fordítása és telepítése

A kiadás **nem tartalmaz Subnautica vagy BepInEx fájlokat** – ezeket a saját, legális telepítésedből kell használnod.

1. Telepítsd a **BepInEx 5 (Unity Mono x64)** keretrendszert a Subnautica (2018) mappádba.
2. Nyiss parancssort / PowerShellt az `AquaTogether-1.0.0-Windows` mappában, és fordítsd le a plugint:
   ```bat
   Release\build-plugin.bat "C:\Utvonal\A\Subnauticahoz"
   ```
   A kimenet: `Build\Plugin\AquaTogether.Plugin.dll`.
3. Telepítsd a plugint:
   - **Launcherrel:** *JÁTÉK* oldal → válaszd ki a Subnautica telepítést → *Plugin telepítése (BepInEx)*.
   - **Kézzel:** másold a `Build\Plugin\AquaTogether.Plugin.dll` fájlt ide:
     `<Subnautica>\BepInEx\plugins\AquaTogether\AquaTogether.Plugin.dll`
4. Indítsd el a Subnauticát, lépj be egy világba, és nyomd meg az **F8** billentyűt a multiplayer ablak megnyitásához.
5. Add meg a szerver IP-címét, portját, játékosnevedet és jelszavadat → *Csatlakozás*.

> **Biztonság:** a jelszó PBKDF2 + HMAC-SHA256 kihívás–válasz alapon megy át, de a játékforgalom **nem titkosított**. Csak megbízható szerverhez csatlakozz, és használd az egyedi jelszavat.

## 5. Teljes újrafordítás forráskódból

Ha a forráskódot módosítod, újrafordíthatod mindent:

```bat
build-all.bat
```

Ez futtatja az összes automatizált tesztet és újrafordítja a `Release\Launcher`, `Release\Server`, `Release\TestClient` és `Release\Tests` mappákat.

A plugint külön kell fordítani a saját Subnautica telepítésed ellen:

```bat
build-plugin.bat "C:\Utvonal\A\Sajat\Subnauticahoz"
```

## 6. Fontos tudnivalók

| Terület | Állapot |
|---------|---------|
| Dedikált szerver (TCP, Protokoll v2) | ✅ Kész, tesztelt (2–8 játékos, jelszó, admin parancsok) |
| Szerver admin parancsok | ✅ `/login`, `/kick`, `/ban`, `/save`, `/status`, `/list`, `/settime`, `/stop` |
| Hitelesítés | ✅ Kihívás–válasz (PBKDF2-HMAC-SHA256). Forgalom nem titkosított. |
| Játékoslista szinkron | ✅ Kész, tesztelt |
| Chat | ✅ Kész, szűrt és rate-limitelt |
| Újracsatlakozás | ✅ Token alapú |
| Windows 11 WPF Launcher (HU/EN) | ✅ Kész, self-contained |
| Subnautica BepInEx 5 plugin | ◐ Prototípus – saját telepítés ellen fordítható |
| Két valódi Subnautica kliens közötti játékbeli teszt | ❌ **Még nem történt meg** |

> ⚠ **Ne állítsd, hogy a játékbeli multiplayer működik**, amíg két külön Subnautica klienssel nem tesztelted a pluginnal együtt. A hálózati réteg (szerver + kliens kommunikáció) volledig működőképes, de a Subnautica bridge integrációhoz élő két-klienses teszt szükséges.

## 7. Hibaelhárítás

- **Launcher nem indul:** Győződj meg róla, hogy Windows 10/11 x64-en futtatsz. A Launcher self-contained, nincs szükség .NET telepítésre.
- **Szerver nem indul:** Ellenőrizd, hogy a port (alapértelmezett: 11000) nincs más alkalmazás által felhasználva. A `Release\logs\` mappa a hibákat naplózza.
- **Nem lehet csatlakozni:** Ellenőrizd a Windows tűzfalbeállításokat (TCP 11000) és hogy a szerver IP-címe helyes legyen.
- **Plugin nem fordul:** Ellenőrizd, hogy BepInEx 5 (Unity Mono x64) van-e a Subnautica mappában, és hogy a `Subnautica.exe` és `Assembly-CSharp.dll` léteznek.
- Részletes hibaelhárítás: [Documentation\TROUBLESHOOTING_HU.md](../Documentation/TROUBLESHOOTING_HU.md)

## 8. Fájllista a kiadásban

```
Release\
├── Launcher\               # WPF indító (self-contained, .NET futtatókörnyezettel)
│   ├── AquaTogether.exe
│   ├── AquaTogether.dll
│   ├── AquaTogether.deps.json
│   ├── AquaTogether.runtimeconfig.json
│   ├── AquaTogether.Client.dll
│   ├── AquaTogether.GameIntegration.dll
│   ├── AquaTogether.Network.dll
│   ├── AquaTogether.Shared.dll
│   └── ... (minden .NET futtatókörnyezeti DLL)
├── Server\                 # Dedikált szerver (framework-dependent)
│   ├── AquaTogether.Server.exe
│   ├── AquaTogether.Server.dll
│   └── ... (közös DLL-ekkel)
├── TestClient\             # Konzolos tesztkliens
│   ├── AquaTogether.TestClient.exe
│   └── ... (közös DLL-ekkel)
├── Tests\                  # Automatizált tesztek
│   ├── AquaTogether.Tests.exe
│   └── ... (közös DLL-ekkel)
├── run-server.bat          # Szerver indítása
├── run-testclient.bat      # Tesztkliens indítása
├── run-tests.bat           # Automatizált tesztek futtatása
├── build-plugin.bat        # Subnautica plugin fordítása
├── server.json             # Szerver konfiguráció
└── data\                   # Világadatok, mentések, backupok (automatikusan jön létre)
```

A teljes forráskód és dokumentáció a gyökérmappában: `AquaTogether.sln`, `Launcher/`, `Server/`, `Client/`, `Shared/`, `Network/`, `Plugin/`, `TestClient/`, `Tests/`, `Documentation/`.
