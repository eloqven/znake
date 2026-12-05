# Znake CPU/GPU first-divergence ledger

Date: 2026-11-29
Branch: `feat/znake-control-panel`
HEAD: `90507ec` (branch HEAD at investigation time; not a merge claim) plus the uncommitted constant-buffer repair to
`screensaver/gpu/GpuSimulation.cs`, `screensaver/gpu/SimulationRuntime.cpp`,
`screensaver/tools/HeadlessShow.cs`.
Hardware: NVIDIA GeForce RTX 2060.
Status: investigation complete; **no corrective code implemented, nothing committed or pushed.**
Last updated: 2026-11-30 (ce-compound: added the transferable parity-gating practice).

## Objective

Find the exact first tick, phase, entity, field and gameplay decision where the
GPU-authoritative turn path diverges from the CPU reference, and trace it to its
earliest demonstrable cause.

## Experiment design

The existing headless runner can resume from a checkpoint. That gives a
byte-identical starting state without touching simulation code:

1. Produce one CPU reference checkpoint.
2. Clone the checkpoint folder twice (hashes verified equal).
3. Resume one backend for exactly one additional tick (`--seconds = (t+1)*0.08`).
4. Diff the resulting `world.json` objects.
5. For the next tick, use the CPU result as the new common reference so GPU
   divergence cannot compound.

This is implemented in `screensaver/tools/parity-first-divergence.ps1` (new,
untracked, diagnostic only).

## Established facts

### F1. Both backends are deterministic from a cloned checkpoint

- CPU resumed twice from the same clone: **0 differing world fields**.
- GPU resumed twice from the same clone: **0 differing world fields**.

Evidence: `cpu1` vs `cpu1b` and `gpu1` vs `gpu1b`, recursive JSON diff over
`world`, `savedUtcTicks` excluded.

### F2. First divergence is the first tick after the reference checkpoint

Reference: CPU run `--cast 4 --seconds 0.96 --square 8 --spawn edge --seed 20261127`
(Ticks 12, ShowMoves 4, RandomState 3013675583).

At Ticks 12 -> 13:

| field | CPU | GPU |
|---|---|---|
| Ticks | 13 | 13 |
| RandomState | 2317898716 | **2317898716** |
| ShowMoves | 4 | **8** |
| snake 1 head | (239,26) | (238,26) |
| snake 2 head | (0,97) | (1,97) |
| snake 3 head | (239,8) | (238,8) |
| snake 4 head | (0,27) | (1,27) |

RNG state is identical. Energy, stress, genes, fruits, vines, eggs and imprints
are identical. The only differing fields are movement-derived: `Body`,
`Moves`, `RecentPath`, `LayerOrder`, `Entering`, `ShowMoves`, plus the
downstream log byte offset.

Harness output:

```
t=13: CPU moves=4 rng=2317898716 | GPU moves=8 rng=2317898716 | diffs=56
FIRST DIVERGENCE at tick 13
```

### F3. The CPU correctly declines to move; it is not stalled

`World.StepSeconds = 0.08`. `Snake.MoveAndSample` accumulates
`Motion += max(Speed, drive) * seconds` and only executes the movement loop
`while (Motion >= 1)`.

At the reference checkpoint (`Snake.cs:552,562`):

| snake | Motion | Speed | Motion + Speed*0.08 | decision |
|---|---|---|---|---|
| 1 | 0.365095 | 1.541967 | 0.488453 | no move |
| 2 | 0.341671 | 1.494648 | 0.461243 | no move |
| 3 | 0.487800 | 1.872924 | 0.637634 | no move |
| 4 | 0.323774 | 1.456290 | 0.440277 | no move |

CPU snakes do move later, roughly every 5-6 ticks: snake 3 first moves at tick 16,
snakes 1/2/4 at tick 18. So the CPU movement system is functioning normally.

### F4. The GPU shader moves unconditionally

`SimulationTurns.hlsl:420-465` (`SimTurn`) does not read `motion`, `speed`,
`seconds`, `sprintRemaining` or `entering`. It always:

- increments `o.moves = snake.moves + 1u` (`:432`);
- inserts a new head and shifts the body (`:434-444`);
- copies `o.motion = snake.motion` unchanged (`:267`);
- copies energy/stress unchanged (`:264-265`), adding only a `+1.0` placeholder
  on fruit consumption (`:455`).

