# AquaTogether 0.2.0

Független, eredeti hálózati architektúrára épülő **kooperatív multiplayer projekt az eredeti Subnautica (2018 / Legacy, Unity Mono) PC-verzióhoz**.
Nem használ és nem tartalmaz Nitroxot, nem másol belőle kódot, nem kerüli meg a DRM-et vagy a licencellenőrzést, és **nem tartalmaz jogosulatlan Subnautica-játékfájlokat**.

> ## ⚠ Őszinte állapotjelentés (v0.2.0)
> - **Ami elkészült, Windows 11-en lefordítva és tesztelve van:** a **Protokoll v2** alapú szerver, kliens, hálózati réteg, telepítésfelismerő, a **WPF Launcher** (`Build\Launcher\AquaTogether.exe`) és **16/16 automatizált teszt**.
> - **Ami prototípus:** a **Subnautica (2018) BepInEx 5 + Harmony plugin** (`Plugin/AquaTogether.Plugin.csproj`) – tartalmazza a pozíció/sebesség/forgás szinkront, az interpolált 3D búvár-avatárt és az F8 játékon belüli ablakot.
> - **Ami MÉG NEM történt meg:** **két valódi Subnautica-kliensen történő élő játékbeli tesztelés.** A plugin lefordításához és kipróbálásához a saját, legális Subnautica (2018) telepítésed + BepInEx 5 kell (`build-plugin.bat`). Amíg ez nem történik meg, a játékbeli multiplayer **nem tekinthető késznek**.

## Funkciók valós állapota (0.2.0)

| Terület | Állapot | Megjegyzés |
|---|---|---|
| Dedikált szerver (TCP, Protokoll v2) | ✅ kész, tesztelt | 2–8 játékos, jelszó, 5 hibás próba → 30 mp tiltás, `status` parancs |
| Hitelesítés | ✅ kész, tesztelt | kihívás–válasz (PBKDF2-HMAC-SHA256 + HMAC-SHA256). **A forgalom nem titkosított.** |
| Játékos-állapot szinkron (pozíció, sebesség, forgás, életjelek, jelzők) | ◐ hálózati szinten kész, plugin prototípus | élő 2-klienses Subnautica teszt szükséges |
| Kliensoldali távoli avatár (`RemotePlayerAvatar`) | ◐ prototípus | 3D primitív búvár + névcímke + távolság + dead-reckoning interpoláció |
| Szerver-oldali validáció | ✅ kész, tesztelt | tartományok, sebességellenőrzés, NaN/∞ és hibás csomagok kezelése |
| Újracsatlakozás | ✅ kész, tesztelt | token alapú, mentett állapot visszaadása `ServerWelcome`-ban |
| `PlayerListRequest` / `PlayerListResponse` | ✅ kész, tesztelt | igény szerinti játékoslista-szinkron |
| Világmentés + backup + v1→v2 migráció | ◐ részleges | játékos-rekordok + világóra; világobjektumok még nincsenek |
| Chat | ✅ kész, tesztelt | szűrt, rate-limitelt |
| Telepítésfelismerő (+ BepInEx 5 / plugin verzióérzékelés) | ✅ kész, tesztelt | csak olvas; magyar/angol üzenetek |
| Windows 11 WPF Launcher (HU/EN) | ✅ **fordítva** (`0 Warning, 0 Error`) | státuszpontok, hibasávok, élő kapcsolati napló, sötét `ComboBox`, plugin másolás |
| Leltár, bázisépítés, élőlények, járművek, nyersanyagok | ❌ tervezett | későbbi verziókban |

## Projektstruktúra

```text
Launcher/         Windows 11 WPF indító (net8.0-windows, HU/EN)
Server/           Dedikált TCP szerver (net8.0)
Client/           Játékmotor-független kliens (net8.0)
Network/          Keretezett TCP kapcsolat, bájt/csomag számlálók (net8.0)
Shared/           Protokoll v2, PlayerState (Velocity!), képességmaszk (net8.0)
GameIntegration/  Telepítés- és BepInEx/plugin-felismerő, funkciókatalógus (net8.0)
Plugin/           Subnautica (2018) BepInEx 5 + Harmony prototípus (net472)
TestClient/       Konzolos tesztkliens / úszó bot (net8.0)
Tests/            16 automatizált teszt (net8.0)
Documentation/    Architektúra, Protokoll v2, Játékintegráció, Hibaelhárítás
Build/            Előre fordított: Launcher, Server, TestClient, Tests
```

## Gyors kipróbálás (Windows 11)

1. Telepítsd a **.NET 8 Desktop Runtime**-ot: https://dotnet.microsoft.com/download/dotnet/8.0
2. Indítsd el a Launchert: **`Build\Launcher\AquaTogether.exe`**
3. Vagy parancssorból:
   - Szerver: `run-server.bat --password titok --max 4`
   - Két tesztkliens: `run-testclient.bat 127.0.0.1 11000 Alice titok` és `run-testclient.bat 127.0.0.1 11000 Bob titok`
   - Automatizált tesztek: `run-tests.bat`

Részletes magyar telepítési útmutató: [INSTALL_HU.md](INSTALL_HU.md).
Subnautica plugin fordítása a saját telepítésed ellen: [Documentation/GAME_INTEGRATION.md](Documentation/GAME_INTEGRATION.md).
Hibaelhárítás: [Documentation/TROUBLESHOOTING_HU.md](Documentation/TROUBLESHOOTING_HU.md).

## Fordítás

```bat
build-all.bat
build-plugin.bat "C:\Utvonal\A\Sajat\Subnauticahoz"
```
A `AquaTogether.sln` minden projektje (a WPF Launcherrel együtt) **Windows 11-en, .NET 8.0.428 SDK-val lefordítva: 0 hiba, 0 figyelmeztetés**.

## Licenc / jogi megjegyzés
A Subnautica az Unknown Worlds Entertainment védjegye; az AquaTogether nem hivatalos és nem tartalmaz játékfájlokat. Saját, legálisan megvásárolt példány szükséges hozzá.
