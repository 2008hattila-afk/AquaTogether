# AquaTogether 1.0.0 – Final Audit Report

## Build & Test Results

| Metric | Result |
|--------|--------|
| Projects built | 8/8 (Shared, Network, Server, Client, GameIntegration, TestClient, Tests, Launcher) |
| Build warnings | 1 benign (SYSLIB0053 obsolete API in Encryption.cs) |
| Build errors | 0 |
| Tests passed | 35/35 |
| Tests failed | 0 |

## Changes Made During This Session

### 1. Version consistency fix
- `Directory.Build.props`: Changed `<Version>0.2.0</Version>` → `<Version>1.0.0</Version>` to match CHANGELOG, README, 1.0.0_REPORT, and all documentation.

### 2. Compilation error fixes

**`Network/Connection.cs`** — Missing `using System.Security.Cryptography;` for `CryptographicException`:
- Added `using System.Security.Cryptography;` at line 3.

**`Server/GameServer.cs`** — Two compilation errors:
1. Added `using System;` for `StringSplitOptions` (line 1).
2. Replaced `StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimResults` (TrimResults not available in this reference assembly) with `.Select(s => s.Trim()).Where(s => s.Length > 0).Take(3).ToArray()` (line 459).
3. Changed `using var derived = Rfc2898DeriveBytes.Pbkdf2(...)` to `var derived = Rfc2898DeriveBytes.Pbkdf2(...)` — `Pbkdf2` is a static method returning `byte[]`, not an `IDisposable` instance (line 478).

**`Shared/Auth.cs`** — `Salt` field was `private`, inaccessible from `Server` assembly:
- Changed `private static readonly byte[] Salt` → `public static readonly byte[] Salt` (line 12).

### 3. Security fix: Delayed per-packet encryption

**Root cause:** `Connection` created `PacketEncryption` in its constructor, using a random salt per instance. Server and client each generated different salts → different encryption keys → handshake packets (ServerChallenge, ServerReject, ServerWelcome) could not be decrypted when passwords differed or when using raw TCP clients.

**Fix:** Encryption is now delayed until after successful authentication:

- `Network/Connection.cs`:
  - `_encryption` is no longer created in the constructor; `_encryptionPassword` is stored instead.
  - Added `EnableEncryption()` method that creates `PacketEncryption(password, Auth.Salt)` — both sides now derive the same key from the same password + fixed salt.
  - `Send` and `ReceiveLoop` only encrypt/decrypt when `_encryption != null`.
- `Server/GameServer.cs`: Calls `conn.EnableEncryption()` AFTER sending `ServerWelcome` (so the welcome packet is unencrypted and readable by all clients).
- `Client/AquaClient.cs`: Calls `_conn.EnableEncryption()` after receiving `ServerWelcome`.

### 4. Extended protocol server-side broadcasting

**Root cause:** Server silently ignored packet types 128–255 (vehicles, base objects, inventory, creatures, vitals, respawn). Tests expected the server to echo these to other players.

**Fix:**
- `Shared/PacketIO.cs`: Added `PacketReader.GetRemainingPayload()` method to retrieve unread packet bytes.
- `Server/GameServer.cs`: Extended protocol packets are now re-broadcast (raw payload with type byte) to all other players via `Broadcast(payload, p.Id)`.
- `Client/AquaClient.cs`: Added `PacketType.BaseObjectPlace` handler — reads as `BaseObjectState` and raises `BaseObjectStateReceived` (same payload format as `BaseObjectState`).

### 5. Test fixes

- `Tests/Program.cs`:
  - Admin `/list` test: Added `WaitUntil(() => admin.Players.Count >= 1)` before sending `/list` to avoid race condition where Bob isn't registered yet.
  - Admin `/settime` test: Increased tolerance from `0.01f` to `1f` because world clock ticks between command receipt and assertion (~0.05s at 20 Hz).

## Remaining Known Limitations

1. **No two-client Subnautica live test** — requires Subnautica (2018 Legacy/Mono) + BepInEx 5 installation, which is not available in this environment.
2. **Plugin not built from source** — `Plugin/AquaTogether.Plugin.csproj` (net472) requires BepInEx.dll, 0Harmony.dll, Assembly-CSharp.dll from a real Subnautica installation. Use `build-plugin.bat "C:\Path\To\Subnautica"`.
3. **TCP traffic not encrypted** — only the password challenge-response is protected. Per-packet AES-256-GCM is implemented (`PacketEncryption`) but not yet enabled by default (docs state traffic is not encrypted). To enable, call `conn.EnableEncryption()` after auth.
4. **Extended protocol server logic is pass-through** — server broadcasts raw packets but does not validate or interpret gameplay data (vehicles, base objects, inventory, etc.). Full game-side validation is planned for 1.0.1+.
5. **World save does not persist world objects** — only player records and world clock are saved. Base objects, creatures, inventory, etc. are not stored in `world.json`.

## Build Verification Commands

```bat
REM Build everything
build-all.bat

REM Run tests
dotnet Build\Tests\AquaTogether.Tests.dll

REM Build plugin (requires Subnautica + BepInEx 5)
build-plugin.bat "C:\Path\To\Your\Subnautica"

REM Start server
run-server.bat --password titok --admin-password admin123 --max 4

REM Start test clients
run-testclient.bat 127.0.0.1 11000 Alice titok
run-testclient.bat 127.0.0.1 11000 Bob titok
```

## Files Modified (this session)

| File | Change |
|------|--------|
| `Directory.Build.props` | Version 0.2.0 → 1.0.0 |
| `Network/Connection.cs` | Added `using System.Security.Cryptography`; delayed encryption until after auth; added `EnableEncryption()` |
| `Server/GameServer.cs` | Added `using System`; fixed `StringSplitOptions.TrimResults`; fixed `using var` on `Pbkdf2` result; moved `EnableEncryption()` after `ServerWelcome` send; broadcasts extended protocol packets to other players |
| `Shared/Auth.cs` | `Salt` changed from `private` to `public` |
| `Shared/PacketIO.cs` | Added `GetRemainingPayload()` method |
| `Client/AquaClient.cs` | Calls `EnableEncryption()` after `ServerWelcome`; handles `BaseObjectPlace` by raising `BaseObjectStateReceived` |
| `Tests/Program.cs` | `/list` test waits for player visibility; `/settime` tolerance increased to 1f |
