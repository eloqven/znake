# Architectural Decision Record — Znake simulation backend strategy

- Date: 2026-11-29
- Status: **Recommendation (not implemented)**
- Author: independent architectural assessment
- Inputs: `docs/parity/2026-11-29-cpu-gpu-first-divergence.md` (ledger),
  `screensaver/tools/parity-first-divergence.ps1`,
  `docs/plans/2026-11-29-0909-feat-znake-complete-gpu-simulation-plan.md`,
  `screensaver/World.cs`, `Snake.cs`, `Ecology.cs`, `ColorField.cs`, `Genes.cs`,
  `StateStore.cs`, `SimulationParityTests.cs`, `screensaver/gpu/*`.
- Constraints honored: preserve gameplay + extreme genes + mutation; CPU
  reference unchanged; no validation weakening; no silent CPU fallbacks; no
  production refactoring; no commit/push.

## Context

Znake advances ordered snake turns with a single `SaverRandom`, per-snake
metabolism, immediate fruit consumption, ordered collisions, growth/tail rules,
family handling, ecology (vine/antifruit), eggs, nested survival replay, and a
validated portable checkpoint. The existing GPU-authoritative implementation
(`HeadlessShow` + `SimTurn`) is **not** a correct alternative backend (ledger
F2–F10): it runs a full CPU `world.Step`, discards CPU movement, recomputes
movement on the GPU without the `Motion` gate or CPU steering/metabolism, forces
`Entering`, normalizes `LayerOrder`/`RecentPath`, has duplicate/unused readback,
has inert vine/antifruit code, and falls back to CPU. CPU↔GPU parity fails at
tick 13. Wall-clock performance is unmeasured.

## Decision

Adopt **CPU-authoritative core + narrow, parity-tested hybrid GPU acceleration**.

1. **Keep the CPU turn as the single source of truth.** `World.Step`/`Advance`
   remains the behavioral reference and the checkpoint producer. Do not run a
   full CPU step and then discard it. Do not add a CPU fallback.
2. **Optimize the CPU core first** (eliminate unnecessary/duplicated work,
   spatial index, cache Oklab, reduce allocation, hoist per-tick values,
   separate sim from rendering) without changing semantics. Measured.
3. **Accelerate only proven-safe sub-computations on GPU**, keeping CPU
   ordered mutation and RNG. Anchor on the already parity-verified
   `SimulationBoard.VerifyCheckpoint` board-layer computation; consider
   read-only scoring batches only if ordered parity (KTD3) is proven. Persistent
   GPU buffers retained behind the native bridge. `computeMs`/`readbackMs`
   surfaced.
4. **Defer complete GPU-authoritative reimplementation** until A+B is measured
   and KTD4 numeric parity + ordered replay are proven. Original KTD1–KTD4 are
   the bar, not the current overlay.

## Comparison of strategies

### A. Optimized CPU architecture — **primary (Stage 1)**

- **Correctness:** already the reference; ordered; deterministic; 719 tests;
  CPU-to-CPU parity. No GPU numeric-parity risk.
- **Performance:** removes O(N²·L) scans, transcendental re-computation,
  per-tick allocation, duplicated field rebuild, nested-replay redundancy.
  SIMD + safe parallelism *within* a phase if order-preserving. CPU at 987/3333
  on this machine likely sufficient before GPU; unmeasured.
- **Scalability:** spatial index + caching scales; serial ordered core remains
  the floor. Nested replay is the wild card.
- **Complexity/risk:** low–medium; localized; no ABI change; rollback trivial.
- **Checkpoint:** unchanged. **Hardware:** any. **Incremental:** yes.

### B. Hybrid CPU-authoritative + selective GPU acceleration — **primary combined**

- **Correctness:** CPU stays authoritative; GPU must reproduce ordered
  mutation + RNG (KTD1/KTD3) or do read-only work. `SimulationBoard` already
  proven. Harder than A alone.
- **Performance:** wins only where read work dominates and data transfer +
  sync is batched; current per-tick full pack + multi readback would negate it.
  Unmeasured.
- **Scalability:** persistent GPU buffers + batching helps at 987/3333, but
  ordered serial resolution still on CPU. 
- **Complexity/risk:** medium; native ABI; numeric parity (KTD4); no silent
  fallback. **Checkpoint:** portable via CPU; `GpuWorldCodec` (KTD2) would need
  completing if GPU state persisted. **Hardware:** requires D3D11 FP64 RTX;
  must keep CPU-correct fallback *only if* explicit, not silent.
- **Incremental:** yes, on top of Stage 1.

### C. Complete GPU-authoritative architecture — **defer**

- **Correctness:** feasible per original plan but requires porting ordered
  `ChooseHeading`, collisions, growth, ecology, nested `ReplayStep`, RNG,
  numerics (KTD1–KTD4) with per-turn parity. Current attempt shows risk.
- **Performance:** unknown; serial ordering and readback can negate GPU; KTD3
  says parallelize reads, preserve ordered mutations; nested replay hard.
- **Scalability:** potential but unproven. **Complexity/risk:** high.
  **Checkpoint:** needs KTD2 persistent codec + portable equivalence (KTD5).
  **Hardware:** D3D11 FP64. **Incremental:** no; reimplementation.
- Not rejected permanently; **deferred** behind A+B, requires authorization.

### D. Alternative — **CPU-authoritative + CPU-parallel + software SIMD, no GPU gameplay**

This is effectively Stage 1 of A. If Stage 1 meets throughput + live-preview
targets, GPU gameplay (B/C) may never pay off. Recommended as the honest
fallback. Keep native bridge for rendering/board diagnostics. 

## Why not the current GPU-authoritative design

It fails correctness (tick-13 divergence; not a complete turn; not ordered; not
numeric parity), it does *more* work (full CPU `Step` + GPU + readback), it
*silently/explicitly falls back to CPU*, it has unused/duplicate readback, it
contains inert vine/antifruit, it normalizes state not computed on GPU, and it
has no measured speedup. Keeping it as authoritative contradicts every goal.
Preserve its *parts*; do not preserve its *overlay*.

## Consequences

- Correctness before acceleration. 
- Reuse retained components; discard the current `SimTurn` overlay's
  authoritative role.
- A real per-tick CPU↔GPU parity test + perf harness gate any GPU promotion.
- No silent CPU fallback; explicit device errors + last-committed checkpoint.
- Stop/review before Stage 3 (C).

## What would change this recommendation

- A measured Stage-1 CPU core that still cannot meet throughput/live-preview at
  987/3333 on target hardware → pursue Stage 2 more aggressively, or reconsider C.
- Proof of KTD4 numeric parity + ordered `ChooseHeading` + nested replay parity
  on RTX → reconsider C as Stage 3.
- Discovery that a single phase dominates wall time (e.g., nested replay) and is
  embarrassingly parallel with exact ordering → target B at that phase only.
- If CPU reference must change → out of scope; needs user direction.