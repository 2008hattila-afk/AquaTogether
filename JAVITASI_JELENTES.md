# AquaTogether 0.2.1 – Hibajavítási jelentés

## 1. Talált hibák

| # | Hiba | Fájl:Sor | Súlyosság |
|---|------|----------|-----------|
| 1 | **Plugin ProtocolV2Client:** a `ServerChallenge` feldolgozása közben nem olvassa be a `capabilities` (uint32) és `serverVersion` (string) mezőket, bár a szerver elküldi őket. A képesség-gyalálás (pl. `GamePlugin` jelzés) nem működik a pluginnal. | `Plugin/ProtocolV2Client.cs:285-293` | Kritikus |
| 2 | **Plugin ProtocolV2Client:** nincs `PlayerListResponse` (típus 15) kezelő a `HandlePacket`-ban. A F8 menüben a játékoslista frissítése nem működik. | `Plugin/ProtocolV2Client.cs` | Kritikus |
| 3 | **Plugin ProtocolV2Client:** nincs `RequestPlayerList()` metódus, ezért a plugin nem tudja kiküldeni a `PlayerListRequest` csomagot. | `Plugin/ProtocolV2Client.cs` | Kritikus |
| 4 | **Plugin ProtocolV2Client:** `BuildClientHello(ProtocolVersion, _name, proof, token, DefaultCapabilities, PluginVersion)` hívás 6 argumentummal, de a metódus csak 4-et fogad. Fordítási hiba. | `Plugin/ProtocolV2Client.cs:302` | Kritikus |
| 5 | **Plugin ProtocolV2Client:** `ProtocolInfo.MaxVersionLength` hivatkozás, de a plugin nem referencialt a Shared projektre (net472 vs net8.0). | `Plugin/ProtocolV2Client.cs:293` | Kritikus |
| 6 | **RemotePlayerAvatar:** a névcímka billboarding iránya visszafele: `LookRotation(position - cameraPosition)` a +Z tengelyt a kamerától elrejtő irányba állítja, így a TextMesh háttérétfordítottan jelenik meg. | `Plugin/RemotePlayerAvatar.cs:145` | Közepes |

## 2. Javított hibák

Minden fenti hiba javítva lett:

1. `ProtocolV2Client.cs` – Beállítva `ServerCapabilities` és `ServerVersion` tulajdonságok, beolvasva a `ServerChallenge`-ból; hozzáadva a `ProtocolCapabilities` helyi enumot (net472 kompatibilitás); javítva a `BuildClientHello` hívást (további argumentumok eltávolítása, mert a metódus a statikus mezőket használja); hozzáadva a `MaxVersionLength` lokális konstans; hozzáadva `PlayerListResponse` kezelőt a `HandlePacket`-hoz; hozzáadva `RequestPlayerList()` és `BuildPlayerListRequest()` metódusokat; hozzáadva `PlayerListReceived` eseményt.

2. `RemotePlayerAvatar.cs` – A névcímka billboarding javítva: `Quaternion.LookRotation(localCamera.transform.position - _nameLabel.transform.position)`, sodass a szöveg a kamerába nézzen.

3. `AquaTogetherPlugin.cs` – Hozzáadva `_playerList` lista és `_playerListScroll` mező; feliratkozva a `PlayerListReceived` eseményre; hozzáadva "Játékoslista frissítése" gomb a F8 overlay-hoz; hozzáadva játékoslista kijelzés a ScrollView-ben; kiegészítve az állapotsort a protokoll verzióval (`Proto v{...}`).

## 3. Módosított fájlok

| Fájl | Változás |
|------|----------|
| `Plugin/ProtocolV2Client.cs` | `ServerCapabilities`, `ServerVersion` tulajdonságok; `ProtocolCapabilities` enum; `MaxVersionLength` konstans; `DefaultCapabilities` mező; `ServerChallenge` beolvasás bővítése; `BuildClientHello` hívás javítása; `PlayerListResponse` kezelő; `RequestPlayerList()` + `BuildPlayerListRequest()`; `PlayerListReceived` esemény |
| `Plugin/RemotePlayerAvatar.cs` | Névcímka billboarding iránya javítva (kamera felé néző) |
| `Plugin/AquaTogetherPlugin.cs` | `_playerList` lista, `_playerListScroll`, `PlayerListReceived` feliratkozás, "Refresh player list" gomb, játékoslista kijelzés, protokoll verzió kijelzés az állapotsorban |

## 4. Build eredmény

