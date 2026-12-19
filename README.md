# AquaTogether 1.0.0

Független, eredeti hálózati architektúrára épülő **kooperatív multiplayer projekt az eredeti Subnautica (2018 / Legacy, Unity Mono) PC-verzióhoz**.
Nem használ és nem tartalmaz Nitroxot, nem másol belőle kódot, nem kerüli meg a DRM-et vagy a licencellenőrzést, és **nem tartalmaz jogosulatlan Subnautica-játékfájlokat**.

## 📥 Letöltés (Windows 11)

A végleges, használható Windows kiadás a GitHub Releases oldalon érhető el:

**[GitHub Releases – AquaTogether v1.0.0](https://github.com/2008hattila-afk/AquaTogether/releases)**

Csatolt fájl: `AquaTogether-1.0.0-Windows.zip` (teljes használható kiadás: Launcher, Szerver, Tesztkliens, Tesztek, konfiguráció és telepítési útmutató).

## ⚠ Őszinte állapotjelentés (v1.0.0)

> - **Ami elkészült, Windows 11-en lefordítva és tesztelve van:** a **Protokoll v2** alapú szerver, kliens, hálózati réteg, szerver admin rendszer (`/login`, `/kick`, `/ban`, `/save`, `/status`, `/list`, `/stop`, `/settime`), bővített protokoll típusok (jármű, bázisobjektum, leltár, tároló, élőlény, világobjektum, életjelek, újraélesztés), telepítésfelismerő, a **WPF Launcher** (`Release\Launcher\AquaTogether.exe`) és automatizált tesztek.
> - **Ami prototípus:** a **Subnautica (2018) BepInEx 5 + Harmony plugin** (`Plugin/AquaTogether.Plugin.csproj`) – tartalmazza a pozíció/sebesség/forgás szinkront, az interpolált 3D búvár-avatárt és az F8 játékon belüli ablakot.
> - **Ami MÉG NEM történt meg:** **két valódi Subnautica-kliensen történő élő játékbeli tesztelés.** A plugin lefordításához és kipróbálásához a saját, legális Subnautica (2018) telepítésed + BepInEx 5 kell (`build-plugin.bat`). Amíg ez nem történik meg, a játékbeli multiplayer **nem tekinthető késznek**.

## Funkciók valós állapota (1.0.0)

| Terület | Állapot | Megjegyzés |
|---------|---------|------------|
| Dedikált szerver (TCP, Protokoll v2) | ✅ kész, tesztelt | 2–8 játékos, jelszó, admin parancsok |
| Szerver admin parancsok | ✅ kész, tesztelt | `/login`, `/kick`, `/ban`, `/save`, `/status`, `/list`, `/stop`, `/settime` |
| Hitelesítés | ✅ kész, tesztelt | Kihívás–válasz (PBKDF2-HMAC-SHA256). **A forgalom nem titkosított.** |
| Játékoslista szinkron | ✅ kész, tesztelt | Igény szerinti, leválasztás propagációval |
| Chat | ✅ kész, tesztelt | Szűrt, rate-limitelt |
| Újracsatlakozás | ✅ kész, tesztelt | Token alapú |
| Windows 11 WPF Launcher (HU/EN) | ✅ kész | `Release\Launcher\AquaTogether.exe` |
| Bővített protokoll (jármű, bázis, leltár, tároló, élőlény, világobjektum, életjelek, újraélesztés) | ✅ hálózati szinten kész | Játékoldali integráció hiányzik |
| Subnautica BepInEx 5 plugin | ◐ prototípus | Saját telepítés ellen fordítható |
| Két valódi Subnautica kliens közötti játékbeli teszt | ❌ **Még nem történt meg** | Élő 2-kliennes teszt szükséges |

## Projektstruktúra

```
Launcher/         Windows 11 WPF indító (net8.0-windows, HU/EN)
Server/           Dedikált TCP szerver (net8.0)
Client/           Játékmotor-független kliens (net8.0)
Network/          Keretezett TCP kapcsolat (net8.0)
Shared/           Protokoll v2, PlayerState (net8.0)
GameIntegration/  Telepítés- és BepInEx/plugin-felismerő (net8.0)
Plugin/           Subnautica (2018) BepInEx 5 + Harmony prototípus (net472)
TestClient/       Konzolos tesztkliens (net8.0)
Tests/            Automatizált tesztek (net8.0)
Documentation/    Architektúra, Protokoll v2, Játékintegráció, Hibaelhárítás
Release/          Önmagában futó Windows kiadás (Launcher self-contained)
```

## Gyors kipróbálás (Windows 11)

### Előre fordított kiadással (ajánlott)

1. Töltsd le az `AquaTogether-1.0.0-Windows.zip` fájlt a [GitHub Releases](https://github.com/2008hattila-afk/AquaTogether/releases) oldalaról.
2. Csomagold ki egy írható mappába, pl. `C:\AquaTogether` (ne a `Program Files`-ba).
3. Indítsd el a Launchert:
   ```
   Release\Launcher\AquaTogether.exe
   ```

### Konzolos használat

- Szerver: `run-server.bat --jelszo titok --max 4 --port 11000`
- Két tesztkliens (két ablakban):
  `run-testclient.bat 127.0.0.1 11000 Alice titok`
  `run-testclient.bat 127.0.0.1 11000 Bob titok`
- Automatizált tesztek: `run-tests.bat`

## Forráskódból való fordítás

```bat
build-all.bat
build-plugin.bat "C:\Utvonal\A\Sajat\Subnauticahoz"
```

A `AquaTogether.sln` minden projektje Windows 11-en, .NET 8.0.428 SDK-val lefordítva.

Részletes magyar telepítési útmutató: [INSTALL_HU.md](INSTALL_HU.md).
Subnautica plugin fordítása: [Documentation/PLUGIN_BUILD_AND_TESTING.md](Documentation/PLUGIN_BUILD_AND_TESTING.md).
Hibaelhárítás: [Documentation/TROUBLESHOOTING_HU.md](Documentation/TROUBLESHOOTING_HU.md).

## Licenc / jogi megjegyzés

A Subnautica az Unknown Worlds Entertainment védjegye; az AquaTogether nem hivatalos és nem tartalmaz játékfájlokat. Saját, legálisan megvásárolt Subnautica példány szükséges a plugin használatához.
