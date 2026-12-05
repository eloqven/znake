# Incremental implementation plan — Znake backend + performance

Strategy: **CPU-authoritative core + narrow parity-tested hybrid GPU** (ADR
`2026-11-29-architecture-decision-record.md`). No production refactoring is
performed in this assessment; this is a dependency-ordered plan with acceptance
criteria. Each stage is independently verifiable; rollback points are listed.

CPU reference (`World.Step`, `Snake.Advance`, `Ecology`, `SaverRandom`,
`StateStore`) must not change semantics. Preserve extreme genes, mutation,
family, ecology, checkpoint format.

---

## Stage 0 — Baseline, guardrails, verification harness (no semantic change)

Goal: lock correctness + get a trustworthy performance baseline.

- Reuse CPU oracle: `SimulationParityTests` + `StateStore` cloned checkpoints.
- Keep DeepSeek harness `screensaver/tools/parity-first-divergence.ps1`.
- Add a **CPU→GPU per-turn parity test** (none exists) comparing exact ordered
  decisions + identities + integer state + RNG + all state affecting later
  decisions, bitwise where relevant (KTD1). Currently it would fail at tick 13.
- Add a **wall-clock perf harness**: cloned checkpoint, pinned seed, 240x135,
  background, clock, random spawn, identical output cadence, repetition,
  warmup vs steady-state, median; report wall ticks/sec; separate startup;
  separate GPU `computeMs`/`readbackMs` (currently discarded). Low-overhead.
- Capture machine state; **do not run resource-intensive benchmarks while a
  separate OpenCode profiling investigation collects measurements**; use a
  quiet machine; document limitations.

**Acceptance.** `screensaver/build.ps1 -Test` PASS 719; gpu build PASS; headless
build PASS. CPU-to-CPU + CPU→GPU harness runnable; currently CPU→GPU fails
tick 13 (documented). Wall-clock baseline recorded at 4, 987, 3333 (when a
quiet machine is allowed). No semantic diff. **Rollback:** remove harness; no
product change.

**Ranked optimization targets (from evidence; verify by measurement first).**

1. O(N²·L) linear scans (`IsOccupied`, `SegmentCount`, `HeadLayer`,
   `Snakes.Find`, `FindVisibleFruit`) → per-tick spatial index.
2. `Rgb.Distance`/`Oklab` recomputation → cache per immutable `Rgb`; precompute
   field/skin Oklab once per tick.
3. Per-tick allocation / GC → reuse buffers; reduce `ToArray`/`RemoveAll`/
   `Distinct`; `GpuWorld` byte[] + `Marshal` reuse; C++ vector reuse.
4. Per-cell `Express` recomputation (`Stamp`, `ManeuverUnitCost`, `Length13`,
   etc.) → hoist per-snake-per-tick; cache `lengthFactor`.
5. `ColorField` rebuild + `TintField` + `FadeImprints` + `MergeTouchingVines`
   → incremental update if parity holds.
6. Nested survival replay (`ChooseSurvivingGenes`) → profile; memoize `Replay`
   within a call; reuse `SurvivalHabitat`; avoid re-copying; preserve order
   (KTD3). 
7. `UpdateFamily`/`DependentParent` `Snakes.Find` → id→snake map. 
8. **Current GPU overlay duplicated work** (if retained at all): don't run full
   CPU `Step` then discard; don't restore partial state; remove unused cellOut;
   single readback; don't read back twice; `readbackMs`/`computeMs` not
   discarded; `TurnParamsCs` 56→64 comment. (Mostly moot if Stage 1 ships
   without GPU gameplay.)
9. Simulation vs visualization separation: `SampleField`/`TintField`/render
   tints/`ShowLog`/`SaveCheckpoint`/replay cadence; headless batch mode.
10. `GpuWorldCodec` (KTD2) → add `Unpack`, build + test, or remove (currently
    inert). Defer.

---

## Stage 1 — Optimized CPU core (Strategy A); no semantic change

