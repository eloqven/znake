# Znake GPU Implementation — Session Handoff

## Context
- **Repo**: `D:/znake-widget-trial/source` (git branch `feat/znake-control-panel`, 15 commits on `origin/feat/znake-control-panel`, all pushed to https://github.com/eloqven/znake.git)
- **Hardware**: RTX 2060 (PCI 10DE:1F11) available; .NET 4.0 `csc.exe` + VS 2022 BuildTools C++ x64 both present
- **State**: `build.ps1 -Test` → **PASS 719 deterministic checks**; `build.ps1 -Headless` and `-ControlPanel` both build cleanly

## Completed (committed & pushed)

### Vine rules (CPU + UI)
Commit `4c591e9` — Vines shrink instead of dying; tunable `VineShrinkRate` slider (0.01–10×) in Control Panel → `--vine-shrink-rate`; snake death blends vine+donor colors/genes by size (weighted average); empty vine's last 2 squares have a 1-in-987 chance to become a 2-tile snake inheriting vine genes/color. `EcologyTests.cs` updated.

### GPU bridge infrastructure
Commit `cc1dada` + `838a503` + `e6aeb54` — `SimulationRuntime.cpp` (D3D11 device on selected adapter, structured GPU byte buffers with stride/bind flags, compute shader compile via `D3DCompile`, dispatch + timestamp timing, readback), `GpuSimulation.cs` (C# `Device`/`GpuBuffer` P/Invoke wrapper), `build.ps1` builds `ZnakeGpuProbe.dll` + `ZnakeGpuRuntime.dll`.

### GPU world codec
Commit `facda06` — `GpuWorldCodec.cs`: pack/unpack complete ordered world into versioned byte buffer (magic + version + CRC32 + offset table + sections: world state, snakes, fruits, eggs, imprints, vines). 64-bit fields as paired 32-bit words.

### GPU turn shader
- Commit `3f8ec76` — `SimulationMath.hlsli`: Mulberry32 RNG (bit-identical to CPU), double-double fall approximation, gene expression
- Commit `dc20784` — `SimulationTurns.hlsl` minimal movement shader (head insert/tail drop), compiles under WarningsAsErrors, dispatches on RTX 2060
- Commit `208ad07` — steering (`ChooseHeading` port) + fruit consumption; vine buffer structs added
- Commit `200a66c` — stress-jerk steering (`TryStressJerk` port); gene buffer widened to 45-wide; `ColorDifference`/`AdventureRadius` helpers
- Commit `9334556` — `ChooseTarget` integration (fruit targeting with adventure radius + preferBerryColors)
- Commit `026621a` — `ScoreSurroundings` (collision risk + color field scoring for Browser Berry AI)

### Headless GPU wiring (U6 partial)
Commit `509b8e0` — `HeadlessShow.cs` wired to GPU turn shader: `--simulation-device gpu --gpu-adapter "NVIDIA GeForce RTX 2060"` runs end-to-end.

### GPU authoritative turn engine (commit 32f8a2f)
- CPU `world.Step` runs first (handles eggs, ecology, visitor, ticks), then GPU overwrites movement + fruit consumption from pre-step positions
- Pre-step snapshot/restore: all snake state (Body, LayerOrder, SegmentOpacities, RecentPath, Heading, Moves, LargestLength, Genes, Skin) snapshotted before CPU Step, restored after (resurrecting snakes killed by CPU movement)
- **Fixed `TurnParams` constant buffer**: `snakeCount` was never set (always 0), causing all GPU shader threads to exit early → all-zero output. Added `ZnakeGpuSetTurnParams` to C++ runtime + C# bridge + constant buffer binding at register b0
- **Fixed `GpuSnakeOutCs` struct layout**: matched HLSL `GpuSnakeOut` exactly (field order + types), fixing all-zero GPU output reads (was reading wrong offsets)
- **Fixed `UnpackSnakesOut`**: always regenerates `LayerOrder` to match `Body.Count`, ensures `RecentPath` is non-empty, clamps `LargestLength`/`Energy`/`Stress`/`Motion`/`Speed` for `StateStore.Save` validity
- **Fixed GPU movement shrink bug**: removed `bodyCount--` that shrank snakes by 1 per step; length is now preserved unless growing (`pendingGrowth`)
- **Shader caching**: compiled compute shader cached across `RunTurn` calls (10x speedup, ~33s → ~3s for 12 steps)
- Checkpoint/recovery through StateStore works for GPU runs (validated by `UnpackSnakesOut` invariants passing `StateStore.Save`)

### RTX 2060 benchmarks (commit 32f8a2f)
| Cast | Game Seconds | Wall Time | Steps | Moves | Moves/s | Steps/s | Survival |
|------|-------------|-----------|-------|-------|---------|---------|----------|
| 987  | 10s         | 13s       | 125   | 123,375 | 12,337.5 | 9.6 | 987/987 |
| 3,333 | 4s         | 66s       | 62    | 206,646 | 41,662.5 | 0.94 | 3,333/3,333 |

## Remaining work
1. **Remaining HLSL port**: vine merge/decay, antifruit (eggs/hatching and nested survival replay are CPU-side via `world.Step`)
2. GPU-side vine/antifruit collision (requires vine buffer wiring — previously reverted due to `AccessViolationException` from vine output buffer sizing; fix: size `vineOutBuf` by `world.Snakes.Count` not `world.Vines.Count`)

## Files changed (commit 32f8a2f)
- `screensaver/gpu/SimulationTurns.hlsl` — movement shrink fix, pendingGrowth handling
- `screensaver/gpu/GpuWorld.cs` — `GpuSnakeOutCs` struct layout fix, `UnpackSnakesOut` invariants
- `screensaver/gpu/GpuSimulation.cs` — `TurnParams` P/Invoke + struct, shader caching
- `screensaver/gpu/SimulationRuntime.cpp` — `ZnakeGpuSetTurnParams`, constant buffer binding
- `screensaver/tools/HeadlessShow.cs` — GPU authoritative turn loop, pre-step snapshot/restore, turn params

## How to resume
1. `cd D:/znake-widget-trial/source`
2. `git status` — clean tree (all committed & pushed)
3. `build.ps1 -Test` → PASS 719
4. GPU smoke test: `ZnakeHeadless.exe --simulation-device gpu --gpu-adapter "NVIDIA GeForce RTX 2060" --cast 4 --seconds 1 --square 8 --spawn edge --no-replay --folder <tmp> --seed 20261127 --background <existing-png>`
5. Continue with remaining HLSL port (vine merge/decay, antifruit) or benchmarks at larger scales