Therefore every dispatch is one forced cell of movement per snake. The host
dispatches every tick (`HeadlessShow.cs:755`). 12 ticks x 4 snakes = 48 GPU moves,
matching the earlier fresh-run observation.

**Earliest demonstrable cause of the first divergence:** the GPU movement path
has no equivalent of the CPU `Motion >= 1` gate.

### F5. The pre-step snapshot cannot support a correct gate

The snapshot (`HeadlessShow.cs:687-701`) saves Body, LayerOrder,
SegmentOpacities, RecentPath, Heading, Moves, LargestLength, Entering, Genes and
Skin. It does **not** save Motion, Speed, SprintRemaining, Energy or Stress.
The full CPU `world.Step` runs first (`:703`) and consumes the motion unit before
the overlay. At tick 16, CPU snake 3 moved and its Motion dropped to ~0.085; the
shader therefore receives the already-consumed value. A gate added to the shader
alone would skip the snake CPU just moved. A correct overlay would also need to
snapshot/restore the full movement state and suppress the CPU movement side
effects.

### F6. Restore forces `Entering = true`, diverging from CPU semantics

`HeadlessShow.cs:719,733`:

```
s.Entering = pre.Entering || !s.Body.All(world.Contains);
```

CPU semantics (`Snake.cs:682`): a non-resident snake clears `Entering` as soon as
its head is inside the field, even if its tail is still outside. The reference
snakes 2/3/4 have heads inside and tails outside with `Entering = false`.
The restore forces them to `true` on every GPU tick. `Entering` is not part of
`GpuSnakeCs`, so this does not drive the shader; it is a persisted-state
divergence and can affect later CPU phases (e.g. egg laying).

### F7. `UnpackSnakesOut` normalizes state the GPU never computed

`GpuWorld.cs:263-313`:

- regenerates `LayerOrder` as `[bodyCount..1]` instead of preserving the CPU
  layer order;
- replaces `RecentPath` with the reversed body;
- clamps `Motion` to `0.99` if `>= 1`.

These are unconditional rewrites, so they would diverge even on a tick with no
movement. At tick 13, GPU `LayerOrder` becomes `[3,2,1]` etc. while CPU keeps
`[18,3,2]` etc.

### F8. A second, independent divergence appears when both backends move

From a common CPU checkpoint at tick 15, run one tick each. CPU snake 3 moves
first at tick 16:

| field | CPU | GPU |
|---|---|---|
| snake 3 Heading | 1 (north) | 2 (west) |
| snake 3 head | (239,9) | (238,8) |
| snake 3 Energy | 0 | 0 |
| snake 3 Stress | 0.0935450199748555 | 0.0935450199748555 |

Harness: `-BaseSteps 15 -ProbeTicks 1` ->
`t=16: CPU moves=5 ... GPU moves=8 ... diffs=50`, including
`.Snakes[2].Heading : CPU=1 GPU=2`.

The GPU steering port is not equivalent to CPU `ChooseHeading`
(`Snake.cs:843-921`). Missing or different:

- flicker term (`field.Flicker`; GPU hardcodes `flicker = 0`);
- `SensitiveChannels` filtering (GPU uses raw RGB);
- the live `world.Field` (GPU packs the static background `grid`);
- night-aware gene expression (`Express(...)`; GPU uses raw gene values);
- repellent-fruit scoring (GPU has none);
- nest-return steering (GPU has none);
- `canReverse` / MovementDrive (GPU hardcodes `false`);
- habitat jump/layer costs (GPU hardcodes `jumpHeight = 0`);
- RNG stream: CPU uses the global `SaverRandom` in candidate order; GPU uses
  `ZnakeRngCreate(randomState + s*7919 + 1)` per snake.

### F9. The overlay produces a state no single simulation could produce

At tick 16 the CPU phase moved snake 3 north and charged the corresponding
energy/stress. The restore discarded that body, then the GPU moved it west.
Result: body/heading are the GPU decision, while energy/stress are the CPU
decision for a different move. At tick 13 the CPU charged nothing and the GPU
moved anyway, so GPU movement is free.

### F10. Scope of the fixture

The fixture has no fruits, vines, eggs or imprints at ticks 12-16, so fruit
consumption, antifruit, vine decay and egg hatching are not exercised by this
first-divergence result. They remain untested for parity.

## Rejected hypotheses

- **Constant-buffer mismatch caused the divergence.** The HY4 repair is intact and
  necessary; after it, RNG matches and the divergence is fully explained by the
  movement gate. The cbuffer was a real earlier defect, not the current cause.
