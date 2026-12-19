# Changelog

## 0.2.0 – Teljes projektjavítás, Protokoll v2, WPF Launcher és Subnautica plugin prototípus

### Javítások
- **Kritikus fordítási hiba javítva:** eltávolítva a duplikált `<Compile Include="Logic\*.cs" />` bejegyzés a `Launcher/AquaTogether.Launcher.csproj` fájlból (`NETSDK1022`).
- **WPF Launcher (`net8.0-windows`):**
  - Teljes sötét óceán `ControlTemplate` a `ComboBox` és `ComboBoxItem` vezérlőkhöz (javítva az olvashatóság Windows 11-en).
  - Minden beégetett angol hibaüzenet és állapotnév lokalizálva (`err.world`, `err.host`, `status.*`).
  - Javítva a szerverfutási port kijelzése (`ServerProcessManager.RunningPort`).
  - Javítva a kilépéskori erőforrás-felszabadítás (`_uiTimer.Stop()`, `_client.Dispose()`).
  - Race-free `Connection.Send` és valódi queue-ürítéses `CloseGracefullyAsync`.
  - `WorldStore.Save` azonos milliszekundumos backup-ütközés javítva (`overwrite: true`).
  - `GameServer.AllocateNextId()` megakadályozza a 65535-ös ID-átfordulási ütközéseket.
  - `GameServer.Stop()` szálbiztos, idempotens és megfelelően felszabadítja a `CancellationTokenSource`-t.
  - `GameServer.HandleState()` sebesség-túllépésnél kinullázza a `Velocity`-t is.
  - `AquaClient.ReconnectLoop()` helyesen visszaállítja a `Reconnecting` státuszt sikertelen kísérlet után.
  - `AquaClient` megakadályozza a dupla `Disconnected` eseményt szerveroldali bontásnál.
  - IPv4-re leképezett IPv6 címek (`::ffff:127.0.0.1`) tisztítva a naplóban.
  - Eltávolítva a kihasználatlan `InRange`, `toForget` és felesleges `using` sorok.

### Új funkciók
- **Protokoll v2:**
  - `ProtocolInfo.Version = 2`, `ProtocolCapabilities` bitmaszk és kliens/szerver verziócsere a kézfogásnál.
  - `PlayerState.Velocity` (`Vector3`) sima interpolációhoz és dead-reckoninghoz.
  - Bővített `PlayerFlags`: `InBase`, `UsingTool`.
  - `PacketType.PlayerListRequest` / `PlayerListResponse` (on-demand játékoslista szinkron).
  - Újracsatlakozáskor `ServerWelcome` visszaküldi az utolsó mentett játékosállapotot (`hasSavedState`).
  - `WorldStore FormatVersion = 2` (automatikus v1 → v2 betöltési kompatibilitás).
- **WPF Launcher:**
  - Állapotjelző pontok (zöld / sárga / szürke) a szerverhez és klienshez.
  - Beágyazott hibasávok a szerver- és csatlakozási oldalakon.
  - Élő kapcsolati napló (`TxtJoinLog`) + ping/világidő/protokoll metaadatok.
  - BepInEx 5 és `AquaTogether.Plugin.dll` érzékelés és másolás gomb a JÁTÉK oldalon.
  - Külön megjegyzett `LastPort` a csatlakozási képernyőhöz.
- **Szerver:** új `status` konzolparancs és v0.2.0 / Protokoll v2 indítási banner.
- **Subnautica (2018) plugin prototípus (`Plugin/`):**
  - `AquaTogether.Plugin.csproj` (`net472`, BepInEx 5 + Harmony, feltételes Unity modul-hivatkozások).
  - `ProtocolV2Client` (nulla külső NuGet-függőség, Unity főszál-biztonságos üzenetsor).
  - `RemotePlayerAvatar` (3D primitív búvár-avatár, colliderek nélkül, névcímke + távolság, simított pozíció/forgás).
  - `SubnauticaBridge` (reflection-biztonságos játékosállapot-olvasó).
  - `AquaTogetherPlugin` (F8 játékon belüli HU/EN overlay, chat, csatlakozás/bontás).
  - `build-plugin.bat` a felhasználó saját legális Subnautica telepítése ellen.
- **Tesztek:** 13 → 16 automatizált teszt (sebesség/forgás szinkron, `PlayerListRequest`, tiszta kilépés, v1→v2 migráció, v2 kézfogás, mentett állapot újracsatlakozáskor, BepInEx/plugin detektálás).

### Ismert korlátok
- A **két valódi Subnautica-kliensen** történő élő játékbeli tesztelés még nem történt meg.
- A TCP forgalom nincs titkosítva (csak a jelszó hitelesítése kihívás–válasz alapú).
- Leltár, bázisépítés, élőlények, járművek és nyersanyag-szinkron későbbi verziókban készül.

## 0.1.0 – első működő verzió (hálózati réteg + indító, játékintegráció nélkül)
- Alap `Shared`, `Network`, `Server`, `Client`, `GameIntegration`, `Launcher` forrás és 13 teszt.
