using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AquaTogether.GameIntegration;

public enum UiLanguage { Hungarian, English }

public enum InstallLayout { Standalone, Steam, Epic, Gog, Xbox, BelowZero }

public enum CompatibilityLevel
{
    /// <summary>Not a usable Subnautica (2018) install.</summary>
    Unsupported,
    /// <summary>File structure is what AquaTogether expects, but this exact build has not been verified (no in-game plugin exists yet).</summary>
    StructureOkUnverified,
}

public sealed class InstallReport
{
    public string Path { get; init; } = "";
    public InstallLayout Layout { get; set; } = InstallLayout.Standalone;
    public string Source { get; set; } = "";
    public bool HasRequiredFiles { get; set; }
    public bool Compatible => Level != CompatibilityLevel.Unsupported;
    public CompatibilityLevel Level { get; set; } = CompatibilityLevel.Unsupported;
    public string? UnityPlayerVersion { get; set; }
    public string? AssemblyCSharpSha256 { get; set; }
    public bool BepInExPresent { get; set; }
    public string? BepInExVersion { get; set; }
    public bool PluginPresent { get; set; }
    public string? PluginVersion { get; set; }
    public bool HasUnityCoreModule { get; set; }
    public List<string> Issues { get; } = new();
    public List<string> Notes { get; } = new();

    public string ToDisplayString()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"{Path}  [{Layout}{(string.IsNullOrEmpty(Source) ? "" : ", " + Source)}]");
        foreach (var i in Issues) sb.AppendLine("  ✗ " + i);
        foreach (var n in Notes) sb.AppendLine("  • " + n);
        return sb.ToString().TrimEnd();
    }
}

/// <summary>
/// Finds and validates Subnautica (2018) installations without relying on Steam being installed or running.
/// It only READS the file system / registry. It never modifies, patches or circumvents any game or DRM file.
/// </summary>
public static class InstallationDetector
{
    public const string SteamAppId = "264710";   // Subnautica on Steam

    private static string T(UiLanguage l, string hu, string en) => l == UiLanguage.Hungarian ? hu : en;

    // ------------------------------------------------------------------ validation of one folder
    public static InstallReport Validate(string path, UiLanguage lang = UiLanguage.Hungarian, string source = "")
    {
        var rep = new InstallReport { Path = path, Source = source };
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            rep.Issues.Add(T(lang, $"A mappa nem létezik: {path}", $"Folder does not exist: {path}"));
            return rep;
        }

        var root = path;
        // Below Zero is a different game
        if (File.Exists(System.IO.Path.Combine(root, "SubnauticaZero.exe")) || Directory.Exists(System.IO.Path.Combine(root, "SubnauticaZero_Data")))
        {
            rep.Layout = InstallLayout.BelowZero;
            rep.Issues.Add(T(lang, "Ez a Subnautica: Below Zero mappája, nem az eredeti Subnautica (2018). A Below Zero nem támogatott.",
                                   "This is the Subnautica: Below Zero folder, not the original Subnautica (2018). Below Zero is not supported."));
            return rep;
        }

        rep.Layout = DetectLayout(root);

        var exe = System.IO.Path.Combine(root, "Subnautica.exe");
        var data = System.IO.Path.Combine(root, "Subnautica_Data");
        var managed = System.IO.Path.Combine(data, "Managed");
        var asm = System.IO.Path.Combine(managed, "Assembly-CSharp.dll");

