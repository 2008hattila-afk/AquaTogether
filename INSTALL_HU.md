# AquaTogether 0.2.0 – Telepítési útmutató (magyar)

> **Állapot:** v0.2.0 – Teljesen lefordított `Server`, `TestClient`, `Tests` és **Windows 11 WPF `Launcher`**, valamint **BepInEx 5 + Harmony plugin prototípus** (`Plugin/`).
> A játékbeli multiplayer funkció **két valódi Subnautica (2018) kliensen még nem volt tesztelve**.

## 1. Követelmények
- **Windows 11** (x64)
- **Futtatáshoz:**
  - `.NET 8 Desktop Runtime` (tartalmazza a normál .NET 8 Runtime-ot is – a Launcherhez és a Szerverhez elég ez az egy!): https://dotnet.microsoft.com/download/dotnet/8.0
- **Forráskód / Plugin fordításához:**
  - `.NET 8 SDK`
  - A pluginhez: **saját, legális Subnautica (2018 / Legacy, Mono)** telepítés + **BepInEx 5 (Unity Mono x64)**
- **Nem támogatott:** Subnautica: Below Zero, IL2CPP buildek, sérült telepítés, jogosulatlan játékfájlok.

## 2. Gyors indítás (előre fordított programokkal)
1. Csomagold ki az `AquaTogether-0.2.0.zip` fájlt egy írható mappába, pl. `C:\AquaTogether` (ne a `Program Files`-ba).
2. Indítsd el a **WPF Launchert**:
   ```
   Build\Launcher\AquaTogether.exe
   ```
3. **Launcher nélkül is futtatható:**
   - Szerver: `run-server.bat --password titok --max 4 --port 11000`
   - Tesztkliens (2 ablakban kipróbálható): `run-testclient.bat 127.0.0.1 11000 Alice titok`
   - Automatizált tesztek: `run-tests.bat`

## 3. Szerver létrehozása és csatlakozás (Launcherrel)
1. **SZERVER LÉTREHOZÁSA** oldal: add meg a szerver nevét, világ nevét, opcionális jelszót, max. játékosszámot (2–8) és portot (`11000`), majd *Szerver indítása*.
   - A szerverállapotot zöld/szürke pont és élő napló mutatja.
   - Mentés: *Világ mentése* (automatikus mentés 5 percenként és leállításkor).
2. **CSATLAKOZÁS** oldal: add meg az IP-címet (helyben `127.0.0.1`), portot (`11000`), játékosnevet (2–24 karakter) és jelszót, majd *Csatlakozás*.
   - Látható a ping, világidő, protokollverzió (`v2`), játékoslista, chat és kapcsolati napló.
3. **Internetes játék baráttal:** engedélyezd a **TCP 11000** portot a Windows tűzfalon és a router porttovábbításán, vagy használj **ZeroTier / Tailscale** VPN-t.

## 4. Subnautica (2018) BepInEx 5 plugin fordítása és telepítése
A csomag **nem tartalmaz Subnautica vagy BepInEx fájlokat**.
1. Telepítsd a **BepInEx 5 (Unity Mono x64)** keretrendszert a saját, legális Subnautica (2018) mappádba.
2. Nyiss parancssort / PowerShellt az `AquaTogether` mappában, és fordítsd le a plugint:
   ```bat
   build-plugin.bat "C:\Utvonal\A\Subnauticahoz"
   ```
   A kimenet: `Build\Plugin\AquaTogether.Plugin.dll`.
3. Telepítsd a plugint:
   - **Launcherrel:** *JÁTÉK* oldal → válaszd ki a Subnautica telepítést → *Plugin telepítése (BepInEx)*.
   - **Kézzel:** másold a `Build\Plugin\AquaTogether.Plugin.dll` fájlt ide:
     `<Subnautica>\BepInEx\plugins\AquaTogether\AquaTogether.Plugin.dll`
4. Indítsd el a Subnauticát, lépj be egy mentett vagy új világba, majd nyomd meg az **F8** billentyűt a multiplayer ablak megnyitásához.
5. Add meg a szerver IP-címét, portját, játékosnevedet és jelszavadat → *Csatlakozás*.

> **Biztonság:** a jelszó PBKDF2 + HMAC-SHA256 kihívás–válasz alapon megy át, de a játékforgalom **nem titkosított**. Csak megbízható szerverhez csatlakozz, és használj egyedi jelszót.

## 5. Teljes újrafordítás forráskódból
```bat
build-all.bat
```
Lefuttatja az összes automatizált tesztet és újrafordítja a `Build\Server`, `Build\TestClient`, `Build\Tests` és `Build\Launcher` mappákat.
