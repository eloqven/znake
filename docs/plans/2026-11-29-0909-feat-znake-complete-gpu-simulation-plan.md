---
title: "feat: Run complete Znake turns on the RTX 2060"
type: feat
date: 2026-11-29
artifact_contract: ce-unified-plan/v1
product_contract_source: ce-plan-bootstrap
execution: code
---

# Run complete Znake turns on the RTX 2060

## Goal Capsule

- **Objective.** Start, stop, and resume a real Znake run on the RTX 2060 from the Control Panel or headless runner. The same seed and checkpoint produce matching gameplay on CPU and GPU.
- **Means.** D3D11 compute through the existing native bridge and C# runner, with the existing CPU turn as the reference (KTD1–KTD4).
- **Authority.** The user's GPU plan and gameplay requirements govern. Current CPU behavior governs compatibility, and the saved checkpoint format governs backend changes.
- **Execution profile.** One local feature branch and one release decision. Each verified unit can land locally. Enable GPU gameplay through both entry points after the parity and recovery checks pass on the RTX 2060. The implementation session owns the builds, hardware checks, and benchmark report.

## Product Contract

### Problem Frame

The RTX 2060 passes the hardware probe and computes checkpoint board heights and head layers. The headless runner still advances the world through `World.Step` on the CPU. Its GPU launch guard and the Control Panel's disabled Start and Resume reflect that missing gameplay implementation.

### Requirements

- **R1.** Run complete turns on the selected hardware adapter. Keep the live board, bodies, layer order, genes, fruit, vines, eggs, and RNG in GPU buffers across turns. CPU handles initial setup and input, orchestration, persistence, and display.
- **R2.** Preserve turn order, effects visible to later snakes, tie-breaking, and RNG draws. Cover the normal and Browser Berry steering paths, movement and falls, growth, family, births, deaths, ecology, and survival scoring.
- **R3.** Preserve existing gene values and mutation rules across both backends. Raw gene storage accepts the existing finite values beyond 0% and 100%. Each doubling of random deviation is ten times rarer. Fruit growth above 100% awards full bonus squares and retains the fractional square. Preserve the existing handling of non-positive awards.
- **R4.** Expose CPU and GPU through the Control Panel and `--simulation-device cpu|gpu`. Use the RTX 2060 for initial hardware acceptance. Respect explicit `--gpu-adapter` selection and report the adapter actually running gameplay.
- **R5.** Preserve Start, Stop, Resume, Continue, progress, and replay. A checkpoint produced by either backend resumes on the other. Selection or device failure reports the reason and leaves the last committed checkpoint recoverable.
- **R6.** Compare CPU and RTX gameplay from identical seeded checkpoints after each verified turn. Benchmark both backends at 987 and 3,333 starting snakes under identical settings and report ticks per second, GPU compute time, and readback time.

### Acceptance Examples

- **AE1.** Two snakes can reach the same fruit. The earlier snake consumes it and the later snake chooses from the updated fruit and body state. CPU and GPU agree on both choices and the resulting RNG state.
- **AE2.** A ready egg hatches during the turn. The hatchling appears in the resulting world and gets its first turn at the same point as on CPU. Death, vine merge, or tail split in a turn preserves the resulting IDs, traits, and order.
- **AE3.** A stopped 3,333-snake CPU run resumes on the explicitly selected RTX and advances real gameplay. Stop yields a portable checkpoint that resumes on CPU. Progress and history show the device used for each run.
- **AE4.** The adapter is missing at Start, or the device is lost during a turn. Run shows the actual error. An existing source checkpoint remains usable and replay resumes at its committed offset.

### Scope

First release covers the Control Panel and headless runner, including the CPU checkpoint and replay formats they already use. Tray-widget and screensaver gameplay continue to use the shared CPU engine. The existing hardware and layer diagnostics remain available.

## Planning Contract

### Current Evidence

- At `bc52382`, `screensaver/tools/HeadlessShow.cs` validates the device request, handles the probe, and rejects complete GPU runs. Its running loop calls `world.Step` and progress records `CPU`.
- The RTX 2060 executed the D3D11 probe with FP64 arithmetic and RNG mixing. Double-double fall math matched the tested seeded decisions. Some calculated probabilities differed in their least significant bits. This leaves parity for other numeric operations and complete turns to verify.
- The hardware matched every one of 32,400 board cells and every on-board head layer at tick 4 in both cast fixtures. The read-only comparison also passed a legacy checkpoint and overlapping 64-bit layer stamps. Both cast fixture directories retained matching hashes. These are layer results.
- `World.Advance` captures the active roster before hatching, iterates that roster in order, and passes one RNG through gameplay. `Ecology.ChooseSurvivingGenes` can run nested `World.ReplayStep` simulations during a death or touching-vine merge. That replay influences the real world.
- `StateStore` owns the lock, validated portable world and previous save. `HeadlessShow.SaveCheckpoint` binds the world to the flushed `ShowLog` offset. Keep that recovery boundary.