        bool ok = true;
        if (!File.Exists(exe))
        {
            ok = false;
            rep.Issues.Add(T(lang, "A Subnautica.exe hiányzik. Válaszd azt a mappát, amelyben a Subnautica.exe található.",
                                   "Subnautica.exe is missing. Select the folder that contains Subnautica.exe."));
        }
        if (!Directory.Exists(data))
        {
            ok = false;
            rep.Issues.Add(T(lang, "A Subnautica_Data mappa hiányzik – a telepítés hiányos vagy sérült.",
                                   "The Subnautica_Data folder is missing – the installation is incomplete or damaged."));
        }
        else if (!Directory.Exists(managed))
        {
            ok = false;
            if (File.Exists(System.IO.Path.Combine(root, "GameAssembly.dll")))
                rep.Issues.Add(T(lang, "Ez IL2CPP-alapú build (nincs Managed mappa), ezt az integráció nem támogatja.",
                                       "This is an IL2CPP build (no Managed folder); the integration does not support it."));
            else
                rep.Issues.Add(T(lang, "A Subnautica_Data\\Managed mappa hiányzik – a játékfájlok sérültek. Steamen: 'Játékfájlok épségének ellenőrzése'.",
                                       "Subnautica_Data\\Managed is missing – game files are damaged. On Steam: 'Verify integrity of game files'."));
        }
        else
        {
            if (!File.Exists(asm))
            {
                ok = false;
                rep.Issues.Add(T(lang, "Az Assembly-CSharp.dll hiányzik a Managed mappából – ez tartalmazza a játék kódját, enélkül nincs integráció.",
                                       "Assembly-CSharp.dll is missing from Managed – it contains the game code; integration is impossible without it."));
            }
            if (!File.Exists(System.IO.Path.Combine(managed, "UnityEngine.dll")) && !File.Exists(System.IO.Path.Combine(managed, "UnityEngine.CoreModule.dll")))
            {
                ok = false;
                rep.Issues.Add(T(lang, "A UnityEngine (.CoreModule).dll hiányzik a Managed mappából.",
                                       "UnityEngine(.CoreModule).dll is missing from Managed."));
            }
        }

