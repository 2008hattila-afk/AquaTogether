# AquaTogether 1.0.0 – Plugin Build és Integrációs Tesztelési Útmutató

## 1. Előfeltételek

| Komponént | Verzió | Cél |
|-----------|--------|-----|
| Windows 11 (x64) | — | Fejlesztési platform |
| .NET 8 SDK | 8.0.428 | Forráskód fordításához (minden projekt) |
| .NET 8 Desktop Runtime | 8.0.x | Launcher futtatásához |
| .NET 8 Runtime | 8.0.x | Szerver, TestClient, Tests futtatásához |
| Subnautica (2018 / Legacy, Unity Mono) | Saját legális telepítés | Plugin fordításához és élő teszteléshez |
| BepInEx 5 (Unity Mono x64) | 5.4.x | Plugin betöltője a Subnautica mappájában |

> **Fontos:** A csomag **nem tartalmaz** Subnautica vagy BepInEx binárist. A plugin fordításához a saját, legális Subnautica telepítésed kell.

## 2. Fürráskód fordítása

### 2.1 Szerver, kliens, tesztek (net8.0)

```bat
cd C:\Utvonal\A\AquaTogether
dotnet build Server\AquaTogether.Server.csproj -c Release
dotnet build Client\AquaTogether.Client.csproj -c Release
dotnet build Tests\AquaTogether.Tests.csproj -c Release
```

Vagy mind egyben (követeli a .NET 8 SDK-t):

```bat
build-all.bat
```

A `build-all.bat` futtatja az automatizált teszteket is, és kilépési kód 1-et ad vissza ha bármely teszt hibázik.

### 2.2 Subnautica plugin (net472)

```bat
build-plugin.bat "C:\Program Files (x86)\Steam\steamapps\common\Subnautica"
```

A build ellenőrzi a következőket:
- `SubnauticaDir` meg van adva (paraméter vagy `SUBNAUTICA_DIR` környezeti változó)
- `BepInEx\core\BepInEx.dll` létezik
- `BepInEx\core\0Harmony.dll` létezik
- `Subnautica_Data\Managed\Assembly-CSharp.dll` létezik
- Unity DLL-ek (`UnityEngine.dll` vagy `UnityEngine.CoreModule.dll` stb.) feltételesen referenciálva

Kimenet: `Build\Plugin\AquaTogether.Plugin.dll`

## 3. Plugin telepítése a Subnautica-be

Opció A – Launcherrel:
1. Indítsd a Launcher-t: `Build\Launcher\AquaTogether.exe`
2. Lépj a **JÁTÉK** oldalon
3. Válaszd ki a Subnautica telepítési mappádat
4. Kattints **Plugin telepítése (BepInEx)** gombra

Opció B – Kézi másolás:
```cmd
copy Build\Plugin\AquaTogether.Plugin.dll "<Subnautica>\BepInEx\plugins\AquaTogether\AquaTogether.Plugin.dll"
```

## 4. Élő teszt két Subnautica-kliensen

1. Indítsd a szervert: `run-server.bat --password titok --max 2 --port 11000`
2. Indítsd el a Subnauticát ketten (két gépen vagy két külön Steam-fiókkal)
3. Mindkét gépre telepítsd a BepInEx 5-et és a plugint
4. Minden kliensen nyomd meg az **F8** billentyűt
5. Csatlakozz mindkettő ugyanarra a szerverre (`127.0.0.1:11000`, jelszó: `titok`)
6. Ellenőrizd a `BepInEx\LogOutput.log`-ot:
   - `[MP] Spawned remote avatar for '…'` — a másik játékos jelent meg
   - `[Net] Status: Connected` — sikeres kapcsolat
7. Mozgass egy kliensen — a másik kliensen a távoli bubur-avatar mozogni kell
8. Nyomd meg az **F8**-ot → **Játékoslista frissítése** — beide játékosnak kell megjelenniük a listában

## 5. Szerver admin parancsok

A szerver indításakor megadható admin jelszó (`--admin-password` vagy `AdminPassword` a `server.json`-ban). Bejelentkezés után a következő parancsok érhetők el a chatben (`/` előtaggal):

