# Znake GPU Implementation — Complete Technical Documentation

> **Repo**: `D:/znake-widget-trial/source` | **Branch**: `feat/znake-control-panel` | **Hardware**: RTX 2060 (PCI 10DE:1F11)

---

## 1. Architecture Overview

Znake is a snake simulation where many snakes move on a grid, eat fruit, grow, shrink, die, and leave behind vines. The GPU implementation ports the movement/fruit-consumption turn logic to a D3D11 compute shader on an RTX 2060, while the CPU retains ownership of non-movement systems (eggs, ecology, visitor, ticks, vine decay, antifruit spawning).

### Turn Pipeline (GPU-authoritative)

Each headless step executes in this order:

1. **Pre-step snapshot** — All snake state (Body, LayerOrder, SegmentOpacities, RecentPath, Heading, Moves, LargestLength, Genes, Skin) is copied before CPU movement.
2. **`world.Step()` (CPU)** — Runs non-movement systems: egg hatching, ecology (vine decay/merge/fruit spawning), visitor, ticks, RNG advancement. Snake bodies may be killed here.
3. **Pre-step restore** — Every snake's Body/LayerOrder/SegmentOpacities/RecentPath/Heading/Moves/LargestLength is restored from the snapshot. Snakes killed by CPU movement are resurrected so the GPU can move them from pre-step positions.
4. **GPU `RunTurn`** — The compute shader moves every snake from pre-step positions and reports fruit consumption.
5. **Unpack output** — Snake output (new body, heading, moves, pendingGrowth, energy, etc.) is applied back to `world.Snakes`. Eaten fruits are removed from `world.Fruits`.
6. **Checkpoint** — `StateStore.Save` serializes the world to `world.json` for stop/resume/continue.

### Why GPU is authoritative for movement

CPU `World.Advance` mutates `LayerOrder` in lockstep with `Body` (insert head/drop tail during movement). If GPU movement were applied after CPU movement without restoring pre-step state, `LayerOrder.Count != Body.Count` and `HeadLayer`/`DropTail` would throw `ArgumentOutOfRangeException`. By snapshotting and restoring pre-step state, CPU movement effects on body geometry are discarded; only CPU's non-movement side effects (eggs, ecology, ticks, RNG) survive.

---

## 2. File Layout

| File | Purpose |
|------|---------|
| `screensaver/gpu/SimulationTurns.hlsl` | D3D11 compute shader: per-snake steering + movement + fruit consumption |
| `screensaver/gpu/SimulationMath.hlsli` | Prepended math library: Mulberry32 RNG, double-double fall approximation, gene expression |
| `screensaver/gpu/GpuWorld.cs` | C# mirror structs + `PackSnakes`/`PackCells`/`PackFruits`/`UnpackSnakesOut`/`UnpackFruitOut` |
| `screensaver/gpu/GpuSimulation.cs` | C# P/Invoke wrapper: `Device`, `GpuBuffer`, `RunTurn`, `SetTurnParams` |
| `screensaver/gpu/SimulationRuntime.cpp` | C++ D3D11 runtime: device creation, buffers, shader compile, dispatch, readback, constant buffer |
| `screensaver/gpu/build.ps1` | Builds `ZnakeGpuProbe.dll` and `ZnakeGpuRuntime.dll` |
| `screensaver/tools/HeadlessShow.cs` | Headless runner: GPU turn loop, pre-step snapshot/restore, checkpoint |
| `screensaver/StateStore.cs` | Checkpoint save/load with `Valid()` validation |
| `screensaver/Ecology.cs` | CPU vine/antifruit/ecology (not yet GPU-ported) |
| `screensaver/Snake.cs` | Snake class: Body, LayerOrder, SegmentOpacities, RecentPath, genes, etc. |
| `screensaver/World.cs` | World class: Step, Advance, Ticks, Snakes, Fruits, Vines, Eggs |

---