        if (root.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase))
            rep.Notes.Add(T(lang, "A WindowsApps mappa védett, a játékfájlokhoz való hozzáférés korlátozott lehet. Nem próbáljuk meg megkerülni a védelmet.",
                                  "The WindowsApps folder is protected; access to game files may be restricted. We do not try to bypass the protection."));
        if (rep.Layout == InstallLayout.Xbox)
            rep.Notes.Add(T(lang, "Xbox/Microsoft Store telepítés: az integráció működése ezen a változaton nincs ellenőrizve.",
                                  "Xbox/Microsoft Store install: integration is not verified on this variant."));

        rep.HasRequiredFiles = ok;
        if (!ok) { rep.Level = CompatibilityLevel.Unsupported; return rep; }

        try { rep.UnityPlayerVersion = FileVersionInfo.GetVersionInfo(exe).FileVersion; } catch { }
        try
        {
            var fi = new FileInfo(asm);
            if (fi.Length < 512L * 1024 * 1024)
            {
                using var fs = File.OpenRead(asm);
                rep.AssemblyCSharpSha256 = Convert.ToHexString(SHA256.HashData(fs));
            }
        }
        catch (Exception ex) { rep.Notes.Add(T(lang, "Az Assembly-CSharp.dll nem olvasható: " + ex.Message, "Cannot read Assembly-CSharp.dll: " + ex.Message)); }

        rep.HasUnityCoreModule = File.Exists(System.IO.Path.Combine(managed, "UnityEngine.CoreModule.dll"));
        var bepInExDll = System.IO.Path.Combine(root, "BepInEx", "core", "BepInEx.dll");
        rep.BepInExPresent = File.Exists(bepInExDll) || Directory.Exists(System.IO.Path.Combine(root, "BepInEx", "core"));
        if (File.Exists(bepInExDll))
        {
            try { rep.BepInExVersion = FileVersionInfo.GetVersionInfo(bepInExDll).FileVersion; } catch { }
        }
        if (rep.BepInExPresent)
            rep.Notes.Add(T(lang,
                $"BepInEx található a mappában{(rep.BepInExVersion != null ? $" (v{rep.BepInExVersion})" : "")}.",
                $"BepInEx found in folder{(rep.BepInExVersion != null ? $" (v{rep.BepInExVersion})" : "")}."));
        else
            rep.Notes.Add(T(lang,
                "BepInEx nem található – a játékbeli plugin betöltéséhez BepInEx 5 (Unity Mono x64) szükséges.",
                "BepInEx not found – BepInEx 5 (Unity Mono x64) is required to load the in-game plugin."));

        var pluginDll = System.IO.Path.Combine(root, "BepInEx", "plugins", "AquaTogether", "AquaTogether.Plugin.dll");
        rep.PluginPresent = File.Exists(pluginDll);
        if (rep.PluginPresent)
        {
            try { rep.PluginVersion = FileVersionInfo.GetVersionInfo(pluginDll).FileVersion; } catch { }
            rep.Notes.Add(T(lang,
                $"AquaTogether.Plugin.dll telepítve{(rep.PluginVersion != null ? $" (v{rep.PluginVersion})" : "")}.",
                $"AquaTogether.Plugin.dll installed{(rep.PluginVersion != null ? $" (v{rep.PluginVersion})" : "")}."));
        }

        rep.Level = CompatibilityLevel.StructureOkUnverified;
        rep.Notes.Add(T(lang,
            "A fájlszerkezet megfelel az elvárásoknak (Unity/Mono, Assembly-CSharp.dll megvan). A 0.2.0 tartalmazza a BepInEx plugin prototípust, de az élő kétjátékos teszt még elvégzendő a saját Subnautica telepítéseden.",
            "The file structure matches expectations (Unity/Mono, Assembly-CSharp.dll present). v0.2.0 includes the BepInEx plugin prototype, but live two-player verification still needs to be run on your own Subnautica installs."));
        return rep;
    }

    private static InstallLayout DetectLayout(string root)
    {
        try
        {
            var norm = root.Replace('/', '\\');
            if (File.Exists(System.IO.Path.Combine(root, "MicrosoftGame.Config")) || norm.Contains("\\XboxGames\\", StringComparison.OrdinalIgnoreCase)) return InstallLayout.Xbox;
            if (Directory.Exists(System.IO.Path.Combine(root, ".egstore"))) return InstallLayout.Epic;
            if (Directory.GetFiles(root, "goggame-*.info").Length > 0 || File.Exists(System.IO.Path.Combine(root, "galaxy.dll"))) return InstallLayout.Gog;
            if (File.Exists(System.IO.Path.Combine(root, "steam_appid.txt")) || norm.Contains("\\steamapps\\common\\", StringComparison.OrdinalIgnoreCase) || norm.Contains("/steamapps/common/", StringComparison.OrdinalIgnoreCase)
                || File.Exists(System.IO.Path.Combine(root, "Subnautica_Data", "Plugins", "x86_64", "steam_api64.dll"))) return InstallLayout.Steam;
        }
        catch { }
        return InstallLayout.Standalone;
    }

    // ------------------------------------------------------------------ discovery
    /// <summary>Scans all known locations. <paramref name="extraPaths"/> = user supplied / previously saved folders.</summary>
    public static List<InstallReport> FindAll(UiLanguage lang = UiLanguage.Hungarian, IEnumerable<string>? extraPaths = null)
    {
        var candidates = new List<(string Path, string Source)>();
        void Add(string? p, string src) { if (!string.IsNullOrWhiteSpace(p)) candidates.Add((p!, src)); }

        foreach (var p in extraPaths ?? Array.Empty<string>()) Add(p, T(lang, "kézzel megadva", "user supplied"));
        try { foreach (var p in SteamCandidates()) Add(p, "Steam"); } catch { }
        try { foreach (var p in EpicCandidates()) Add(p, "Epic Games"); } catch { }
        try { foreach (var p in GogCandidates()) Add(p, "GOG"); } catch { }
        try { foreach (var p in GenericCandidates()) Add(p, T(lang, "általános mappa", "common folder")); } catch { }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<InstallReport>();
        foreach (var (p, src) in candidates)
        {
            string full;
            try { full = System.IO.Path.GetFullPath(p).TrimEnd(System.IO.Path.DirectorySeparatorChar, '/', '\\'); } catch { continue; }
            if (!Directory.Exists(full) || !seen.Add(full)) continue;
            // Only report folders that look like Subnautica at all (otherwise manual paths would be silent failures – those are reported).
            bool looks = File.Exists(System.IO.Path.Combine(full, "Subnautica.exe")) || Directory.Exists(System.IO.Path.Combine(full, "Subnautica_Data"))
                         || File.Exists(System.IO.Path.Combine(full, "SubnauticaZero.exe"));
            bool manual = src == T(lang, "kézzel megadva", "user supplied");
            if (!looks && !manual) continue;
            result.Add(Validate(full, lang, src));
        }
        return result;
    }

    private static IEnumerable<string> SteamRoots()
    {
        var roots = new List<string>();
        if (OperatingSystem.IsWindows())
        {
            foreach (var r in WindowsRegistrySteamRoots()) roots.Add(r);
            var pf86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)");
            if (pf86 != null) roots.Add(System.IO.Path.Combine(pf86, "Steam"));
            roots.Add(@"C:\Program Files (x86)\Steam");
        }
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        roots.Add(System.IO.Path.Combine(home, ".steam", "steam"));
        roots.Add(System.IO.Path.Combine(home, ".local", "share", "Steam"));
        return roots.Distinct(StringComparer.OrdinalIgnoreCase);
    }

    [SupportedOSPlatform("windows")]
    private static IEnumerable<string> WindowsRegistrySteamRoots()
    {
        var list = new List<string>();
        try { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"); if (k?.GetValue("SteamPath") is string s) list.Add(s); } catch { }
        try { using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam"); if (k?.GetValue("InstallPath") is string s) list.Add(s); } catch { }
        return list;
    }

    private static IEnumerable<string> SteamCandidates()
    {
        foreach (var steam in SteamRoots())
        {
            var libs = new List<string> { steam };
            var vdf = System.IO.Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf))
            {
                try { libs.AddRange(ParseLibraryFolders(File.ReadAllText(vdf))); } catch { }
            }
            foreach (var lib in libs.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var apps = System.IO.Path.Combine(lib, "steamapps");
                var manifest = System.IO.Path.Combine(apps, $"appmanifest_{SteamAppId}.acf");
                if (File.Exists(manifest))
                {
                    var m = Regex.Match(File.ReadAllText(manifest), "\"installdir\"\\s+\"([^\"]+)\"");
                    if (m.Success) yield return System.IO.Path.Combine(apps, "common", m.Groups[1].Value);
                }
                yield return System.IO.Path.Combine(apps, "common", "Subnautica");
            }
        }
    }

    /// <summary>Extracts "path" entries from Steam's libraryfolders.vdf (both old and new format).</summary>
    public static List<string> ParseLibraryFolders(string vdfText)
    {
        var list = new List<string>();
        foreach (Match m in Regex.Matches(vdfText, "\"path\"\\s+\"([^\"]+)\"")) list.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
        foreach (Match m in Regex.Matches(vdfText, "\"\\d+\"\\s+\"([^\"]+)\"")) list.Add(m.Groups[1].Value.Replace("\\\\", "\\")); // old format
        return list;
    }

    private static IEnumerable<string> EpicCandidates()
    {
        var pd = Environment.GetEnvironmentVariable("ProgramData");
        if (pd == null) yield break;
        var dir = System.IO.Path.Combine(pd, "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (!Directory.Exists(dir)) yield break;
        foreach (var f in Directory.GetFiles(dir, "*.item"))
        {
            string? loc = null;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(f));
                var name = doc.RootElement.TryGetProperty("DisplayName", out var dn) ? dn.GetString() : null;
                if (string.Equals(name, "Subnautica", StringComparison.OrdinalIgnoreCase) && doc.RootElement.TryGetProperty("InstallLocation", out var il))
                    loc = il.GetString();
            }
            catch { }
            if (loc != null) yield return loc;
        }
    }

    private static IEnumerable<string> GogCandidates()
    {
        var list = new List<string>();
        if (OperatingSystem.IsWindows()) list.AddRange(WindowsRegistryGog());
        foreach (var d in FixedDriveRoots())
        {
            list.Add(System.IO.Path.Combine(d, "GOG Games", "Subnautica"));
            list.Add(System.IO.Path.Combine(d, "Program Files (x86)", "GOG Galaxy", "Games", "Subnautica"));
        }
        return list;
    }

    [SupportedOSPlatform("windows")]
    private static IEnumerable<string> WindowsRegistryGog()
    {
        var list = new List<string>();
        try
        {
            using var games = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games");
            if (games != null)
                foreach (var id in games.GetSubKeyNames())
                {
                    using var k = games.OpenSubKey(id);
                    if (k?.GetValue("gameName") is string n && n.Equals("Subnautica", StringComparison.OrdinalIgnoreCase) && k.GetValue("path") is string p) list.Add(p);
                }
        }
        catch { }
        return list;
    }

    private static IEnumerable<string> FixedDriveRoots()
    {
        try { return DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.RootDirectory.FullName).ToList(); }
        catch { return Array.Empty<string>(); }
    }

    private static IEnumerable<string> GenericCandidates()
    {
        foreach (var d in FixedDriveRoots())
        {
            yield return System.IO.Path.Combine(d, "Games", "Subnautica");
            yield return System.IO.Path.Combine(d, "Program Files", "Subnautica");
            yield return System.IO.Path.Combine(d, "Program Files (x86)", "Subnautica");
            yield return System.IO.Path.Combine(d, "Subnautica");
            yield return System.IO.Path.Combine(d, "XboxGames", "Subnautica", "Content");
            yield return System.IO.Path.Combine(d, "Program Files", "Epic Games", "Subnautica");
        }
    }
}