- **CPU snakes are stuck, dead, or not simulating.** They accumulate Motion and
  move at ticks 16/18 exactly as the gate predicts.
- **RNG divergence causes the first mismatch.** RandomState is identical at
  tick 13.
- **The `Entering` patch is the movement cause.** It is a real persisted-state
  divergence, but `Entering` is not sent to the shader, so it does not cause the
  tick-13 movement difference.
- **A successful smoke test or checkpoint save proves parity.** Both passed while
  the backends were already divergent.

## Unresolved questions

- Whether the GPU steering can be made bit-exact with CPU `ChooseHeading` without
  porting the full field/sense/learning pipeline. Not answerable without a
  corrective implementation.
- Whether fruit/antifruit/vine/egg parity holds. Not exercised by this fixture.
- Whether the CPU-phase movement side effects (energy, stress, ecology, arrivals)
  can be reconciled with a GPU movement decision at all in the overlay model.
- Wall-clock performance was not measured; the earlier "moves/s" figures are
  simulated-time rates (`HeadlessShow.cs:778`).

## Classification

- **Retain:** native D3D11 bridge, buffer/shader lifecycle, shader caching,
  struct layout repair, deterministic checkpoint/resume.
- **Repair (already done, uncommitted):** constant-buffer layout.
- **Reimplement (requires authorization):** GPU-authoritative movement. The
  overlay is missing the Motion gate, the movement-state snapshot, faithful
  steering, ordered collisions, growth/tail rules, metabolism, and fruit effects.
- **Defer:** vine/antifruit dispatch, nested replay, wall-clock benchmarking.

## Smallest justified corrective approach (not implemented)

1. **Do not treat the GPU overlay as parity-preserving.** It is not.
2. If the goal is CPU/GPU equivalence now, the smallest correct change is to stop
   using the GPU movement result as authoritative (keep CPU authoritative, keep
   the GPU path as a diagnostic) until a complete port exists. This changes the
   feature's role and needs authorization.
3. If the goal is to continue the GPU port, the minimum work is:
   - snapshot/restore Motion, Speed and SprintRemaining (and the movement-derived
     energy/stress/ecology effects) so the CPU phase cannot consume them;
   - accumulate `motion += max(speed, drive) * seconds` in the shader and gate the
     move on `motion >= 1`;
   - port `ChooseHeading` faithfully (live field, flicker, sensitivity,
     repellent, nest, canReverse, jump/layer costs) and match the RNG stream;
   - resolve collisions in the same order as CPU;
   - port growth, tail rules, metabolism and fruit/antifruit effects;
   - add a per-tick parity assertion to the test suite.
   A gate alone removes the tick-13 symptom but leaves the tick-16 steering
   divergence, so it must not be reported as a fix.
4. Replace the `Entering` override with CPU-equivalent semantics rather than
   suppressing validation. `UnpackSnakesOut` must stop regenerating LayerOrder /
   RecentPath / Motion unless the GPU actually computes them.

## Reproduction

```
powershell -NoProfile -ExecutionPolicy Bypass -File ^
  D:\znake-widget-trial\source\screensaver\tools\parity-first-divergence.ps1
```

Expected current result: `FIRST DIVERGENCE at tick 13`, exit code 1.

Steering probe:

```
powershell -NoProfile -ExecutionPolicy Bypass -File ^
  D:\znake-widget-trial\source\screensaver\tools\parity-first-divergence.ps1 ^
  -BaseSteps 15 -ProbeTicks 1 ^
  -WorkRoot C:\Users\and_v\AppData\Local\Temp\opencode\parity-harness-steer
```

Expected current result: `.Snakes[2].Heading : CPU=1 GPU=2`, exit code 1.

Build prerequisites (unchanged, already passing):

```
powershell -File D:\znake-widget-trial\source\screensaver\gpu\build.ps1
powershell -File D:\znake-widget-trial\source\screensaver\build.ps1 -Headless
powershell -File D:\znake-widget-trial\source\screensaver\build.ps1 -Test
```

---

## Architecture assessment (this session)

Decision: adopt a **CPU-authoritative core with a narrow, parity-tested hybrid
GPU acceleration layer** (Strategies A + B), not complete GPU-authoritative
reimplementation as the first step. See ADR
`2026-11-29-architecture-decision-record.md` and plan
`2026-11-29-incremental-implementation-plan.md`. CPU remains the behavioral
reference; the current `SimTurn` overlay is not parity-preserving.