### Key Technical Decisions

- **KTD1. Preserve the CPU reference.** Characterize its decisions and state before porting. Capture per-turn and, on divergence, per-phase or per-snake traces. Compare exact ordered decisions, identities, integer state, RNG state, and all state that can affect a later decision. Compare numeric values bitwise where they participate in that state. Treat display-only differences as such only after tracing their consumers.
- **KTD2. Keep persistent GPU state behind the native bridge.** Reuse the hardware adapter and native build paths in `screensaver/gpu`. Version the in-process ABI and keep it independent of the disk checkpoint format. Use explicit record layout, stable ordered entity IDs, paired 32-bit words for 64-bit fields, and size-checked storage for variable bodies, queues and exact growth awards. Capacity growth resumes from intact state. A hardware resource failure leaves the last committed save recoverable. [Microsoft compute shader overview](https://learn.microsoft.com/en-us/windows/win32/direct3d11/direct3d-11-advanced-stages-compute-shader)
- **KTD3. Parallelize reads and preserve ordered mutations.** Use the verified layer approach as a starting point for board preparation. Parallelize sampling and scoring over stable state. Resolve each dependency against earlier mutations in CPU order. Re-evaluate stale inputs before committing a move, and preserve accumulation order for scores that influence choices. Bound dispatch work and keep nested survival continuations on-device across yields. Select workgroup sizes and batching from actual timing so a dense board can yield to Windows without changing a game rule. [Microsoft WDDM recovery documentation](https://learn.microsoft.com/en-us/windows-hardware/drivers/display/timeout-detection-and-recovery)
- **KTD4. Prove numerics at the decision boundary.** Check actual FP64 and extended instruction support. Audit RNG conversion, float rounding, compare direction, transcendental operations, and accumulation order. Implement compatible GPU math or precompute immutable, state-independent inputs where exact cases allow it. For operations whose approximation changes a decision, resolve the discrepancy against the CPU reference before enabling that release path. A design that changes CPU gameplay requires user direction. [Microsoft D3D11 FP64 capability](https://learn.microsoft.com/en-us/windows/win32/api/d3d11/ns-d3d11-d3d11_feature_data_doubles) · [Microsoft double FMA requirements](https://learn.microsoft.com/en-us/windows/win32/direct3dhlsl/dx-graphics-hlsl-fma)
- **KTD5. Commit only completed turns.** Preflight the selected adapter before any run-folder mutation. Stage GPU output until the turn is complete, readback passes validation, and the associated events can be recorded consistently. Publish checkpoints and progress through the existing durable boundary. Report device failures with the selected adapter and the last saved turn. Stop at a completed turn and resume from portable state on an explicitly selected backend. [Microsoft device removal diagnostics](https://learn.microsoft.com/en-us/windows/win32/api/d3d11/nf-d3d11-id3d11device-getdeviceremovedreason)

### Assumptions and Implementation-Time Questions

- Per-turn time inputs use the existing game clock. Night, moon lift, and egg due times can be provided as immutable inputs after confirming their independence from the gameplay state.
- Actual dispatch partitioning, allocation growth, and exact GPU implementations of each decision-sensitive math operation remain to be tested. If a mismatch or hardware limitation would require a rule or backend change, record the smallest reproducible fixture, CPU/GPU values and decision, and device evidence before escalation.
- Generate performance fixtures once per cast, with a pinned seed, random spawn, grid/background, saved-snake/options state, game clock, and identical output cadence. Earlier four-turn CPU runs are evidence of cost and useful inputs for the parity harness. The definitive comparison runs both backends under one recorded protocol.

## Implementation Units

### U1. Build the CPU oracle and parity runner

- **Covers** R2, R3, R5, R6. **Depends on** none.
- **Files** `screensaver/World.cs`, `screensaver/Snake.cs`, `screensaver/Ecology.cs`, `screensaver/StateStore.cs`, `screensaver/tests/TestRunner.cs`, proposed `screensaver/tests/SimulationParityTests.cs`.
- **Approach** Inventory the fields and ephemeral inputs read and written by all reachable headless operations. Mark order-sensitive lists and the logical ordering of dictionaries. Build checkpoint cloning, a deterministic game clock and environment fixture, event capture, and a first-divergence diff from the same starting state. Characterize CPU-to-CPU and CPU save/resume before replacing any behavior. Include init, pre-hatch roster, nested replay, external time inputs, and transient fields that seed the next turn.
- **Verify** Identical CPU runs agree every turn. A deliberate perturbation to a field, event, order, or RNG state produces an actionable first mismatch. Include fruit contention, hatch, layered fall, death/vine merge, wrap and no-wrap, unusual genes, and CPU resume.

### U2. Implement the persistent GPU state and codec

- **Covers** R1, R3, R5. **Depends on** U1.
- **Files** `screensaver/gpu/SimulationProbe.cpp`, `screensaver/gpu/SimulationBoard.cs`, `screensaver/gpu/build.ps1`, `screensaver/build.ps1`, proposed `screensaver/gpu/GpuSimulation.cs`, proposed `screensaver/gpu/SimulationRuntime.cpp`, proposed `screensaver/tests/GpuSimulationTests.cs`.
- **Approach** Own the selected adapter, resources and shader cache for one run. Pack and restore the complete ordered world. Preserve IDs, counters, nullable values and dynamic lengths, including exact whole-square counts and fractions. Port board and layer preparation to persistent buffers and exercise it on the device. Reuse CPU format validation at the host boundary.
- **Verify** Round-trip canonical CPU checkpoints through the GPU state codec, including legacy data, zero populations, off-board bodies, overlapping layers, large IDs and exact growth awards. Exercise capacity growth and failure at resource limits without partial saves.

### U3. Port numeric, gene, and RNG primitives

- **Covers** R2, R3. **Depends on** U1 and U2.
- **Files** `screensaver/Genes.cs`, `screensaver/ColorField.cs`, `screensaver/Snake.cs`, `screensaver/gpu/SimulationProbe.cpp`, proposed `screensaver/gpu/SimulationMath.hlsli`, `screensaver/tests/StateTests.cs`, proposed `screensaver/tests/GpuSimulationTests.cs`.
- **Approach** Implement the CPU RNG including state and conversion to draws. Trace each branch-sensitive FP operation and ordered reduction used by the turn and survival replay. Preserve stored gene values, bounded uses of a gene in individual gameplay rules, the random tail distribution, and per-segment opacity. Use the existing fall probe to seed boundary tests and extend it to operations that affect moves, energy, ecology and reproduction.
- **Verify** Compare individual draws and draw counts, equality and near-threshold cases, common and extreme finite gene inputs, and growth awards that exceed an exact binary64 integer count. Demonstrate branch agreement on the RTX for exercised fixtures.

### U4. Port ordered movement and per-snake effects

- **Covers** R1, R2, R3. **Depends on** U2 and U3.
- **Files** `screensaver/World.cs`, `screensaver/Snake.cs`, `screensaver/BrowserBerryAi.cs`, `screensaver/ColorField.cs`, proposed `screensaver/gpu/SimulationTurns.hlsl`, proposed `screensaver/gpu/SimulationRuntime.cpp`, proposed `screensaver/tests/SimulationParityTests.cs`.
- **Approach** Port field sampling and move candidates, both steering paths, sprint and stress, tail changes, layer updates and falls, contact, immediate fruit consumption and branch-specific RNG. Retain stable observation order, including a vacating tail, distinct downhill cells, and tie-breaking. Keep the GPU execution entry internal until complete turns include U5.
- **Verify** Compare ordered decisions and state for both steering paths, walls and wrap, family protection, repeated cells, fall toggles, poison, growth on legal moves, and the two-snake fruit case in AE1.

### U5. Complete lifecycle, ecology, and survival replay

- **Covers** R1, R2, R3. **Depends on** U4.
- **Files** `screensaver/World.cs`, `screensaver/Ecology.cs`, `screensaver/Snake.cs`, `screensaver/Genes.cs`, proposed `screensaver/gpu/SimulationEcology.hlsl`, proposed `screensaver/gpu/SimulationRuntime.cpp`, proposed `screensaver/tests/SimulationParityTests.cs`.
- **Approach** Port hatching in the same pre-move order, laying and parent relationships, splitting and removal, decomposition, vine merging and decay, fruit production, visitor and resident spawning, terminal states, and RNG commit. Port nested survival replay, including its separate seed and return values. Preserve the order of effects from an earlier snake's death or nest event during a turn. Produce events with a stable tick and order for readback.
- **Verify** Exercise same-turn births, deaths and fruit changes, a due egg with and without a live parent, survival replay changing inherited genes, splits, visitor arrival, extinction and timed completion. For each, compare CPU and real GPU after each turn. Instrument the GPU path so any CPU gameplay step, including survival replay, fails the test.

### U6. Wire real GPU runs and safe recovery

- **Covers** R4, R5. **Depends on** U2 and U5.
- **Files** `screensaver/tools/HeadlessShow.cs`, `screensaver/ShowLog.cs`, `screensaver/StateStore.cs`, `screensaver/controlpanel/AppSettings.cs`, `screensaver/controlpanel/SetupStep.cs`, `screensaver/controlpanel/RunStep.cs`, `screensaver/controlpanel/MainForm.cs`, `screensaver/controlpanel/HistoryStore.cs`, `screensaver/tests/HeadlessControlTests.cs`, `screensaver/tests/RunStepTests.cs`, `screensaver/tests/SetupStepTests.cs`.
- **Approach** Replace the unavailable branch with the completed backend. Make the normal runner, generated `run.ps1`, and shortcut-started panel carry the same device selection and adapter. Confirm the adapter and world are ready before the panel replaces the source view or records a new run. Preserve probe and validation behavior and compatibility with older progress records. Keep backend choice explicit when starting, resuming, or continuing. Base failure progress on the last committed tick and offset. Discard partial state and reconcile replay and series to the committed boundary. Check Stop at GPU turn boundaries and distinguish an acknowledged stop from a forced or failed exit. Exercise failure without resetting the user's physical display.
- **Verify** Start GPU through the normal entry points and check F5 from a stopped run. CPU→GPU→CPU resumes and Continue match the uninterrupted reference. Stop both casts after real turns and confirm a normal exit, durable progress, and exact resume tick. Inject initialization failure with an existing source, mid-turn removal, readback failure and a Stop/device-loss race. Verify source hashes, retained world/log offsets and reported committed tick, exact adapter error, no CPU play-through, and playable recovery.

### U7. Measure and verify the first release on the RTX 2060

- **Covers** R4, R5, R6. **Depends on** U6.
- **Files** `screensaver/gpu/SimulationProbe.cpp`, `screensaver/tools/HeadlessShow.cs`, `screensaver/README.md`, proposed `screensaver/tests/SimulationParityTests.cs`.
- **Approach** Run the full parity matrix on hardware. Use cloned checkpoint inputs and matched fixed turn intervals for both casts. Use random spawn on the existing 240×135 fixture to fit the requested casts. Record driver, adapter, seed, cast and active population, grid, rules, pace, log cadence, clock and repetition protocol. Calculate wall ticks per second from completed ticks and measured wall time. Break out GPU compute and readback. Exclude shader compilation from steady-state compute and report startup independently. Handle disjoint samples explicitly. Use timings to find submission, synchronization and readback bottlenecks while preserving turn order. [Microsoft D3D11 timing queries](https://learn.microsoft.com/en-us/windows/win32/api/d3d11/ne-d3d11-d3d11_query)
- **Verify** On-machine hardware trace shows the selected RTX processes real turns. Compare turn-by-turn results for both casts and targeted lifecycle fixtures. Build the runner, bridge, and Control Panel at the desktop shortcut target and smoke Start, Stop and Resume in an isolated window.

## Verification Contract

- Run `screensaver/build.ps1 -Test`. Build `-Headless`, `-ControlPanel`, and `screensaver/gpu/build.ps1`. Preserve existing CPU and replay tests.
- Keep a deterministic, hardware-independent subset in the normal suite. Run the hardware parity and lifecycle tests on the actual RTX 2060 with archived raw output and the first-mismatch diagnostic. Measure both workloads on the same machine and report comparable totals without assuming a speedup.
- Use copies or scratch runs for parity, failure exercises, and benchmarks. Inspect the real desktop shortcut's target and use an isolated GUI for automation.
- Verify the full run through its normal entry points. Record the actual device, completed GPU tick count, parity evidence, saved tick/offset on stop or failure, and which executable path was tested.

## Definition of Done

- The Control Panel and headless commands advance complete Znake turns on the NVIDIA GeForce RTX 2060, including nested survival replay reached during gameplay.
- CPU and GPU agree on ordered gameplay decisions, resulting state and RNG for the acceptance fixtures and both seeded cast sizes. Start, Stop, Resume, Continue and replay use portable saves. Failed GPU work preserves the last committed checkpoint.
- Report comparable measured ticks per second, GPU compute and readback for 987 and 3,333 starting snakes, with evidence paths and the actual tested device.