Depends on Stage 0. **Retain** CPU ordered semantics.

Steps (each independently verifiable; ordered by confidence then impact):

1. **Spatial occupancy index.** Build per-tick cell→segments + fruit index;
   implement `IsOccupied`, `SegmentCount`, `HeadLayer`, `LandingLayer`,
   `FindVisibleFruit`, `CanMoveTo`, `FreeFruitCell`, `IsOccupied` via index.
   Preserve ordered mutation (rebuild/repair as snakes move within tick, in
   CPU order). 
2. **Oklab cache.** `Rgb` immutable in field; cache `Oklab` per `Rgb`; precompute
   raw-field Oklab + per-snake skin once per tick. `Rgb.Distance` uses cache.
3. **Allocation reduction.** `active` reuse; `removedSquares` reuse;
   `RemoveAll`→swap; `Keys.ToArray()`→iterate; `Distinct`→stack; field reuse.
4. **Hoist per-tick `Express`.** `night` constant; cache `HasNightBoost`;
   compute `Express(Gene.Imprint,night)`, `ImprintWeight`, `ManeuverUnitCost`
   once. Preserve `usedGenes`/`activeGenes` side effects! `Express` mutates
   `usedGenes`/`ActivateGene`. Caching must preserve gene-activity tracking
   semantics (it affects nothing persisted? `GeneActivity` used for rendering;
   verify). 
5. **Incremental `ColorField`.** rebuild only changed cells; preserve `previous`
   for `Flicker`. Only if bitwise parity holds. 
6. **Nested-replay efficiency.** measure; memoize `Replay` per
   (genome,seed,birthLength,night,grid) within a `ChooseSurvivingGenes` call;
   reuse `SurvivalHabitat`; preserve exact ordering + RNG. 
7. **SIMD / safe parallelism.** Only for order-preserving reads (e.g., Oklab
   precompute, field construction, candidate *color* computation with pre-drawn
   RNG). Do NOT parallelize ordered mutation. 

**Acceptance (each step).** `build.ps1 -Test` PASS; bitwise-identical CPU
output vs current reference on all `SimulationParityTests` fixtures +
fruit-contention + hatch + death/vine + wrap + unusual-genes + resume + 987 +
3333; checkpoint round-trip; no `RandomState` change. Measured wall-clock
improvement vs Stage-0 baseline. **No semantic diff.** **Rollback:** revert
step; reference build retained. 

---

## Stage 2 — Narrow hybrid GPU acceleration (Strategy B); CPU authoritative

Depends on Stage 1 + parity. No silent CPU fallback.

1. **Retain + harden native bridge** `GpuSimulation` + `SimulationRuntime.cpp`;
   preserve HY4 64-byte cbuffer; versioned ABI; explicit device errors; no
   `simulationDevice="cpu"` fallback. 
2. **Keep parity-verified `SimulationBoard`.** Use GPU board layers / occupancy
   for read-only queries OR `IsOccupied`. 
3. **(If measured) read-only scoring batch.** Parallelize `ChooseHeading`
   *scoring* across candidates/snakes producing scores; **CPU** performs ordered
   selection, tie-breaking, **RNG draws in original order**, and all ordered
   mutation. Re-evaluate stale inputs before committing (KTD3). 
4. **Remove duplicate/unused work.** cellOut; double readback; surface
   `computeMs`/`readbackMs`. 
5. **(If needed) persistent GPU state.** Complete `GpuWorldCodec` (`Unpack`,
   build, test) KTD2; stage output; commit only completed turns (KTD5). 
6. **Do NOT use `SimTurn` as authoritative.** Remove the current overlay OR
   keep behind a parity gate that is off by default. 

**Acceptance.** CPU→GPU parity harness PASSES (was failing tick 13); no CPU
fallback; no CPU play-through; hybrid output identical to CPU-only; measured
wall-clock win at 987 & 3333 OR honest "no win"; GPU `computeMs`/`readbackMs`
reported; no extra correctness risk. **Rollback:** disable GPU stage; CPU-only
Stage-1 remains correct. 