### Newly confirmed facts (evidence in-session)

- `World.IsOccupied`, `World.SegmentCount`, `World.HeadLayer`, and
  `Snakes.Find` are linear scans. `ChooseHeading` calls `IsOccupied` /
  `LandingLayer` / `JumpHeight` per candidate -> O(N*L) per query, O(N^2*L)
  per tick. No spatial index in `World`. (The GPU `SimulationBoard` computes
  occupancy but the CPU does not.)
- `Rgb.Distance` recomputes `Oklab()` for both operands on every call:
  per color, 3 `Math.Pow(x,1/3)` + 3 `Math.Pow(x,2.4)`. Used in `ChooseHeading`,
  `SenseBody`, `LightResponse.Sense`, `Flicker`, `Ecology`. No caching.
- `Genome.Express` is cheap, but `snake.Express(Gene.Imprint, night)` is
  recomputed per `Stamp` cell; `night` is constant per tick.
- `World.Advance` allocates `Snakes.ToArray()`; `Ecology.Advance` allocates
  `removedSquares`, `RemoveAll`, `Fruits.RemoveAll`; `FadeImprints` allocates
  `Keys.ToArray()`; `GpuWorld` allocates `byte[]` + `Marshal.AllocHGlobal` +
  `Marshal.Copy` per buffer per tick; `SimulationRuntime` allocates
  `std::vector<uint8_t>` per readback.
- `SampleField` rebuilds `ColorField`, reapplies `Imprints`, `TintField` each
  tick; `MergeTouchingVines` runs when `!VineContactsChecked`.
- `Ecology.ChooseSurvivingGenes` (vine merge / death) runs, per differing gene,
  up to 3 nested `World.ReplayStep` loops (180 steps, 18x10) via
  `SurvivalHabitat.Replay`, plus 4 extra for `Gene.Length13`; allocates
  `World` per `Replay`, `ColorGrid.Uniform` x2 per `SurvivalHabitat`, genome
  copies. Sequential. `ReplayStep` runs full `Snake.Advance`. (Original plan
  KTD3: nested survival continuations must stay on-device/ordered.)
- CPU movement itself is already ordered single-thread: `active = Snakes.ToArray()`
  snapshot, one `SaverRandom`, effects visible to later snakes (AE1/KTD1).