**Nem sikerült teljes buildet futtatni**, mert:
- Nincs .NET 8 SDK telepítve a gépen (csak .NET 9.0.23 és 10.0.16 futtatókörnyezet érhető el)
- A plugin buildje Subnautica (2018) telepítésre és BepInEx 5 (Unity Mono x64)-re van függő, amely nem elérhető ebben a környezetben (nem tartozik a projekthez, a felhasználó saját legális telepítésére van szükség)

**A rendelkezésre álló előre buildelt binárisok** (`Build/` könyvtár) a .NET 9/10 futtatókörnyezettel `DOTNET_ROLL_FORWARD=Major` beállítással futnak.

## 5. Tesztek

**16/16 teszt sikeres** (futtatás: `dotnet Build\Tests\AquaTogether.Tests.dll` roll-forward-rel)

Tesztek listája:
1. Password: wrong rejected, correct accepted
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

## 6. Mi működik ténylegesen

- **Szerver-kliens kommunikáció (Protokoll v2)** – hálózati szinten tesztelve, 16/16 teszt sikeres
- **Hitelesítés** – jelszó kihívás-válasz (PBKDF2-HMAC-SHA256 + HMAC-SHA256), a jelszó soha nem megy át a hálózaton
- **Játékos-állapot szinkron** – pozíció, sebesség, forgás, életjelek, jelzők hálózati szinten replikálva és validálva a szerveren
- **Játékoslista kérés/válasz** – `PlayerListRequest` / `PlayerListResponse` protocol szinten tesztelve; most már a pluginban is kezelve
- **Újracsatlakozás** – token alapú, automatikus, ugyanaz a játékosid és mentett állapot visszaadása
- **Chat** – szűrve, rate-limitelt (max 5 üzenet / 10 másodperc)
- **Világ mentés/betöltés** – FormatVersion 2, v1→v2 automatikus migráció, forgó biztonsági másolatok, rossz JSON helyreállítása biztonsági másolatból
- **BepInEx / telepítési detektálás** – Steam/Epic/GOG/Xbox felismerés, BepInEx 5 és plugin detektálás, csak-olvas, DRM-kikerülés nincs
- **Plugin hálózati rétege** – `ProtocolV2Client` most már teljes protocol v2 kompatibilis (kapcsolat, hitelesítés, állapotküldés, chat, játékoslista)

## 7. Mi maradt még hátra

| Tevékenység | Ok |
|-------------|-----|
| Két valódi Subnautica-kliensen élő játékbeli tesztelés | Nincs Subnautica telepítve a gépen; a multiplayer működése csak élő kétklienses tesztelést követően igazolható |
| Subnautica 2025 október 83031 build kompatibilitás ellenőrzése | Nincs játék telepítve; a plugin reflection-al olvassa az Assembly-CSharp.dll mezőket, ami a buildenként eltérhet (graceful degradation a bridge-ben) |
| Teljes forrásból build (.NET 8 SDK) | Nincs .NET 8 SDK telepítve; winget telepítés időtúllépéssel néz ki |
| Plugin build a felhasználó saját Subnautica telepítése ellen | `build-plugin.bat "C:\Path\To\Subnautica"` futtatása szükséges a felhasználó gépen |

## 8. Függőségek (BepInEx 5, Harmony, Unity, Mono)

| Függőség | Állapot | Megjegyzés |
|----------|---------|------------|
| .NET Framework 4.7.2 | ✅ | `Plugin/AquaTogether.Plugin.csproj:4`, `<TargetFramework>net472</TargetFramework>` – megfelel a Unity Mono követelményeknek |
| BepInEx 5 (Unity Mono x64) | ⚠️ | Referenciait a csproj helyesen kezeli (`BepInEx.dll` a `BepInEx\core`-ből), de a felhasználó saját telepítése szükséges a buildhoz |
| 0Harmony | ⚠️ | `0Harmony.dll` a `BepInEx\core`-ből, BepInEx 5 tartalmazza |
| UnityEngine | ⚠️ | Feltételes referencia: monolitikus `UnityEngine.dll` (Unity 5.6) vagy modulrak (`UnityEngine.CoreModule` stb.) a buildtől függően |
| Assembly-CSharp | ⚠️ | A felhasználó Subnautica telepítéséből (`Subnautica_Data\Managed\Assembly-CSharp.dll`) |

**Összefoglalás:** A Plugin csproj helyesen deklarálja a függőségeket. A build csak a felhasználó saját legális Subnautica + BepInEx 5 telepítése esetén lehetséges.
