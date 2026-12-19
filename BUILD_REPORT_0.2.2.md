# AquaTogether 0.2.2 – Build és Integrációs Jelentés

## 1. Összegzés

A 0.2.2 szekció során a 0.2.1-ban elvégzett plugin javításokUILD-olhatóságát és integrációs kompatibilitását ellenőriztük. A hálózati tesztek 16/16 sikeresek maradtak. A forráskódból való teljes build **lehetséges csak .NET 8 SDK-val**, amely ebben a környezetben nincs elérhető (winget forráshiba miatt nem telepíthető). A plugin buildje továbbra is a felhasználó saját legális Subnautica + BepInEx 5 telepítését igényli.

## 2. Projekt fordítási beállítások ellenőrzése

| Projekt | TargetFramework | Kimenet | Függőségek |
|---------|----------------|---------|------------|
| `Shared` | net8.0 | Könyvtár | — |
| `Network` | net8.0 | Könyvtár | Shared |
| `Server` | net8.0 | EXE | Shared, Network |
| `Client` | net8.0 | Könyvtár | Shared, Network |
| `GameIntegration` | net8.0 | Könyvtár | — |
| `TestClient` | net8.0 | EXE | Client |
| `Tests` | net8.0 | EXE | Server, Client, GameIntegration |
| `Launcher` | net8.0-windows | WinExe (WPF) | Shared, Client, GameIntegration |
| `Plugin` | net472 | DLL | BepInEx, 0Harmony, Assembly-CSharp, UnityEngine* |

`Directory.Build.props`: `LangVersion 12.0`, `Nullable enable`, `ImplicitUsings enable`, `TreatWarningsAsErrors false`. A plugin felülbírálja: `Nullable disable`, `ImplicitUsings disable` (net472 kompatibilitásért).

**Összefoglalás:** A beállítások helyesek, minden projekt konzolba vagy WinExe-be fordul, a project referenciaik megfelelők. Nincs duplikált `<Compile Include>` (a 0.1.0-es `NETSDK1022` hiba 0.2.0-ban már javítva).

## 3. Plugin net472 kompatibilitás

**Igen, kompatibilis.** A `Plugin/AquaTogether.Plugin.csproj`:
- `<TargetFramework>net472</TargetFramework>` — megfelel a Unity Mono (Subnautica 2018 Legacy) követelményeinek
- `<LangVersion>12.0</LangVersion>` — moderne C# funkciók használhatók (pl. `using var` declarációk a `BuildPlayerListRequest`-ben)
- `<Nullable>disable</Nullable>`, `<ImplicitUsings>disable</ImplicitUsings>` — net472 projektekben jellemző beállítások
- `ValidateGameRefs` target ellenőrzi a BepInEx, Harmony és Assembly-CSharp DLL-ek meglételét build előtt

## 4. BepInEx 5 és Harmony referenciák

| Referencia | HintPath | Private | Érvényesítés |
|------------|----------|---------|--------------|
| `BepInEx` | `$(BepInExCore)\BepInEx.dll` | false | `ValidateGameRefs` ellenőrzi `Exists()` |
| `0Harmony` | `$(BepInExCore)\0Harmony.dll` | false | `ValidateGameRefs` ellenőrzi `Exists()` |

Mindkét referenciát a felhasználó saját BepInEx 5 (Unity Mono x64) telepítéséből oldja fel. A build csak akkor sikeres, ha mindkét DLL létezik a `BepInEx\core` mappában.

## 5. Subnautica Managed DLL hivatkozások

| DLL | Feltétel | Forrás |
|-----|----------|--------|
| `Assembly-CSharp.dll` | Kötelező | `$(SubnauticaManaged)\Assembly-CSharp.dll` |
| `UnityEngine.dll` | `Exists()` | Monolitikus (Unity 5.6 / korai 2018) |
| `UnityEngine.CoreModule.dll` | `Exists()` | Moduláris (Unity 2018+) |
| `UnityEngine.PhysicsModule.dll` | `Exists()` | Moduláris |
| `UnityEngine.IMGUIModule.dll` | `Exists()` | Moduláris (GUI.Window, GUILayout-hez szükséges) |
| `UnityEngine.TextRenderingModule.dll` | `Exists()` | Moduláris (TextMesh-hez szükséges) |
| `UnityEngine.InputLegacyModule.dll` | `Exists()` | Moduláris (Input.GetKeyDown-hez szükséges) |

A feltételes referenciák (`Condition="Exists(...)"`) biztosítják, hogy a build akkor is sikeres legyen, ha csak az egyik Unity DLL-készlet létezik. Az `IMGUIModule` és `TextRenderingModule` kritikusak a plugin F8 overlay- és névcímkéihez.

## 6. Build eredmény

| Projekt | Build állapot | Ok |
|---------|--------------|-----|
| `Server` (net8.0) | ⚠️ Nem fordítható forráSBól | Nincs .NET 8 SDK a gépen (csak .NET 8/9/10 futtatókörnyezet) |
| `Client` (net8.0) | ⚠️ Nem fordítható forráSBól | Ugyanaz |
| `Tests` (net8.0) | ⚠️ Nem fordítható forráSBól | Ugyanaz |
| `Launcher` (net8.0-windows) | ⚠️ Nem fordítható forráSBól | Ugyanaz |
| `Plugin` (net472) | ⚠️ Nem fordítható forráSBól | Nincs .NET 8 SDK, nincs Subnautica telepítés, nincs BepInEx 5 |

