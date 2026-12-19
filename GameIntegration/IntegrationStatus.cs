namespace AquaTogether.GameIntegration;

public enum FeatureState { Implemented, Partial, Planned }

public sealed record Feature(string Id, FeatureState State, string Hu, string En, string NoteHu, string NoteEn);

/// <summary>Honest, single-source-of-truth list of what exists. Used by the launcher's About page and the docs.</summary>
public static class FeatureCatalog
{
    public static readonly IReadOnlyList<Feature> All = new List<Feature>
    {
        new("net.server",    FeatureState.Implemented, "Dedikált szerver (TCP, autoritatív játékos-állapot)", "Dedicated server (TCP, authoritative player state)",
            "Automatizált tesztekkel ellenőrizve, játék nélkül.", "Verified by automated tests, without the game."),
        new("net.auth",      FeatureState.Implemented, "Jelszavas szerver, kihívás-válasz hitelesítés", "Password-protected server, challenge-response auth",
            "A jelszó nem megy át a hálózaton, de a forgalom NEM titkosított.", "Password is never sent, but traffic is NOT encrypted."),
        new("net.reconnect", FeatureState.Implemented, "Újracsatlakozás (token alapú, automatikus)", "Reconnection (token based, automatic)",
            "Ugyanaz a játékos ugyanazt a helyet és állapotot kapja vissza.", "Same player gets the same slot and state back."),
        new("net.validate",  FeatureState.Implemented, "Csomag- és állapotvalidáció, sebességellenőrzés", "Packet & state validation, speed plausibility check",
            "Hibás csomag nem omlasztja össze a szervert.", "Malformed packets cannot crash the server."),
        new("player.state",  FeatureState.Partial,     "Játékos pozíció/sebesség/forgás/életerő/oxigén/étel/víz szinkron", "Player position/velocity/rotation/health/oxygen/food/water sync",
            "Protokoll v2 szinten kész és tesztelt; a játékbeli szinkron a BepInEx plugin prototípusban található (élő tesztelés szükséges).", "Done and tested at Protocol v2 level; in-game sync lives in the BepInEx plugin prototype (live testing required)."),
        new("player.death",  FeatureState.Partial,     "Halál / újraéledés", "Death / respawn",
            "Csak a 'halott' jelző replikálódik; a játékbeli újraéledés nincs bekötve.", "Only the 'dead' flag is replicated; in-game respawn is not wired."),
        new("world.time",    FeatureState.Partial,     "Nappal/éjszaka óra", "Day/night clock",
            "A szerver órája fut és szinkronizálódik; a játék idejét nem állítja.", "The server clock runs and is synced; it does not set the game's time."),
        new("world.save",    FeatureState.Partial,     "Világ mentés/betöltés + biztonsági másolatok", "World save/load + backups",
            "FormatVersion 2 (v1 kompatibilis); játékos-rekordok és óra mentése működik, világobjektumok még nincsenek.", "FormatVersion 2 (v1 compatible); player records and clock persist, world objects not stored yet."),
        new("chat",          FeatureState.Implemented, "Szöveges chat", "Text chat", "Rate-limitelt, szűrt.", "Rate-limited, sanitized."),
        new("install.detect",FeatureState.Implemented, "Telepítésfelismerő (Steam/Epic/GOG/Xbox/kézi + BepInEx/plugin)", "Installation detector (Steam/Epic/GOG/Xbox/manual + BepInEx/plugin)",
            "Csak olvas; nem kerüli meg a DRM-et.", "Read-only; never bypasses DRM."),
        new("game.plugin",   FeatureState.Partial,     "Játékba épülő plugin prototípus (BepInEx 5 + Harmony)", "In-game plugin prototype (BepInEx 5 + Harmony)",
            "Pozíció/forgás szinkron, interpolált távoli búvár-avatár és F8 overlay. Két valódi Subnautica-kliensen még nem igazolt.", "Position/rotation sync, interpolated remote diver avatar & F8 overlay. Not yet verified on two live Subnautica clients."),
        new("inventory",     FeatureState.Planned,     "Leltár, tárolók, felszerelés", "Inventory, storage, equipment", "", ""),
        new("base",          FeatureState.Planned,     "Bázisépítés, áram, bázissérülés", "Base building, power, base damage", "", ""),
        new("creatures",     FeatureState.Planned,     "Élőlények (halak, ragadozók, leviatánok)", "Creatures (fish, predators, leviathans)", "", ""),
        new("vehicles",      FeatureState.Planned,     "Járművek (Seamoth, Prawn, Cyclops)", "Vehicles (Seamoth, Prawn Suit, Cyclops)", "", ""),
        new("resources",     FeatureState.Planned,     "Nyersanyagok, világobjektumok", "Resources, world objects", "", ""),
    };
}