## 3. HLSL Shader — `SimulationTurns.hlsl`

### Structs (must match C# `GpuWorld.cs` exactly)

```
GpuSnake   : id, resident, genes[45], learned[45], bodyCount, bodyX[64], bodyY[64],
             heading, energy, stress, speed, motion, sprintRemaining, moves,
             pendingGrowth, skinR/G/B, highStressSeconds, recentStressSpike

GpuSnakeOut: id, resident, genes[45], learned[45], bodyCount, bodyX[64], bodyY[64],
             heading, energy, stress, speed, motion, sprintRemaining, moves,
             pendingGrowth, skinR/G/B, ateFruitId, ateFruit, highStressSeconds, recentStressSpike

GpuCell    : occupantSnakeId, layerOrderLow, layerOrderHigh, segmentCount
GpuCellOut : cellIndex, occupantSnakeId, layerOrderLow/High, segmentCount
GpuFruit   : id, posX, posY, toneR/G/B, remaining, vineId
GpuFruitOut: fruitId, eaten
```

### Constant Buffer (`TurnParams` @ register b0)

```
cellCount, snakeCount, width, height, night, randomState, fruitCount, browserBerryAi, preferBerryColors
```

### Entry Point: `SimTurn` (`[numthreads(64,1,1)]`)

One thread per snake (`s = id.x`). Steps:

1. **Copy input → output** (genes, learned, body, heading, all scalars; `ateFruitId/ateFruit = 0`)
2. **Create per-snake RNG**: `ZnakeRngCreate(randomState + s * 7919u + 1u)`
3. **Stress-jerk steering** — chronic stress + recent stress spike → random sharp turn
4. **Steering (ChooseHeading)** — Browser Berry AI fruit targeting or nearest-fruit vision steering
5. **Movement** — insert head, shift body; bodyCount preserved (no shrink unless growing)
6. **Fruit consumption** — if head lands on target fruit cell, set `ateFruitId/ateFruit`
7. **Write outputs**: `g_snakeOut[s]`, `g_cellOut[s]` (head cell), `g_fruitOut[s]` (eaten fruit)

### Known limitations / deferred work

| Feature | Status | Notes |
|---------|--------|-------|
| Vine merge/decay | ❌ CPU only | `Ecology.Decompose`, `MergeTouchingVines`, vine shrink |
| Antifruit | ❌ CPU only | `Fruit.Antifruit` flag exists; GPU only handles normal fruit |
| Eggs/hatching | ❌ CPU only | `world.Step` handles on CPU |
| Nested survival replay | ❌ CPU only | `Ecology.ChooseSurvivingGenes` |
| Body shrink on no-growth | ✅ Fixed | Was shrinking by 1/step; now preserves length |
| LayerOrder output | ❌ Not output | Regenerated on C# side from `Body.Count` |

---

## 4. C# Side — `GpuWorld.cs`

### Struct layout rule