| Parancs | Leírás |
|---------|--------|
| `/login <jelszo>` | Admin hitelesítés (Pbkdf2-SHA256, 20000 iteráció) |
| `/kick <név>` | Játékos kikickelése a szerverről |
| `/ban <név>` | Játékos tiltása (kick + névlefrakció újraacsatlakozáskor) |
| `/save` | Világmentés lejátszása a lemezre |
| `/status` | Szerver állapota (online játékosok, uptime, világidő) |
| `/list` | Online játékosok listája azonosítókkal |
| `/stop` | Szerver leállítása |
| `/settime <másodperc>` | Világórának manuális beállítása |

Hitelesítés 10 percig érvényes, 이후 újra be kell jelentkezni.

## 6. Automatizált tesztek futtatása

```bat
run-tests.bat
```

Várható eredmény: `27/27 tests passed`, kilépési kód 0.

A tesztek ellenőrzik:
- Jelszó hitelesítés (hibás és helyes)
- Játékos állapot szinkron (pozíció, sebesség, forgás, életjelek, jelzők)
- Játékoslista kérés és leválasztás propagáció
- v1 → v2 világmentés migráció
- Név validáció (duplikált, túl rövid, tiltott karakterek)
- Szerver telephelség (max játékos)
- Protokoll verzió érvénytelenítés
- Sérült / rossz formátumú csomagok kezelése (szerver nem összeolvad)
- NaN / végtelen állapot kliens leválasztása (egy kliens nem érinti a másikat)
- Sebesség-túlépés szerversen Authoritativ visszautalás
- Chat sugározás, szűrés, rate limiting
- Újracsatlakozás (token alapú, ugyanaz az ID, mentett állapot)
- Név védelmi szabály (token nélküli játékos nem férhet hozzá foglalt névhöz)
- Mentés, szerver újraindítás, állapot visszaállítása, backup rotáció, rossz JSON helyreállítás
- Protokoll v2 kézfogás (képességek és verzió csere)
- Telepítési detektálás (HU hibaüzenetek, Below Zeroelsh junctions)
- **Admin /login: hibás és helyes jelszó**
- **Admin /kick: másik játékos kikickelése**
- **Admin /ban: tiltott játékos nem csatlakozhat újra ugyanazzal a névvel**
- **Admin /save: világmentés lemezre**
- **Admin /status: szerver állapot lekérdezése**
- **Admin /list: online játékosok listája**
- **Admin /settime: világidő beállítása**
- **Admin parancs hitelesítés nélkül elutasítása**
- **Jármű állapot szinkron (Seamoth, Cyclops, Prawn Suit)**
- **Jármű be/kilépés nyomon követése**
- **Bázisobjektum elhelyezés/törlés/állapot szinkron**
- **Leltárfrissítés szinkron (többi kliensnek)**
- **Tárolótároló tartalom szinkron**
- **Élőlény állapot szinkron (hal, predátorrí, leviatán)**
- **Világobjektum állapot szinkron (forráscsomópontok)**
- **Játékos életjelek (életerő, oxigén, étel, víz, állapotjelzők)**
- **Játékos újraélesztés szinkron**
- **Ismeretlen bővített csomagtípusok nem összeolvasztják a szervert**

## 7. Függőségi ellenőrzőlista

### Plugin csproj (`Plugin/AquaTogether.Plugin.csproj`)

| Referencia | Forrás | Feltétel |
|------------|--------|----------|
| `BepInEx.dll` | `$(SubnauticaDir)\BepInEx\core\BepInEx.dll` | Kötelező |
| `0Harmony.dll` | `$(SubnauticaDir)\BepInEx\core\0Harmony.dll` | Kötelező |
| `Assembly-CSharp.dll` | `$(SubnauticaDir)\Subnautica_Data\Managed\Assembly-CSharp.dll` | Kötelező |
| `UnityEngine.dll` | `$(SubnauticaDir)\Subnautica_Data\Managed\UnityEngine.dll` | Csak ha létezik (monolitikus) |
| `UnityEngine.CoreModule.dll` | `$(SubnauticaDir)\Subnautica_Data\Managed\UnityEngine.CoreModule.dll` | Csak ha létezik (moduláris) |
| `UnityEngine.PhysicsModule.dll` | `$(SubnauticaDir)\Subnautica_Data\Managed\UnityEngine.PhysicsModule.dll` | Csak ha létezik |
| `UnityEngine.IMGUIModule.dll` | `$(SubnauticaDir)\Subnautica_Data\Managed\UnityEngine.IMGUIModule.dll` | Csak ha létezik |
| `UnityEngine.TextRenderingModule.dll` | `$(SubnauticaDir)\Subnautica_Data\Managed\UnityEngine.TextRenderingModule.dll` | Csak ha létezik |
| `UnityEngine.InputLegacyModule.dll` | `$(SubnauticaDir)\Subnautica_Data\Managed\UnityEngine.InputLegacyModule.dll` | Csak ha létezik |

