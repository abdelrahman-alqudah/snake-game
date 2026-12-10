# Snake — Classic & Overdrive (C# / Windows Forms)

A 2D arcade Snake game built in **C# (.NET 8 Windows Forms)** for **Microsoft Visual Studio**, pairing the traditional **Classic Snake** ruleset with smooth 60 FPS movement, tactical power-ups, a 5-stage Campaign, Time Attack, local & AI Versus modes, built-in synth sound effects, and achievements.

---

## Game Modes

- **Classic Snake**: The original rules — eat apples to grow longer and beat your high score while avoiding the outer walls and your own tail.
- **Overdrive**: Hold `Shift` to dash, chain quick pickups for combo multipliers (up to `x8` Fever), earn close-call graze bonuses, slip through warp portals, dodge falling meteors, and grab 5 power-ups:
  - `[SH]` **Aegis Shield** — Saves you from one fatal crash.
  - `[GH]` **Phase Ghost** — Pass safely through obstacles, craters, and snake tails.
  - `[MG]` **Magnet Pulse** — Pulls nearby apples and pickups toward your snake.
  - `[CR]` **Chrono Slow** — Slows movement speed for tight turns.
  - `[TR]` **Nano-Trim** — Trims up to 3 tail segments for extra breathing room.
- **Campaign**: Clear 5 handcrafted arena stages (*Open Courtyard*, *Twin Pillars*, *Vault Gates*, *Portal Crossing*, and *The Citadel*) with apple quotas and stage-clear bonuses.
- **Time Attack**: 90-second score rush where standard apples add `+2.0s` and golden apples add `+5.0s`.
- **Versus**: Go head-to-head against a **CPU Rival** or a friend in **2-Player Local** on one keyboard.

---

## Features

- **Smooth 60 FPS Rendering**: Sub-cell interpolated movement with a living attract-mode backdrop on the main menu.
- **2-Step Turn Buffer**: Prevents accidental 180° reversals during rapid keystrokes while keeping quick cornering responsive.
- **4 Switchable Themes** (`T`): *Cyber Neon*, *Nokia 3310*, *Vice Sunset*, and *Emerald Garden*.
- **Built-In Synth Audio** (`M` to mute): 13 procedural PCM WAV sound cues with zero external audio files.
- **Career Profile & 10 Achievements**: Saves per-mode personal bests, career stats, and unlocked trophies locally.

---

## Controls

| Action | Keys |
| :--- | :--- |
| **Steer (Player 1 / Solo)** | `W A S D` or `Arrow Keys` |
| **Nitro Dash** | Hold `Left Shift` or `Space` |
| **Versus 2 Players (Player 2)** | `Arrow Keys` + `Right Shift` / `NumPad 0` |
| **Pause / Resume** | `P` or `Esc` |
| **Quick Restart** | `R` |
| **Cycle Visual Theme** | `T` |
| **Mute / Unmute Sound** | `M` |
| **Toggle Screen Shake** | `V` |
| **Developer Telemetry** | `F3` |
| **Toggle Fullscreen** | `F11` |

---

## Building & Running

### Microsoft Visual Studio
Open `SnakeGame.sln` in **Microsoft Visual Studio** and press **F5** (or **Ctrl+F5**) to build and run.

### .NET CLI
```powershell
dotnet build SnakeGame.sln -c Release
dotnet run --project SnakeGame\SnakeGame.csproj -c Release
```

### Automated Verification
```powershell
dotnet run --project SnakeGame\SnakeGame.csproj -c Release -- --self-test
dotnet run --project SnakeGame\SnakeGame.csproj -c Release -- --smoke-ui
```