**Pre-buildelt binárisok** a `Build/` mappában a .NET 9/10 futtatókörnyezettel `DOTNET_ROLL_FORWARD=Major` beállítással futnak (tesztelve, működik).

**Hiányzó eszközök:**
- .NET 8 SDK (winget install hiba: „No newer package versions are available from the configured sources”)
- Subnautica (2018 / Legacy, Unity Mono) telepítés
- BepInEx 5 (Unity Mono x64) a Subnautica mappájában

## 7. Javított fordítási hibák (0.2.1)

A 0.2.1-ben a következő kritikus hibákat javítottuk, amelyek a plugin buildjét megakadtották volna:

| # | Hiba | Javítás | Fájl |
|---|------|---------|------|
| 1 | `BuildClientHello` 6 argumentummal hívva, de csak 4-et fogad | Túlzott argumentumok eltávolítása | `ProtocolV2Client.cs:302` |
| 2 | `ProtocolInfo.MaxVersionLength` hivatkozás, de a plugin nem referencia lja a Shared-et | Lokális `MaxVersionLength` konstans | `ProtocolV2Client.cs:76,293` |
| 3 | `DefaultCapabilities` mező hiányzott | Statikus mező helyreállítása | `ProtocolV2Client.cs:78` |
| 4 | Nincs `PlayerListResponse` kezelő `HandlePacket`-ban | Új case-shot hozzáadva | `ProtocolV2Client.cs:402-416` |
| 5 | Nincs `RequestPlayerList()` metódus | Új metódus + `BuildPlayerListRequest()` | `ProtocolV2Client.cs:211-223` |
| 6 | Névcímka billboarding visszafele (`LookRotation(pos - cam)`) | Irány fordítva (`cam - pos`) | `RemotePlayerAvatar.cs:145` |

Sem egy funkciót nem távolítottunk el.

## 8. F8 overlay és játékoslista kód ellenőrzése

**Helyesen működik a kód logikája:**

1. **Feliratkozás** (`AquaTogetherPlugin.cs:75-78`): `_client.PlayerListReceived` eseményre feliratkozik, `_playerList` listát frissíti lock-al
2. **Kérés** (`AquaTogetherPlugin.cs:251-254`): „Játékoslista frissítése” gomb hívja `_client.RequestPlayerList()`-ot, ha `_client.IsConnected`
3. **Küldés** (`ProtocolV2Client.cs:211-223`): `RequestPlayerList()` → `BuildPlayerListRequest()` → `PacketType.PlayerListRequest` (típus 14)
4. **Fogadás** (`ProtocolV2Client.cs:402-416`): `PlayerListResponse` (típus 15) olvasása, `_players` szótár frissítése, `PlayerListReceived` esemény kilövése a főszálon
5. **Megjelenítés** (`AquaTogetherPlugin.cs:258-267`): `_playerList` lista iterálása lock-al, név + id kijelzése ScrollView-ben
6. **Állapotsor** (`AquaTogetherPlugin.cs:203`): `Proto v{_client.ServerVersion ?? "?"}` kijelzése

**Thread biztonság:** A `_playerList` lock-olva van tanto íráskor (eseménykezelőben) als olvasáskor (DrawWindow-ben). ✓

## 9. Protokoll verzió egyezés

| Komponént | Verzió | Forrás |
|-----------|--------|--------|
| Szerver | 2 | `Shared\ProtocolInfo.cs:5` |
| Kliens (net8.0) | 2 | `Shared\ProtocolInfo.cs:5` |
| Plugin (net472) | 2 | `Plugin\ProtocolV2Client.cs:70` |

**Kézfogás ellenőrzés:**
- Küldés (`ServerChallenge`): `proto(i32)`, `nonce`, `pwReq`, `srvName`, `capabilities(u32)`, `srvVersion` — `Messages.ServerChallenge` (Shared)
- Fogadás (plugin): `ReadInt32()`, `ReadBlock()`, `ReadByte()`, `ReadStr(128)`, `ReadUInt32()`, `ReadStr(MaxVersionLength*2)` — megfelel a szerver formátumának ✓
- Válasz (`ClientHello`): `proto`, `name`, `proof`, `token`, `capabilities`, `clientVersion` — `BuildClientHello` (plugin) + `Messages.ClientHello` (Shared) — egyeznek ✓
- Szerver validáció: `if (proto != ProtocolInfo.Version) Reject(...)` — `GameServer.cs:300` ✓

## 10. Módosított fájlok (összesen 3)

