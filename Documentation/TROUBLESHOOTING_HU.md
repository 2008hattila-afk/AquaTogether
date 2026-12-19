# Hibaelhárítás (AquaTogether 0.2.0)

## Naplók és hibajelentések
- **Indító (WPF Launcher):** `%APPDATA%\AquaTogether\logs\launcher-ÉÉÉÉHHNN.log`, összeomlás esetén `crash-*.txt` ugyanott. (Beállítások → *Naplómappa megnyitása* / *Diagnosztika mentése*).
- **Csatlakozási napló:** a Launcher *CSATLAKOZÁS* oldalán valós időben látható.
- **Szerver:** `<munkakönyvtár>\logs\server-*.log` (Launcherrel: `%APPDATA%\AquaTogether\server\logs`; `run-server.bat`-tal: `ServerData\logs`).
- **Subnautica plugin (BepInEx):** `<Subnautica>\BepInEx\LogOutput.log`.

## Gyakori hibák és megoldások

| Tünet | Ok / megoldás |
|---|---|
| `NETSDK1022: Duplicate 'Compile' items were included` | Ez a 0.1.0 `Launcher.csproj` hibája volt (`<Compile Include="Logic\*.cs" />`). A **0.2.0-ban javítva**. |
| „Nem sikerült elindítani a szervert … .NET 8 Runtime” | Telepítsd a **.NET 8 Runtime**-ot (https://dotnet.microsoft.com/download/dotnet/8.0). Ellenőrizd, hogy létezik-e a `Build\Server` mappa. |
| „A szerver programfájlja nem található” | A `Build\Launcher` mellett lennie kell a `Build\Server` mappának. Futtasd a `build-all.bat`-ot. |
| Szerver: „Address already in use” | A választott TCP port foglalt. Válassz másik portot, vagy zárd be a korábbi szerverfolyamatot. |
| Csatlakozás: „Cannot connect / timed out” | Ellenőrizd a Windows tűzfalat (TCP 11000 engedélyezése), a router porttovábbítását vagy az IP-címet. Helyben tesztelj `127.0.0.1`-gyel. Egyszerű alternatíva: ZeroTier / Tailscale VPN. |
| „Hibás jelszó” | A jelszó kis/nagybetű-érzékeny. 5 hibás próbálkozás után 30 másodperces ideiglenes tiltás lép életbe IP-nként. |
| „Ez a név egy másik játékosé” | Ebben a világban a név már egy másik játékos tokenjéhez kötött. Válassz másik nevet, vagy másold át a `tokens.json`-t a régi gépről. |
| „Eltérő protokollverzió” | A **0.2.0 Protokoll v2**-t használ. Ne keverj 0.1.0 és 0.2.0 szervert/klienst! |
| `ComboBox` szövege olvashatatlan a Launcherben | A 0.2.0-ban teljes sötét `ControlTemplate` stílus került a `ComboBox`-ra. |
| `build-plugin.bat` hibát jelez (`SubnauticaDir is not set`) | Add meg a saját legális Subnautica mappádat idézőjelek között: `build-plugin.bat "C:\...\Subnautica"`. |
| `build-plugin.bat`: `BepInEx.dll not found` | Először telepítsd a **BepInEx 5 (Unity Mono x64)** keretrendszert a Subnautica mappájába. |
| A játékban nem nyílik meg az F8 ablak | Ellenőrizd a `BepInEx\plugins\AquaTogether\AquaTogether.Plugin.dll` meglétét és a `BepInEx\LogOutput.log` fájlt. A gomb a `BepInEx\config\com.aquatogether.plugin.cfg` fájlban átírható (`ToggleOverlayKey`). |
| A Subnauticában nem látod a másik játékost | Ellenőrizd, hogy mindketten ugyanarra a szerverre (IP:port) csatlakoztatok-e, és mindkét játékos belépett-e egy világba (ne csak a főmenüben álljatok). Nézd meg a `LogOutput.log`-ban a `[MP] Spawned remote avatar` sorokat. |
| „Telepítés nem támogatott: Below Zero” | Csak az eredeti Subnautica (2018 / Legacy, Mono) támogatott. |
| Sérült világmentés (`world.json`) | A szerver automatikusan a legfrissebb érvényes backupból tölt (`worlds\<világ>\backups`), a sérült fájlt `world.json.corrupt-…` néven megőrzi. A 0.1.0-s `FormatVersion = 1` mentések automatikusan átkonvertálódnak v2-re. |