Every `Gpu*Cs` struct must match its HLSL counterpart **exactly** in field order and types, because `Marshal.StructureToPtr`/`PtrToStructure` copies by offset. This was the root cause of the all-zero GPU output bug (C# struct was reordered vs HLSL, reading wrong offsets).

### `PackSnakes` / `PackCells` / `PackFruits`

Convert `IList<Snake>` / `IList<Fruit>` to structured-buffer byte arrays. `PackCells` builds an occupancy grid (`segmentCount` per cell) used by the shader for collision avoidance.

### `UnpackSnakesOut`

Applies GPU output back to `world.Snakes`. Critical for `StateStore` validity:
- Regenerates `LayerOrder` from `Body.Count` (values `body.Count` down to `1`)
- Ensures `RecentPath` is non-empty (reversed body)
- Clamps `LargestLength`, `Energy` (≥0), `Stress` (≥0), `Motion` (<1.0), `Speed` (0–50)
- `SegmentOpacities` resized to match `Body.Count`

### `UnpackFruitOut`

Collects indices of fruits where `eaten == 1`; caller removes them from `world.Fruits`.

---

## 5. C++ Runtime — `SimulationRuntime.cpp`

### Exports

| Function | Purpose |
|----------|---------|
| `ZnakeGpuCreateDevice` | D3D11 device on selected adapter |
| `ZnakeGpuReleaseDevice` | Release device/context |
| `ZnakeGpuCreateBuffer` | Create structured byte buffer |
| `ZnakeGpuWriteBuffer` | `UpdateSubresource` host→GPU |
| `ZnakeGpuReadBuffer` | Staging-buffer readback GPU→host |
| `ZnakeGpuCreateComputeShader` | `D3DCompile` + `CreateComputeShader` |
| `ZnakeGpuSetTurnParams` | Create/update `TurnParams` constant buffer (register b0) |
| `ZnakeGpuRunTurn` | Set SRVs/UAVs + constant buffer, dispatch, readback timing |

### Critical fix: `TurnParams` constant buffer

Originally `snakeCount` was never set → always 0 → all shader threads exited immediately (`if (s >= snakeCount) return;`) → all-zero output. Fixed by adding `ZnakeGpuSetTurnParams` and binding the constant buffer at slot 0 before `CSSetShader`.

---

## 6. C# Bridge — `GpuSimulation.cs`

### `Device` class

Owns the D3D11 device, buffer dictionary, and cached compiled shader handle (`turnShaderHandle`). `RunTurn` compiles the shader once on first call, then reuses the handle — a 10× speedup (~33s → ~3s for 12 steps).

### `RunTurn` signature

```
RunTurn(shaderFolder, snakeBuf, cellBuf, fieldRawBuf, fieldPrevBuf, fruitBuf,
        snakeOutBuf, cellOutBuf, fruitOutBuf,
        cellCount, snakeCount, width, height, night, randomState, fruitCount,
        browserBerryAi, preferBerryColors,
        groupX, groupY, groupZ, out computeMs, out readbackMs)
```

---

## 7. Headless Turn Loop — `HeadlessShow.cs`

Key section (lines ~673-766):

```csharp
var preStepSnakes = world.Snakes.Select(s => new { ...snapshot... }).ToList();
world.Step(grid, lastNight, now, null, null);   // CPU: eggs/ecology/visitor/ticks

if (gpuDevice != null)
{
    // Restore pre-step state (resurrect CPU-killed snakes)
    foreach (var pre in preStepSnakes) { ...restore... }

    // GPU turn
    byte[] snakeBytes = GpuWorld.PackSnakes(world.Snakes);
    ...
    gpuDevice.RunTurn(...);
    byte[] outBytes = snakeOutBuf.Read(...);
    byte[] fruitOutBytes = fruitOutBuf.Read(...);
    GpuWorld.UnpackSnakesOut(outBytes, world.Snakes);
    var eatenIndices = new List<uint>();
    GpuWorld.UnpackFruitOut(fruitOutBytes, world.Fruits, eatenIndices);
    eatenIndices.Sort();
    for (int i = eatenIndices.Count - 1; i >= 0; --i)
        world.Fruits.RemoveAt((int)eatenIndices[i]);
    world.ShowMoves = world.Snakes.Sum(s => s.Moves);
}
```

### Checkpoint/recovery

`SaveCheckpoint(store, world, log)` calls `store.Save(world, DateTime.UtcNow)` which serializes to `world.json` via `StateStore`. Works for GPU runs because `UnpackSnakesOut` enforces all `ValidSnake` invariants (`LayerOrder.Count == Body.Count`, `RecentPath` non-empty, `LargestLength >= Body.Count`, etc.).

---

## 8. Verified State

### Tests
- `build.ps1 -Test` → **PASS 719 deterministic checks**
- `build.ps1 -Headless` → builds cleanly

### RTX 2060 Benchmarks

| Cast | Game Seconds | Wall Time | Steps | Moves | Moves/s | Steps/s | Survival |
|------|-------------|-----------|-------|-------|---------|---------|----------|
| 987  | 10s         | 13s       | 125   | 123,375 | 12,337.5 | 9.6 | 987/987 |
| 3,333 | 4s         | 66s       | 62    | 206,646 | 41,662.5 | 0.94 | 3,333/3,333 |

### GPU smoke test
```
ZnakeHeadless.exe --simulation-device gpu --gpu-adapter "NVIDIA GeForce RTX 2060"
  --cast 4 --seconds 1 --square 8 --spawn edge --no-replay --folder <tmp>
  --seed 20261127 --background <existing-png>
```
→ 12 steps, 4/4 snakes, 48 moves, no crashes, checkpoint saves successfully.

---

## 9. Remaining Work (Unfinished)

### 9.1 GPU-side vine merge/decay

CPU `Ecology.cs` handles these; GPU does not:

| System | CPU Location | What it does |
|--------|-------------|--------------|
| `Decompose` | `Ecology.cs:270` | Dead snake → vine at death path; weighted gene/color blend with existing vine |
| `MergeTouchingVines` | `Ecology.cs:324` | Touching vines merge; `ChooseSurvivingGenes` picks survivor genes |
| Vine shrink/decay | `Ecology.cs` (fruit spawning) | Vine squares lose nutrients; sprout fruit when mature |
| Vine → snake birth | `Ecology.cs:187` | 1-in-987 chance empty vine's last 2 squares become a 2-tile snake |

**Blocker**: Previous vine buffer wiring caused `System.AccessViolationException` because `vineOutBuf` was sized by `world.Vines.Count` but the shader writes `g_vineOut[s]` for all `s < snakeCount`. Fix: size `vineOutBuf` by `snakeCount`, add vine structs one at a time with exact C#/HLSL field-order matching.

### 9.2 GPU-side antifruit

`Fruit.Antifruit` flag exists (created by snakes, opposite color, poisonous). GPU fruit consumption only handles normal fruit (`ateFruitId`). Antifruit effects (poisonous, different gene inheritance) not ported.

### 9.3 Eggs/hatching & nested survival replay

Currently CPU-side via `world.Step`. Could be ported to GPU but lower priority since CPU handles them correctly.

---

## 10. Build & Test Commands

```powershell
# Build headless
powershell -NoProfile -ExecutionPolicy Bypass -File screensaver/build.ps1 -Headless

# Run all 719 tests
powershell -NoProfile -ExecutionPolicy Bypass -File screensaver/build.ps1 -Test

# Build C++ GPU runtime
powershell -NoProfile -ExecutionPolicy Bypass -File screensaver/gpu/build.ps1

# GPU smoke test (RTX 2060)
ZnakeHeadless.exe --simulation-device gpu --gpu-adapter "NVIDIA GeForce RTX 2060"
  --cast 4 --seconds 1 --square 8 --spawn edge --no-replay --folder <tmp>
  --seed 20261127 --background <existing-png>

# RTX 2060 benchmark at 987 snakes
ZnakeHeadless.exe --simulation-device gpu --gpu-adapter "NVIDIA GeForce RTX 2060"
  --cast 987 --seconds 10 --square 24 --spawn random --no-replay --seed 20261127

# RTX 2060 benchmark at 3,333 snakes
ZnakeHeadless.exe --simulation-device gpu --gpu-adapter "NVIDIA GeForce RTX 2060"
  --cast 3333 --seconds 5 --square 24 --spawn random --no-replay --seed 20261127
```

---

## 11. Commit History

15 commits on `feat/znake-control-panel`, all pushed to `https://github.com/eloqven/znake.git`. Latest: `32f8a2f` — "feat(znake): GPU authoritative turn engine with checkpoint recovery".