### Protokoll verzió egyezés

| Komponént | Verzió | Fájl |
|-----------|--------|------|
| Szerver | 2 | `Shared\ProtocolInfo.cs:5` |
| Kliens (net8.0) | 2 | `Shared\ProtocolInfo.cs:5` |
| Plugin (net472) | 2 | `Plugin\ProtocolV2Client.cs:70` |

Összeegyezve: minden komponens Protokoll v2-t használ.

### Bővített csomagtípusok (128–255)

| Típus | ID | Irány | Cél |
|-------|-----|------|-----|
| VehicleState | 128 | C↔S | Jármű pozíció, sebesség, forgás, foglaltság |
| VehicleEnter | 129 | C→S | Játékos beáll egy járműbe |
| VehicleLeave | 130 | C→S | Játékos kilép egy járműből |
| BaseObjectPlace | 131 | C→S | Bázisélem elhelyezése |
| BaseObjectRemove | 132 | C→S | Báziélem eltávolítása |
| BaseObjectState | 133 | S→C | Báziélem állapot szinkron |
| InventoryItem | 134 | C↔S | Leltár elem (vételek, mozgatás) |
| StorageContainerState | 135 | S→C | Tárolótároló tartalma |
| CreatureState | 136 | S→C | Élőlény állapota, pozíció, egészség |
| WorldObjectState | 137 | S→C | Világobjektum (forráscsomópont) állapota |
| PlayerVitals | 138 | C↔S | Életjelek (életerő, oxigén, étel, víz) |
| PlayerRespawn | 139 | C↔S | Újraélesztés szinkron |

## 8. Hibaelhárítás

| Hiba | Oka | Megoldás |
|------|-----|----------|
| `SubnauticaDir is not set` | Nincs megadva a Subnautica mappa | `build-plugin.bat "C:\Path\To\Subnautica"` vagy `SUBNAUTICA_DIR` változó |
| `BepInEx.dll not found` | Nincs BepInEx 5 telepítve | Telepítsd BepInEx 5 (Unity Mono x64) a Subnautica mappába |
| `0Harmony.dll not found` | Hiányzik a Harmony | BepInEx 5 tartalmazza, telepítsd újra |
| `Assembly-CSharp.dll not found` | Nem Subnautica 2018 Mono telepítés | Ellenőrizd, hogy Legacy (nem Below Zero, nem IL2CPP) van-e |
| `No .NET SDKs were found` | Nincs .NET 8 SDK | Telepítsd: https://dotnet.microsoft.com/download/dotnet/8.0 |
| F8 ablak nem nyílik | Plugin nem betöltve | Ellenőrizd `BepInEx\LogOutput.log`-ot, a DLL elérési útját |
| Távoli avatar nem látszik | Kliensek különböző szervereken | Egyetlen IP:port-ra csatlakozz mindkettővel |
| „Eltérő protokollverzió” | 0.1.0 és 0.2.0 keverése | Minden komponenst 0.2.0-ról buildelni kell |
| Admin parancs nem válaszol | Nincs admin jelszó beállítva | Indítsd a szervert `--admin-password` paraméterrel |

## 9. Utókövetelmények (következő verzióhoz)

- [ ] Két valódi Subnautica (2018) kliensen élő játékbeli teszt
- [ ] Subnautica 2025 október 83031 build kompatibilitás ellenőrzése (Assembly-CSharp.dll reflexió tagjai)
- [ ] Plugin sikeres buildje forráskódból (.NET 8 SDK + BepInEx 5 + Subnautica telepítéssel)
- [ ] TCP forgalom titkosítása (jelenleg csak a jelszó hitelesítése védett)
- [ ] Leltár, bázisépítés, élőlények, járművek teljes játékbeli integrációja a pluginban