---

## Stage 3 — (Deferred, requires authorization) Complete GPU-authoritative (C)

Only if Stage 1+2 insufficient. Original U2–U6 + KTD1–KTD5 + KTD4 numeric
proof + nested replay + ordered mutation + persistent codec + recovery. **Not
scheduled.** 

---

## Component classification

**Retain.** `World.Step`/`Advance`; `Snake.Advance`/`MoveAndSample`/
`ChooseHeading`; `Ecology.*`; `SaverRandom` (Mulberry32); `Genome`; `ColorField`;
`SimulationMath.hlsli`; `SimulationTurns.hlsl` skeleton; `SimulationProbe`;
native D3D11 bridge; shader cache; D3D11 timing queries; `StateStore` + `Valid`
checks; `SimulationParityTests`; `SimulationBoard.VerifyCheckpoint`;
`parity-first-divergence.ps1`; HY4 cbuffer repair. **Retain `World.ReplayStep`.**

**Repair.** CPU hot paths (index/cache/allocation/hoist/incremental/field) no
semantic change; `Rgb.Distance`; `TurnParamsCs` comment; `GpuWorldCodec` build;
duplicate readback; `computeMs`/`readbackMs` plumbing; `GpuWorldCodec.Unpack`. 

**Replace.** Current GPU-authoritative `SimTurn` overlay + `UnpackSnakesOut`
normalization + `Entering` override + partial `UnpackFruitOut`; CPU `SimTurn`
movement; silent CPU fallback; simplified `ChooseTarget`/`ScoreSurroundings`
(replace only if pursuing C; otherwise leave unused). 

**Defer.** `SimVineDecay` + `PackVines`/`UnpackVinesOut`; GPU antifruit effect;
GPU metabolism/growth/ecology; GPU nested replay; `GpuWorldCodec` (until Stage
2.5); `GpuSimulationTests` (until parity); `SimulationBoard` extensions; any
Stage 3 work; CPU-reference changes. 

---

## Regression & parity tests (per stage)

- `screensaver/build.ps1 -Test` (719) after every change.
- CPU→CPU + CPU save/resume (`SimulationParityTests`).
- New CPU→GPU per-turn parity (ordered decisions, RNG, integer + bitwise).
- Fruit contention (AE1); egg hatch ordering (AE2); CPU↔GPU resume (AE3);
  device-loss/init-failure recovery (AE4).
- Same-turn births/deaths/fruit; death/vine-merge survival replay; split;
  layered fall; wrap/no-wrap; `BrowserBerry` paths; extreme finite genes;
  `FruitGrowthOpacity` >100%; legacy checkpoint; overlapping layers; large IDs;
  zero population; off-board bodies; capacity growth.
- Checkpoint `StateStore` validation; no weakening.
- No `CpuFallback` / no CPU play-through test.

## Performance verification (per stage)

Follow original U7/R6 + ledger. Wall-clock ticks/sec (not sim-seconds/moves/
GPU util). Cloned checkpoints; pinned seed; grid/background; clock; identical
cadence; 4 + 987 + 3333; random spawn; 240x135; repetition; warmup vs steady;
median; startup separate; GPU `computeMs` + `readbackMs`; disjoint samples;
record driver/adapter/settings. **Do not run resource-intensive benchmarks
while a separate OpenCode profiling investigation collects measurements.**
Document measurement limitations. Compare against Stage-0 baseline. 

## Rollback points

- Each Stage-1 step revertable; reference build retained. 
- Stage 2 revertable to CPU-only Stage-1. 
- Keep `StateStore` last-committed checkpoint; no partial-save on GPU failure
  (KTD5). 
- No commits made in this assessment; nothing to roll back in repo. 

## Self-contained handoff

See `docs/parity/2026-11-29-implementation-handoff.md`.