- **Current GPU path has a CPU fallback.** `HeadlessShow.cs:646-651` on GPU
  init failure prints "GPU init failed, falling back to CPU" and sets
  `simulationDevice="cpu"`. Conflicts with "no silent CPU fallbacks" /
  "no CPU play-through" (it's stderr-logged but still a fallback). `world.Step`
  always runs on CPU first.
- **Duplicate/unused GPU readback.** `SimulationRuntime.cpp:436-446` reads back
  snakeOut, cellOut, fruitOut (`readbackMs = r1+r2+r3`); cellOut is discarded;
  snakeOut/fruitOut are read back again by host `GpuBuffer.Read`. cellOutBuf is
  allocated and unused. `computeMs`/`readbackMs` are returned but ignored
  (`HeadlessShow.cs`). Timing is measured, not surfaced.
- **`SimTurn` also omits metabolism/growth/fruit effects** beyond `+1.0`
  placeholder; `o.energy`/`o.stress` copied unchanged; no `Motion` update;
  `canReverse=false`; `flicker=0`; raw background field; `ChooseTarget`/
  `ScoreSurroundings` simplified; `SimVineDecay` + `PackVines`/`UnpackVinesOut`
  inert; antifruit flag only; `SimulationTurns.hlsl` `g_vines`/`g_vineOut`
  (t5/u3) not bound. `UnpackSnakesOut` regenerates `LayerOrder`/`RecentPath`,
  clamps `Motion`.
- **`GpuWorldCodec.cs`** (`GpuWorldCodec.Pack`, "WUPG", sections, paired 64-bit,
  checksum) is **not compiled** (not added in `build.ps1`), **not called**, and
  has **no `Unpack`**. The untracked `SESSION_HANDOFF.md` claims pack/unpack;
  not supported by current tracked build. KTD2 not yet realized.
- **`SimulationBoard.VerifyCheckpoint`** computes GPU board `LandingLayer` +
  `HeadLayer`, verified matching CPU for all 32,400 cells + heads on RTX 2060.
  This is the parity-verified hybrid anchor.
- **`SimulationParityTests`** is CPU-to-CPU only; no `GpuSimulationTests`.
- Stale comment `GpuSimulation.cs:90` says TurnParams 56 bytes; it's 64.
- No `GpuSimulationTests`; `GpuWorldCodec` untested.

### Rejected hypotheses added

- "Complete GPU-authoritative reimplementation is the sound primary strategy."
  Not supported: current GPU path has no parity, still does a full CPU `Step`,
  and KTD4 numeric parity + ordered replay are unproven. Not rejected as a
  long-term track, but deferred behind A+B.
- "GPU cellOut readback is needed." It is computed/written/read back and
  discarded.
- "`GpuWorldCodec` provides persistent GPU state." It is uncompiled and
  pack-only.

### Uncertainties

- No resource-intensive benchmarks run this session. A separate OpenCode
  profiling investigation may be collecting measurements; machine not verified
  quiet (second `opencode` process, Chrome, ~8.3 GB free). Only a minimal
  low-overhead wall-clock sample was taken.
- No profiler / GC analysis run. `computeMs`/`readbackMs` measured but
  discarded.
- Nested-replay cost share at 987/3333 not measured; likely dominant in
  ecology-heavy runs but unverified.
- Whether ordered `ChooseHeading` can be parallelized without breaking RNG +
  ordered collisions (KTD3) is unresolved; read-only scoring parallelization
  needs design + parity proof.
- Current GPU path's actual `computeMs` vs wall not separable because
  `readbackMs` isn't surfaced and CPU `world.Step` dominates.

---

## Transferable practice: parity-gating a backend

The durable lesson from this investigation, stated for any future CPU/GPU or
CPU/multi-threaded backend:

1. **The CPU turn is the contract, not just the checkpoint.** `World.Advance`
   snapshots `Snakes.ToArray()`, advances each snake in order under one
   `SaverRandom`, lets earlier effects be visible to later snakes, then commits
   `RandomState` (`World.cs:149-184`). A backend must reproduce that order, the
   RNG draw order, the `Motion >= 1` gate (`Snake.cs:552-562`), and the immediate
   side effects (fruit, eggs, death, family, ecology), not merely the saved
   fields.
2. **Compare one turn at a time from a cloned checkpoint.** Produce one CPU
   checkpoint at tick k, clone it twice, run exactly one tick on CPU and one on
   the candidate backend, and diff every field that can affect a later decision.
   Feed the CPU result into k+1. Cumulative runs hide the first divergence and
   attribute it to the wrong phase.
3. **Matching persisted RNG state is necessary but not sufficient.** In the
   overlay, the state comes from the CPU step; the GPU recomputation never
   advances it. Equal state therefore says nothing about the GPU's decisions.
   Even with a shared generator, equal state does not prove the same decisions
   consumed the same draws in the same order.
4. **Do not promote an overlay that runs the CPU step and discards it.** The
   current path does the full CPU `world.Step` (`HeadlessShow.cs:703`), restores
   pre-step state (`:709-742`), then runs the GPU and reads back (`:755-775`).
   That is more work than CPU-only by construction, and it mixes CPU metabolism
   with GPU movement. One layer must own the whole turn, or a subphase must have
   an explicit contract and parity proof.
5. **Keep the CPU path authoritative until parity and measured wall-clock
   speedup both exist.** Do not add a silent CPU fallback; fail explicitly and
   resume from the last committed checkpoint.
6. **Optimize the CPU first; accelerate only measured, batchable, read-mostly
   work.** Ordered mutation is serial. GPU acceleration pays only when the phase
   is read-mostly, the data transfer is batched, and synchronization is included
   in the measurement.

**Harness shape.** `screensaver/tools/parity-first-divergence.ps1` implements
this: one CPU checkpoint is the common reference; each tick clones it, runs one
tick per backend, diffs, and exits 1 at the first divergence. It currently
reports tick 13. A future backend should pass the same shape before it is
enabled.

**Evidence.** Tick 13: CPU `ShowMoves` 4 -> 4, GPU 4 -> 8; `RandomState`
identical at `2317898716`; only movement-derived fields differ. The shader
always increments `moves` and shifts the body when the destination is inside
the grid (`SimulationTurns.hlsl:431-439`); the CPU moves only inside
`while (Motion >= 1)` (`Snake.cs:562-564`). A gate alone would not fix the
tick-16 steering divergence, so it must not be reported as a fix.