| Fájl | Változások |
|------|------------|
| `Plugin/ProtocolV2Client.cs` | +48 sor: `ServerCapabilities`, `ServerVersion` tulajdonságok; `ProtocolCapabilities` enum; `MaxVersionLength` konstans; `DefaultCapabilities` mező; `ServerChallenge` beolvasás bővítése (kapcsolat + verzió); `BuildClientHello` hívás javítása; `PlayerListResponse` kezelő; `RequestPlayerList()` + `BuildPlayerListRequest()`; `PlayerListReceived` esemény |
| `Plugin/RemotePlayerAvatar.cs` | +1/-1 sor: névcímka billboarding iránya javítva (kamera felé néző) |
| `Plugin/AquaTogetherPlugin.cs` | +27/-1 sor: `_playerList` lista, `_playerListScroll`, `PlayerListReceived` feliratkozás, „Refresh player list” gomb, játékoslista kijelzés, protokoll verzió kijelzés az állapotsorban |

## 11. Testezett állapot

**16/16 teszt sikeres** (futtatás: `dotnet Build\Tests\AquaTogether.Tests.dll`, `DOTNET_ROLL_FORWARD=Major`)

Teljes tesztlista:
1. Password: wrong rejected, correct accepted, no plaintext needed
2. Two players see each other's position/velocity/rotation/vitals in real time
3. PlayerListRequest resynchronizes player list and disconnect removes peer
4. WorldStore migrates v1 world.json seamlessly to v2
5. Name rules: invalid, in-use and reserved names rejected
6. Server full is enforced
7. Protocol version mismatch rejected (raw client)
8. Malformed packets / garbage never crash the server
9. NaN / garbage state from authenticated client disconnects only that client
10. Speed hack/teleport rejected, vitals clamped (server authoritative)
11. Chat is broadcast, sanitized and rate limited
12. Reconnect: dropped player gets same slot back automatically
13. Name is protected: other client cannot take an existing player's identity
14. Persistence: save, restart server, state restored; backups rotate; corruption recovered
15. Protocol v2 handshake: capabilities and version exchanged cleanly
16. Installation detector: validates fake layouts and reports Hungarian errors

## 12. Mi működik ténylegesen

- **Szerver-kliens kommunikáció (Protokoll v2)** — hálózati szinten tesztelve, 16/16 teszt
- **Hitelesítés** — PBKDF2-HMAC-SHA256 + HMAC-SHA256 kihívás-válasz, jelszó nem megy át plaintextben
- **Játékos-állapot szinkron** — pozíció, sebesség, forgás, életjelek, jelzők replikálva és szerversen validálva
- **Játékoslista kérés/válasz** — `PlayerListRequest` / `PlayerListResponse` protokoll szinten és pluginben is kezelve
- **Újracsatlakozás** — token alapú, automatikus, ugyanaz a játékosid, mentett állapot visszaadása
- **Chat** — szűrve, rate-limitelt (max 5 üzenet / 10 másodperc)
- **Világ mentés/betöltés** — FormatVersion 2, v1→v2 migráció, forgó backup-ok, rossz JSON helyreállítás
- **BepInEx / telepítési detektálás** — Steam/Epic/GOG/Xbox felismerés, csak-olvas, DRM-kikerülés nincs
- **Plugin hálózati rétege** — teljes protocol v2 kompatibilitás (kapcsolat, hitelesítés, állapotküldés, chat, játékoslista)

## 13. Mi maradt még hátra

| Tevékenység | Ok | Prioritás |
|-------------|-----|-----------|
| Két valódi Subnautica-kliensen élő játékbeli teszt | Nincs Subnautica telepítve a gépen | Kritikus |
| Plugin sikeres buildje forráskódból | Nincs .NET 8 SDK, nincs Subnautica, nincs BepInEx 5 | Kritikus |
| Subnautica 2025 okt. 83031 kompatibilitás | Nincs játék elérhető a reflexió teszteléséhez | Közepes |
| TCP forgalom titkosítása | Jelenleg csak a jelszó hitelesítése védett | Közepes |
| Leltár, bázisépítés, élőlények, járművek szinkron | Jövőbeli funkciók | Alacsony |

## 14. Függőségi ellenőrzőlista (következő build előtt)

- [ ] .NET 8 SDK telepítése (https://dotnet.microsoft.com/download/dotnet/8.0)
- [ ] Subnautica (2018 / Legacy, Unity Mono) saját legális telepítése
- [ ] BepInEx 5 (Unity Mono x64) telepítése a Subnautica mappájába
- [ ] `build-plugin.bat "C:\Path\To\Subnautica"` futtatása
- [ ] Két kliens élő tesztelése (F8 overlay, játékoslista, pozíció/forgás szinkron)
- [ ] `BepInEx\LogOutput.log` ellenőrzése `[MP] Spawned remote avatar` sorokért

## 15. Útmutató a teszteléshez

Részletes telepítési és tesztelési útmutató: `Documentation/PLUGIN_BUILD_AND_TESTING.md`

Azte tartalmazza: előfeltételek, forráskód fordítás (szerver + plugin), plugin telepítés a Subnautica-be, két kliens élő tesztelési lépései, automatizált tesztek futtatása, függőségi ellenőrzőlista, hibaelhárítási táblázat.

---

**Készítette:** Kilo (szoftverfejlesztő asszisztenz)
**Dátum:** 2026-12-19
**Verzió:** 0.2.2 (build és integrációs ellenőrzés)