# Protokoll v2 (AquaTogether 0.2.0)

Keret: `uint32 LE hossz` + `payload`; `payload[0] = PacketType`.
Max. payload: 16 384 bájt. Little-endian; minden lebegőpontos érték véges (`IsFinite`) kell legyen.
Sztring/bájtblokk: `uint16 LE hossz` + adat (szigorúan érvényes UTF-8).

## Verziózás és bővíthetőség
- `ProtocolInfo.Version = 2` (kézfogáskor kötelező egyezés; eltérés esetén `ServerReject(ProtocolMismatch)`).
- `ProtocolCapabilities` (`uint32` bitmaszk) a `ServerChallenge` és `ClientHello` csomagokban:
  - `1` (`Velocity`) – sebességvektor támogatása interpolációhoz
  - `2` (`GamePlugin`) – Subnautica BepInEx 5 plugin kliens
  - `4` (`SavedStateOnResume`) – újracsatlakozáskor a szerver visszaküldi az utolsó mentett állapotot
  - `8` (`PlayerListSync`) – `PlayerListRequest` / `PlayerListResponse` támogatása
- Csomagazonosítók:
  - `1..127` – alapprotokoll
  - `128..255` – jövőbeli játékmenet-kiterjesztéseknek fenntartva (leltár, bázisépítés, járművek, élőlények, nyersanyagok)

## Csomagtípusok

| # | Típus | Irány | Tartalom |
|---|---|---|---|
| 1 | `ServerChallenge` | S→C | `protocol(i32)`, `nonce(16)`, `passwordRequired(bool)`, `serverName(str)`, `capabilities(u32)`, `serverVersion(str)` |
| 2 | `ClientHello` | C→S | `protocol(i32)`, `name(str)`, `proof(32)`, `token(0 vagy 16)`, `capabilities(u32)`, `clientVersion(str)` |
| 3 | `ServerWelcome` | S→C | `id(u16)`, `token(16)`, `serverName(str)`, `worldTime(f32)`, `maxPlayers(byte)`, `resumed(bool)`, `hasSavedState(bool)`, `[savedState]`, `others[]` |
| 4 | `ServerReject` | S→C | `reason(byte)`, `message(str)` |
| 5 | `PlayerState` | C→S | `sequence(u32)`, `PlayerState` |
| 6 | `WorldSnapshot` | S→C | `tick(u32)`, `worldTime(f32)`, `[id(u16) + PlayerState]*` |
| 7 | `PlayerJoined` | S→C | `id(u16)`, `name(str)`, `PlayerState` |
| 8 | `PlayerLeft` | S→C | `id(u16)` |
| 9 | `Chat` | mindkettő | `senderId(u16)`, `text(str, ≤200)` |
| 10/11 | `Ping` / `Pong` | C→S / S→C | `timestamp(i64)` |
| 12 | `Disconnect` | mindkettő | `reason(str)` |
| 13 | `StateCorrection` | S→C | `ackSequence(u32)`, `PlayerState` |
| 14 | `PlayerListRequest` | C→S | (üres) |
| 15 | `PlayerListResponse` | S→C | `count(byte)`, `[id(u16), name(str), PlayerState]*` |

## `PlayerState` szerkezete (57 bájt)
- `Position`: `Vector3` (3 × `float32`)
- `Velocity`: `Vector3` (3 × `float32`) – új a v2-ben, sima dead-reckoning interpolációhoz
- `Rotation`: `Quaternion` (4 × `float32`)
- `Health`, `Oxygen`, `Food`, `Water`: 4 × `float32`
- `Flags`: `byte` (`1=Swimming`, `2=Dead`, `4=InVehicle`, `8=InBase`, `16=UsingTool`; érvényes maszk `0x1F`)

## Hitelesítés és újracsatlakozás
- `proof = HMAC-SHA256(PBKDF2-HMAC-SHA256(password, "AquaTogether.Auth.v1", 20000, 32), nonce)`
- A szerver kizárólag `SHA256(token)` értéket tárol a `world.json`-ban (`FormatVersion = 2`, visszafelé kompatibilis az `1`-es verzióval).
- Újracsatlakozáskor (`resumed = true`) a kliens ugyanazt a `PlayerId`-t kapja vissza, és ha `HasBaseline = true`, akkor a `ServerWelcome` a legutóbbi szerveroldali állapotot is tartalmazza (`hasSavedState = true`).
