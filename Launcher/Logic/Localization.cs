using AquaTogether.GameIntegration;

namespace AquaTogether.Launcher.Logic;

/// <summary>Hungarian / English UI strings. Missing keys fall back to the key itself so gaps are visible, never crash.</summary>
public static class Loc
{
    public static UiLanguage Lang { get; set; } = UiLanguage.Hungarian;

    public static string T(string key)
        => Table.TryGetValue(key, out var v) ? (Lang == UiLanguage.Hungarian ? v.Hu : v.En) : key;

    public static string T(string key, params object[] args) => string.Format(T(key), args);

    private static readonly Dictionary<string, (string Hu, string En)> Table = new()
    {
        ["nav.play"] = ("JÁTÉK", "PLAY"),
        ["nav.create"] = ("SZERVER LÉTREHOZÁSA", "CREATE SERVER"),
        ["nav.join"] = ("CSATLAKOZÁS", "JOIN SERVER"),
        ["nav.list"] = ("SZERVERLISTA", "SERVER LIST"),
        ["nav.settings"] = ("BEÁLLÍTÁSOK", "SETTINGS"),
        ["nav.about"] = ("NÉVJEGY", "ABOUT"),
        ["nav.exit"] = ("KILÉPÉS", "EXIT"),

        ["loading"] = ("Telepítések keresése…", "Scanning installations…"),
        ["tagline"] = ("Kooperatív Subnautica – v0.2.0 / protokoll v2", "Cooperative Subnautica – v0.2.0 / protocol v2"),

        ["play.title"] = ("Játék", "Play"),
        ["play.installs"] = ("Talált Subnautica telepítések", "Detected Subnautica installations"),
        ["play.rescan"] = ("Újrakeresés", "Rescan"),
        ["play.browse"] = ("Tallózás…", "Browse…"),
        ["play.installplugin"] = ("Plugin telepítése (BepInEx)", "Install plugin (BepInEx)"),
        ["play.plugin.copied"] = ("Az AquaTogether.Plugin.dll átmásolva ide: {0}\nA játékban az F8 billentyűvel nyitható meg a multiplayer ablak.",
                                  "AquaTogether.Plugin.dll copied to: {0}\nPress F8 in-game to open the multiplayer overlay."),
        ["play.plugin.nobep"] = ("A kiválasztott mappában nincs telepítve a BepInEx 5 (BepInEx\\core hiányzik). Telepítsd először a BepInEx 5 (Unity Mono x64) keretrendszert, majd próbáld újra.",
                                 "BepInEx 5 is not installed in the selected folder (BepInEx\\core missing). Install BepInEx 5 (Unity Mono x64) first and try again."),
        ["play.plugin.nobuild"] = ("Nem található lefordított AquaTogether.Plugin.dll a Build\\Plugin mappában. Fordítsd le a saját Subnautica példányod ellen a build-plugin.bat segítségével.",
                                   "Compiled AquaTogether.Plugin.dll not found in Build\\Plugin. Build it against your own Subnautica install using build-plugin.bat."),
        ["play.none"] = ("Nem található Subnautica telepítés. Használd a Tallózás gombot, és válaszd ki a Subnautica.exe fájlt.",
                         "No Subnautica installation found. Use Browse and pick Subnautica.exe."),
        ["play.compat.ok"] = ("✔ A fájlszerkezet kompatibilis (a build élő tesztelése szükséges).", "✔ File structure is compatible (live build verification required)."),
        ["play.compat.bad"] = ("✗ Ez a telepítés nem támogatott – részletek lent.", "✗ This installation is not supported – see details below."),
        ["play.integration"] = ("A 0.2.0 tartalmazza az első BepInEx 5 + Harmony plugin prototípust (pozíció/forgás szinkron, interpolált távoli búvár-avatár, F8 overlay), DE két valódi Subnautica-kliensen még NEM lett tesztelve. A szerver/kliens réteg önállóan is tesztelhető (Szerver létrehozása / Csatlakozás).",
                                "v0.2.0 includes the first BepInEx 5 + Harmony plugin prototype (position/rotation sync, interpolated remote diver avatar, F8 overlay), BUT it has NOT yet been verified on two live Subnautica clients. The server/client layer can also be tested standalone (Create Server / Join Server)."),
        ["play.btn"] = ("Telepítés ellenőrzése", "Check installation"),
        ["play.selected"] = ("Kiválasztott telepítés ellenőrizve.", "Selected installation checked."),
        ["play.supported"] = ("Támogatott: eredeti Subnautica (2018), Unity/Mono, Steam / Epic / GOG / önálló mappa. Nem támogatott: Below Zero, IL2CPP buildek, sérült vagy hiányos telepítés.",
                              "Supported: original Subnautica (2018), Unity/Mono, Steam / Epic / GOG / standalone folder. Unsupported: Below Zero, IL2CPP builds, damaged/incomplete installs."),

        ["srv.title"] = ("Szerver létrehozása", "Create server"),
        ["srv.name"] = ("Szerver neve", "Server name"),
        ["srv.world"] = ("Világ neve (új világ = új név)", "World name (new world = new name)"),
        ["srv.password"] = ("Jelszó (üres = nincs)", "Password (empty = none)"),
        ["srv.max"] = ("Max. játékosszám", "Max players"),
        ["srv.port"] = ("Port", "Port"),
        ["srv.start"] = ("Szerver indítása", "Start server"),
        ["srv.stop"] = ("Szerver leállítása", "Stop server"),
        ["srv.save"] = ("Világ mentése", "Save world"),
        ["srv.running"] = ("A szerver fut a {0}. porton.", "Server running on port {0}."),
        ["srv.stopped"] = ("A szerver nem fut.", "Server is not running."),
        ["srv.notfound"] = ("A szerver programfájlja nem található: {0}", "Server executable not found: {0}"),
        ["srv.needdotnet"] = ("Nem sikerült elindítani a szervert. Telepítve van a .NET 8 Runtime? ({0})", "Could not start the server. Is the .NET 8 Runtime installed? ({0})"),
        ["srv.help"] = ("A barátodnak a PUBLIKUS IP-címedet és a portot kell megadnia; a routeren TCP porttovábbítás kell (vagy használj VPN-t, pl. ZeroTier/Tailscale).",
                        "Your friend needs your PUBLIC IP and the port; your router needs a TCP port forward (or use a VPN such as ZeroTier/Tailscale)."),

        ["join.title"] = ("Csatlakozás szerverhez", "Join server"),
        ["join.host"] = ("IP-cím / gépnév", "IP address / host name"),
        ["join.port"] = ("Port", "Port"),
        ["join.name"] = ("Játékosnév (2–24 karakter)", "Player name (2–24 chars)"),
        ["join.password"] = ("Jelszó", "Password"),
        ["join.connect"] = ("Csatlakozás", "Connect"),
        ["join.disconnect"] = ("Lecsatlakozás", "Disconnect"),
        ["join.status"] = ("Állapot: {0}", "Status: {0}"),
        ["join.players"] = ("Játékosok", "Players"),
        ["join.chat"] = ("Chat (Enter = küldés)", "Chat (Enter = send)"),
        ["join.log"] = ("Kapcsolati napló", "Connection log"),
        ["join.meta"] = ("Ping: {0} ms  •  Világidő: {1:F0} mp  •  Protokoll v{2}", "Ping: {0} ms  •  World time: {1:F0} s  •  Protocol v{2}"),
        ["join.ok"] = ("Sikeres csatlakozás a(z) „{0}” szerverhez.", "Connected to “{0}”."),
        ["join.fail"] = ("Sikertelen: {0}", "Failed: {0}"),
        ["join.addfav"] = ("Mentés a listába", "Save to list"),
        ["status.Disconnected"] = ("Lecsatlakozva", "Disconnected"),
        ["status.Connecting"] = ("Csatlakozás…", "Connecting…"),
        ["status.Authenticating"] = ("Hitelesítés…", "Authenticating…"),
        ["status.Connected"] = ("Csatlakozva", "Connected"),
        ["status.Reconnecting"] = ("Újracsatlakozás…", "Reconnecting…"),

        ["list.title"] = ("Szerverlista", "Server list"),
        ["list.note"] = ("Nincs központi szerverlista: ez a TE mentett szervereid listája. Adj hozzá barátokat a Csatlakozás oldalon.",
                         "There is no central master server: this is YOUR saved servers list. Add friends on the Join page."),
        ["list.use"] = ("Kiválasztás csatlakozáshoz", "Use for joining"),
        ["list.remove"] = ("Törlés", "Remove"),

        ["set.title"] = ("Beállítások", "Settings"),
        ["set.language"] = ("Nyelv", "Language"),
        ["set.gamedir"] = ("Subnautica mappa", "Subnautica folder"),
        ["set.graphics"] = ("Indító: animációk bekapcsolva", "Launcher: animations enabled"),
        ["set.network"] = ("Hálózat", "Network"),
        ["set.defport"] = ("Alapértelmezett port", "Default port"),
        ["set.autoreconnect"] = ("Automatikus újracsatlakozás", "Automatic reconnect"),
        ["set.audio"] = ("Hang: az indítónak jelenleg nincs hangja, a játékbeli hangszinkron nem része ennek a verziónak.",
                         "Audio: the launcher has no sounds yet; in-game audio sync is not part of this version."),
        ["set.trouble"] = ("Hibaelhárítás", "Troubleshooting"),
        ["set.openlogs"] = ("Naplómappa megnyitása", "Open logs folder"),
        ["set.diag"] = ("Diagnosztika mentése", "Save diagnostics"),
        ["set.logs"] = ("Napló", "Log"),
        ["set.refresh"] = ("Frissítés", "Refresh"),
        ["set.save"] = ("Mentés", "Save"),
        ["set.saved"] = ("Beállítások elmentve.", "Settings saved."),
        ["set.diagsaved"] = ("Diagnosztika elmentve: {0}", "Diagnostics saved: {0}"),

        ["about.title"] = ("Névjegy", "About"),
        ["about.text"] = ("AquaTogether {0} – független, eredeti hálózati architektúra. Nem használ és nem tartalmaz Nitroxot. Nem kerüli meg a DRM-et vagy a licencellenőrzést. A Subnautica az Unknown Worlds Entertainment védjegye; ez a projekt nem hivatalos.",
                          "AquaTogether {0} – independent, original networking architecture. Does not use or contain Nitrox. Does not bypass DRM or licensing. Subnautica is a trademark of Unknown Worlds Entertainment; this project is unofficial."),
        ["about.features"] = ("Funkciók valós állapota", "Actual feature status"),
        ["state.Implemented"] = ("KÉSZ", "DONE"),
        ["state.Partial"] = ("RÉSZLEGES", "PARTIAL"),
        ["state.Planned"] = ("TERVEZETT", "PLANNED"),

        ["err.title"] = ("Hiba", "Error"),
        ["err.unhandled"] = ("Váratlan hiba történt. A részletek elmentve: {0}", "An unexpected error occurred. Details saved to: {0}"),
        ["err.port"] = ("Érvénytelen port (1–65535).", "Invalid port (1–65535)."),
        ["err.world"] = ("Érvénytelen világnév (nem lehet üres és nem tartalmazhat tiltott fájlnév-karaktereket).", "Invalid world name (cannot be empty or contain invalid filename characters)."),
        ["err.host"] = ("Add meg a szerver IP-címét vagy gépnevét.", "Enter the server IP address or host name."),
        ["err.name"] = ("Érvénytelen játékosnév: 2–24 karakter, betű/szám/szóköz/_/-.", "Invalid player name: 2–24 chars, letters/digits/space/_/-."),
        ["reject.WrongPassword"] = ("Hibás jelszó.", "Wrong password."),
        ["reject.ServerFull"] = ("A szerver tele van.", "The server is full."),
        ["reject.NameInUse"] = ("Ez a név már használatban van.", "That name is already in use."),
        ["reject.NameReserved"] = ("Ez a név egy másik játékosé ebben a világban (más gépről / token nélkül nem használható).", "That name belongs to another player of this world (not usable from another machine / without token)."),
        ["reject.InvalidName"] = ("Érvénytelen játékosnév.", "Invalid player name."),
        ["reject.ProtocolMismatch"] = ("Eltérő protokollverzió – a szerver és a kliens különböző AquaTogether verziót használ.", "Protocol version mismatch – server and client run different AquaTogether versions."),
        ["reject.TooManyAttempts"] = ("Túl sok sikertelen próbálkozás, várj 30 másodpercet.", "Too many failed attempts, wait 30 seconds."),
    };

    public static string Reject(AquaTogether.Shared.RejectReason? r, string fallback)
        => r != null && Table.ContainsKey("reject." + r) ? T("reject." + r) : fallback;
}
