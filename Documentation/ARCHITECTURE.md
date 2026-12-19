# Architektúra (AquaTogether 0.2.0)

```text
 Subnautica (2018, Unity/Mono)
   └── BepInEx 5 + Harmony ──► AquaTogether.Plugin (net472)
                                  ├── ProtocolV2Client (TCP, főszál-sor)
                                  ├── SubnauticaBridge (reflection-biztonságos adapter)
                                  └── RemotePlayerAvatar (interpolált 3D búvár-avatár + névcímke)
                                         │
                                  TCP / Protokoll v2
                                         ▼
                              AquaTogether.Server (net8.0)
                                  ├── GameServer (autoritatív állapot, tick, validáció)
                                  ├── WorldStore (FormatVersion 2, v1 kompatibilis, rotáló backup)
                                  └── Logger (napi napló + crash-riport)

 Launcher (WPF, net8.0-windows) ──► Client + GameIntegration + Shared, gyermekfolyamatként indítja a Servert
```

| Projekt | Cél keretrendszer | Felelősség | Függőség |
|---|---|---|---|
| `Shared` | `net8.0` | Protokoll v2, `PacketReader/Writer`, `Messages`, `Auth`, `NameRules`, `ProtocolCapabilities` | – |
| `Network` | `net8.0` | `Connection`: 4 bájtos hosszprefix, max. 16 KiB, korlátos küldősor (512), bájt/csomag számlálók, graceful flush | `Shared` |
| `Server` | `net8.0` | `GameServer`, `WorldStore` (v1→v2 migráció), `Logger`, `ServerConfig`, CLI parancsok (`status`, `list`, `save`, `kick`, `time`, `stop`) | `Shared`, `Network` |
| `Client` | `net8.0` | `AquaClient`: kézfogás, képesség-egyeztetés, újracsatlakozás, `PlayerListRequest`, `GetPlayersSnapshot()` | `Shared`, `Network` |
| `GameIntegration` | `net8.0` | `InstallationDetector` (Steam/Epic/GOG/Xbox/kézi + BepInEx/plugin verzióérzékelés), `FeatureCatalog` | – |
| `Launcher` | `net8.0-windows` (WPF) | Modern sötét óceán UI, HU/EN, szervervezérlés, csatlakozás, státuszjelzők, hibasávok, naplók, plugin telepítőgomb | `Shared`, `Client`, `GameIntegration` |
| `Plugin` | `net472` | BepInEx 5 + Harmony prototípus a Subnautica (2018) saját telepítése ellen (F8 overlay, `RemotePlayerAvatar`, `SubnauticaBridge`, `ProtocolV2Client`) | Felhasználó saját `BepInEx`, `0Harmony`, `Assembly-CSharp`, `UnityEngine*` DLL-jei |
| `TestClient` | `net8.0` | Konzolos bot (körpályán úszik pozíció + sebesség küldéssel) | `Client` |
| `Tests` | `net8.0` | 16 automatizált hálózati, validációs, újracsatlakozási, migrációs és detektálási teszt | `Server`, `Client`, `GameIntegration` |

## Biztonsági és stabilitási tulajdonságok
- Hosszprefix ellenőrzés allokáció előtt; minden mező határellenőrzött; `NaN`/`∞` azonnal elutasítva.
- Hibás csomag csak a küldő kapcsolatot bontja, a szervert és a többi játékost nem érinti.
- Hitelesítés előtt csak `ClientHello` fogadható; 10 mp handshake-timeout; 5 hibás jelszó → 30 mp IP-tiltás.
- Új `AllocateNextId()` gondoskodik róla, hogy 65535 átforduláskor ne történjen ID-ütközés.
- `Connection.CloseGracefullyAsync()` a valódi küldési feladat befejeződését várja meg (`Task.WhenAny`).
- IPv4-re leképezett IPv6 címek (`::ffff:127.0.0.1`) tisztán `127.0.0.1`-ként jelennek meg a naplóban.
- Mentés: ideiglenes fájl + atomikus csere, rotáló backup (`overwrite: true`, nincs azonos milliszekundumos ütközés).

## Ismert korlátok (0.2.0)
- **Nincs titkosítás** a TCP-kapcsolatban (a jelszó PBKDF2+HMAC kihívás–válasz alapon védett, de a játékforgalom nem).
- Egyelőre csak TCP (nincs UDP).
- A plugin **prototípus**: pozíció, sebesség, forgás, alapvető életjelek, távoli búvár-avatár és chat. Leltár, bázisépítés, élőlények, járművek, nyersanyagok a későbbi verziók feladatai.
- A két valódi Subnautica (2018) kliensen való élő tesztelés a felhasználó saját legális telepítésén még elvégzendő.
