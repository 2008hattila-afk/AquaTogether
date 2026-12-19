# Játékintegráció – Subnautica (2018 / Unity Mono)

> **Őszinte állapotjelentés (0.2.0):** Elkészült az első **BepInEx 5 + Harmony plugin prototípus** (`Plugin/AquaTogether.Plugin.csproj`).
> A két valódi Subnautica-kliensen való élő tesztelés azonban **még nem történt meg**, mivel a fejlesztői csomag nem tartalmaz
> és nem használ jogosulatlan játékfájlokat.

## Technikai alapok (Subnautica 2018 / Legacy)
- **Motor:** Unity **Mono** (64 bites, nem IL2CPP). A telepítésfelismerő ellenőrzi a `Subnautica.exe` és `Subnautica_Data\Managed\Assembly-CSharp.dll` fájlokat.
- **Mod-keretrendszer:** **BepInEx 5.4.x (Unity Mono x64)** + a csomagolt **Harmony (`0Harmony.dll`)**.
- **Cél keretrendszer:** **`.NET Framework 4.7.2` (`net472`)**.
- **Unity DLL-kompatibilitás:** A `Plugin/AquaTogether.Plugin.csproj` feltételesen (`Condition="Exists(...)"`) kezeli a régebbi monolitikus `UnityEngine.dll` és az újabb moduláris `UnityEngine.*Module.dll` szerelvényeket is.

## Szükséges függőségek (a felhasználó saját telepítéséből!)
A csomag **semmilyen Subnautica- vagy BepInEx-binárist nem tartalmaz**. A plugin fordításához szükségesek:
1. Saját, legális Subnautica (2018 / Legacy) PC-telepítés (`Subnautica_Data\Managed\Assembly-CSharp.dll`, `UnityEngine*.dll`).
2. A játék mappájába telepített **BepInEx 5 (Unity Mono x64)** (`BepInEx\core\BepInEx.dll`, `BepInEx\core\0Harmony.dll`).
3. **.NET 8 SDK** a fordításhoz (`build-plugin.bat`).

## Mit tartalmaz a 0.2.0 plugin prototípus (`Plugin/`)?
| Fájl | Feladat |
|---|---|
| `AquaTogetherPlugin.cs` | BepInEx 5 `[BepInPlugin]` belépési pont, Harmony inicializálás, főszál-pumpa, **F8 játékon belüli overlay** (HU/EN: IP, port, név, jelszó, csatlakozás, játékosszám, chat, hibajelzés). |
| `ProtocolV2Client.cs` | Nulla külső NuGet-függőségű, `net472` kompatibilis TCP kliens. Pontosan ugyanazt a **Protokoll v2** bináris formátumot beszéli, mint a `Server` és `Launcher`. |
| `RemotePlayerAvatar.cs` | Másik játékos 3D megjelenítése tisztán Unity primitívekből (búvárruha-kapszula, sisak, cián vizor, oxigénpalack, uszonyok, **colliderek eltávolítva**), lebegő névcímkével + távolsággal, **sebesség alapú dead-reckoning + exponenciális `Lerp`/`Slerp` interpolációval**. |
| `SubnauticaBridge.cs` | Reflection-biztonságos adapter a helyi játékos adatainak olvasásához (`Player.main`, `transform`, `Camera.main`, `liveMixin.health`, `oxygenMgr.GetOxygenAvailable()`, `Survival.food/water`, `IsUnderwater()`, `IsInside()`, `GetVehicle()`). Ha egy adott patch-ben egy tag eltér, nem omlik össze, csak naplózza. |
| `PluginConfig.cs` | BepInEx konfiguráció (`BepInEx\config\com.aquatogether.plugin.cfg`): szerver IP, port, név, jelszó, küldési frekvencia (`SendRateHz`), interpoláció, gyorsbillentyű (`F8`), nyelv (`hu`/`en`). |

## Fontos őszinte korlát
- Mivel a `SubnauticaBridge` reflexiót használ és nem egy adott build privát tagjaira van rögzítve, az adott Subnautica-verzió pontos `Assembly-CSharp.dll` API-inak viselkedését **élő játékban kell ellenőrizni**.
- **Amíg két valódi Subnautica-kliensen nem fut le a teszt**, a játékbeli multiplayer működését nem tekintjük késznek.

## Következő lépések a valódi co-op felé
1. Plugin fordítása a saját telepítésed ellen: `build-plugin.bat "C:\Utvonal\A\Subnauticahoz"`.
2. Élő teszt két Subnautica-kliensen (ellenőrizni: `LogOutput.log`, `SubnauticaBridge resolved Player type`, távoli búvár-avatár pozíció/forgás szinkron).
3. Leltár/tárolók és nyersanyag-csomópontok szinkronja.
4. Bázisépítés szinkronja.
5. Élőlények és járművek (Seamoth, Prawn Suit, Cyclops) autoritás-modelljének megvalósítása.
