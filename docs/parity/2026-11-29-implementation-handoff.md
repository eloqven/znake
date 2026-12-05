# Implementation handoff — Znake backend + performance

Self-contained. A future agent should not need the prior conversation. No code
changes are implemented; this is planning. No commit/push. 

## Read first (in order)

1. `docs/parity/2026-11-29-architecture-decision-record.md` — decision + why.
2. `docs/parity/2026-11-29-incremental-implementation-plan.md` — stages + acceptance.
3. `docs/parity/2026-11-29-cpu-gpu-first-divergence.md` — ledger; established
   facts F1–F10 + architecture facts; rejected hypotheses; uncertainties.
4. `screensaver/tools/parity-first-divergence.ps1` — reproducible parity test.
5. `docs/plans/2026-11-29-0909-feat-znake-complete-gpu-simulation-plan.md` —
   original plan; requirements R1–R6, KTD1–KTD5, U1–U7, acceptance AE1–AE4.
6. `screensaver/World.cs`, `screensaver/Snake.cs`, `screensaver/Ecology.cs`,
   `screensaver/ColorField.cs`, `screensaver/Genes.cs`, `screensaver/StateStore.cs`,
   `screensaver/tests/SimulationParityTests.cs`, `screensaver/gpu/*`.

## Current state

- Branch `feat/znake-control-panel`, HEAD `90507ec`.
- **Uncommitted, preserve:** HY4 cbuffer repair to
  `screensaver/gpu/GpuSimulation.cs`, `screensaver/gpu/SimulationRuntime.cpp`,
  `screensaver/tools/HeadlessShow.cs`. (`ZnakeGpuSetTurnParams`, 64-byte
  `TurnParams`, `vineCount`/`vineShrinkRate`, P/Invoke + `RunTurn`.)
- **Uncommitted, preserve:** DeepSeek `screensaver/tools/parity-first-divergence.ps1`
  and `docs/parity/*`. 
- Other untracked user files preserved; nothing committed/pushed.
- `screensaver/build.ps1 -Test` → `PASS 719 deterministic screensaver checks`.
- `screensaver/gpu/build.ps1` → builds `ZnakeGpuRuntime.dll`. 
- `screensaver/build.ps1 -Headless` → `ZnakeHeadless.exe`.
- Hardware used: NVIDIA GeForce RTX 2060 (D3D11 FP64). Adapter string
  `NVIDIA GeForce RTX 2060`.

## What is verified vs not

**Verified.** CPU↔CPU + GPU↔GPU determinism on cloned checkpoint; CPU↔GPU
**fails at tick 13**; GPU `SimulationBoard` board-layer parity; 719 CPU tests;
cbuffer layout; hardware probe; checkpoint save/recover (not CPU↔GPU). 

**Not verified.** CPU↔GPU full parity; KTD4 numeric parity; ordered
`ChooseHeading` GPU parity; nested replay parity; ecology/antifruit/vine GPU
parity; wall-clock speedup; GPU `computeMs`/`readbackMs` surfaced; GC/profiler;
nested-replay cost share. 

## Concrete defects to not re-litigate (from ledger)

- GPU `SimTurn` has no `Motion >= 1` gate; always `moves+1`, shifts body;
  `o.motion` not advanced; `canReverse=false`; `flicker=0`; raw background;
  no metabolism; `+1.0` placeholder; simplified steering; `opposite` only.
- GPU path runs full CPU `world.Step` then restores only partial state;
  snapshot omits `Motion`/`Speed`/`SprintRemaining`/energy/stress; discards CPU
  movement; CPU still consumes Motion; energy/stress incoherent.
- `Entering = pre.Entering || !Body.All(Contains)` contradicts CPU; not sent to
  shader. `UnpackSnakesOut` regenerates `LayerOrder`/`RecentPath`, clamps
  `Motion`. `LayerOrder` not computed on GPU.
- `SimVineDecay` inert; `g_vines`/`g_vineOut` unbound; `PackVines`/
  `UnpackVinesOut` unused; antifruit flag only; `vineCount`/`vineShrinkRate`
  passed but unused by `SimTurn`.
- `cellOutBuf` computed/written/read back/discarded; snakeOut/fruitOut read
  back twice; `cellOut` size; `computeMs`/`readbackMs` discarded; internal
  readbackMs not host readback. 
- CPU fallback on GPU init (`HeadlessShow.cs:646-651`). `world.Step` always.
- `GpuWorldCodec` uncompiled, not called, no `Unpack`; handoff overstates.
- `SimulationParityTests` CPU-only; no `GpuSimulationTests`.
- CPU `WidgetSquare==0` → per-body-cell `Stamp`; square=8/24 → per-move. 
- Stale `TurnParamsCs` 56→64 comment. `SimulationRuntime.cpp` `ZnakeGpuSetTurnParams`
  updated. 

## Performance hot spots (verify by measurement)

O(N²·L) `IsOccupied`/`SegmentCount`/`HeadLayer`/`Snakes.Find`; `Rgb.Distance`
Oklab `Math.Pow`; per-tick allocation + `GpuWorld`/C++ marshalling; per-cell
`Express`; `ColorField` rebuild + `TintField` + `FadeImprints`; nested
`ReplayStep` `ChooseSurvivingGenes` (up to ~45×3×180 + 4×180); `UpdateFamily`
O(N²); `Stamp`; `ManeuverUnitCost` `Math.Pow(0.4,…)`; GPU readback duplication.
No spatial index in `World`. 

## Measurement constraints

Do not run resource-intensive benchmarks while a separate OpenCode profiling
investigation collects measurements. Minimal low-overhead baseline only. Quiet
machine; check `Get-Process`. Use `docs/parity` perf harness (Stage 0). 
Wall-clock, not sim-time. Document limitations. 

## Build / test commands

```
powershell -NoProfile -ExecutionPolicy Bypass -File D:\znake-widget-trial\source\screensaver\gpu\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File D:\znake-widget-trial\source\screensaver\build.ps1 -Headless
powershell -NoProfile -ExecutionPolicy Bypass -File D:\znake-widget-trial\source\screensaver\build.ps1 -Test
powershell -NoProfile -ExecutionPolicy Bypass -File D:\znake-widget-trial\source\screensaver\tools\parity-first-divergence.ps1
```

## Smallest first step for an implementation agent

**Stage 0 + Stage 1.1.** No semantic change. 
1. Re-run `build.ps1 -Test` + `gpu/build.ps1`; record baseline wall-clock.
2. Add CPU→GPU parity test (currently fails tick 13) — do not weaken.
3. Implement a per-tick occupancy spatial index; verify `IsOccupied`/
   `SegmentCount`/`HeadLayer`/`LandingLayer` identical + ordered mutation
   preserved + RNG unchanged + 719 tests + parity fixtures. 
4. Stop; reassess. 

Do NOT: redesign GPU; enable `SimTurn`; add CPU fallback; weaken `StateStore`;
commit/push; modify OpenCode; run heavy benchmarks during concurrent profiling.
