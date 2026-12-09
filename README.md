# Inari DPS Meter (BepInEx 5 / Unity Mono)

Adapted for *Inari* based on [NineSols-DpsMeter](https://github.com/jakobhellermann/NineSols-DpsMeter).
Uses a pure IMGUI overlay (does not depend on the game's own Canvas or fonts).

## How It Works
In *Inari*, all damage ultimately passes through `InGameEntity.ChangeHealth(DamageReceiver)`:

    RequestDamage -> AcceptHealthChange (calculates Result.Amount) -> ChangeHealth (deducts health)

A Harmony Prefix records `Health`, and a Postfix computes `HealthBefore - HealthAfter` to get the **actual damage dealt** (0 when invulnerable, with overkill excluded), while keeping `Result.Amount` as the raw value.
Only `EnemyInGameEntity` and `BossInGameEntity` targets with `Sender.Source` belonging to the player are tracked, grouped and displayed by `Sender.AttackType` (`CommonAttack`, `StrongAttack`, `ShurikenBlow`, etc.).

## Installation
- https://github.com/BepInEx/BepInEx/releases/latest
- BepInEx_win_x64_5.x.xx.x.zip
1. Install BepInEx 5.z.x (x64, Mono) for the game.
2. Place `InariDpsMeter.dll` into `BepInEx/plugins/`.
3. Launch the game once to generate the config file at `BepInEx/config/dev.inari.dpsmeter.cfg`.

## Default Hotkeys (Configurable in Config)
| Key | Action |
|---|---|
| Home | Reset stats |
| End | Pause / Resume |
| PageDown | Show / Hide panel |

## Build
    dotnet build Source -c Release -p:GamePath="D:/Games/Inari"
- `GamePath` is the folder containing `BepInEx/` and `Inari_Data/`; if the data folder name differs, pass `-p:DataDir=XXX_Data`.
- Built files are automatically copied to `BepInEx/plugins/InariDpsMeter/` (pass `-p:CopyDir=` to disable).
- If the `UnityEngine.Modules` package version does not match, reference `Inari_Data/Managed/UnityEngine*.dll` directly instead.
- `Singleton<T>` defaults to the `DHUtil.RunTime` namespace (from decompiling `AreaSelectUI`); if compilation fails to find it, update the `using` directives in `Patches.cs`.

## Key Config Options
- **HUD / Corner**: Defaults to `MiddleRight` (middle-right of the screen); supports `TopLeft`, `TopRight`, `BottomLeft`, `BottomRight`, and `MiddleLeft`.
- **Reset Mode**: `ManualResets`, `ResetOnEnemyChange`, or `LockToFirstEnemy` (default; locks onto the first enemy and automatically starts a new encounter on the next hit after death).
- **Count overkill**: Off by default; counts only damage actually deducted from the health bar.
- **Count unsourced damage**: Also counts damage where `Source == null` and it is not from `EnemyAttack` or `Hazard` (some shuriken attacks may have no `Source`).
- **Log every hit**: Writes every hit to the BepInEx log to help verify which attacks are being captured.

## Known Limitations
- Written without the game DLLs present, so it **has not yet been compiled or tested in-game**; type and member names were verified against `Inari.Runtime.dll`.
- Floating damage numbers convert world positions to screen coordinates using `Camera.main` and may be offset if the game scales via a `RenderTexture` (can be disabled in config).
- If legacy `Input` is disabled, hotkeys will stop working, though damage tracking itself continues normally.
