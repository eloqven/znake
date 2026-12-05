# Znake Phase 3 — exact-tail arithmetic, simulation and replay fidelity review

Reviewed: 2026-12-05 01:39 +02:00  
Repository: `D:/znake-widget-trial/source`  
Branch: `feat/znake-control-panel`  
HEAD: `90507ec2580373e3f8bd5214b95476328abea164`  
Dirty entries at final review capture: 51 (pre-existing worktree plus the authorized Phase 2 fixes and review documentation)  
Frozen review candidate: `C:/Users/and_v/AppData/Local/ZnakeParityEvidence/phase2-fixes-20261205-012856/candidate`  
Evidence root: `C:/Users/and_v/AppData/Local/ZnakeParityEvidence/phase2-fixes-20261205-012856`

Phase 3 was **report-only**. No Phase 3 simulation or replay source was modified. The reviewed live files and frozen candidate were SHA-256 identical at the end of the review; see `phase3-baseline-hashes.json`.

## Executive result

No P0 or P1 issue was found in the reviewed CPU exact-tail/simulation/replay baseline.

Three actionable **P2** findings remain:

1. Headless duration validation accepts non-finite and out-of-range values and can silently turn them into a one-step run.
2. Frame-relative replay has no CLI-side resource gate: a valid exact ratio can request a billion frames for one simulation tick and rendering proceeds after a warning.
3. The Headless stop-file cancellation contract ends when auto-replay begins; a stop file created during replay is not observed.

The core v3 exact-tail arithmetic, CPU checkpoint/resume determinism, Original Berry AI resume determinism, RNG restoration, exact `1/60` frame mapping, sparse-log rejection, duplicate resumed-tick handling, replay log non-mutation and checkpoint/log offset coupling were clean in the inspected paths and CPU evidence.

---

## Findings

### P2 — non-finite or overflowing `--seconds` silently becomes a one-step run

**Location**

- `screensaver/tools/HeadlessShow.cs:296-300`
- `screensaver/tools/HeadlessShow.cs:455-456`
- numeric parsing reaches `Double.Parse(..., InvariantCulture)` near the end of the file.

**Actual behavior**

The argument validation checks `seconds <= 0`, but does not require the value to be finite or within the representable `long` step-count domain. `NaN` therefore bypasses the comparison, while positive infinity and very large finite doubles also pass.

The runner then computes:

`Math.Max(1L, (long)Math.Round(seconds / World.StepSeconds))`

For values outside the `Int64` conversion domain, the current runtime path produces a value that is subsequently clamped by `Math.Max` to one step. The requested duration is then overwritten from that step count, so the run completes successfully as 0.08 seconds rather than rejecting the input.

**Reproducer / evidence**

`phase3-duration-probes.log` runs the isolated CPU candidate with:

- `--seconds 1.7976931348623157E+308`
- `--seconds NaN`
- `--seconds Infinity`

All three invocations exit successfully and report:

- `totalSteps=1`
- `totalGameSeconds=0.08`
- terminal `time-limit`

The earlier direct `Double.MaxValue` probe independently produced the same result.

**Trigger**

A direct CLI caller, generated/custom command, or other caller supplies a non-finite duration or a finite duration whose tick count is not representable as `Int64`.

**Impact**

Silent run-length corruption. A command that requests an enormous/invalid run appears successful but records only one engine step, which can invalidate provenance and downstream comparisons.

**Confidence:** high; dynamically reproduced on the frozen CPU candidate.

**Suggested minimum fix**

Require a positive finite duration before conversion, then reject durations whose exact/checked step count exceeds the supported `Int64` range. Do not rely on an unchecked floating-point-to-integral cast. Audit the same comparison-only validation pattern for other floating CLI parameters, but keep the repair scoped to parameters whose non-finite values change semantics.

**Regression fixture**

Table-test `NaN`, positive/negative infinity, zero, a normal finite duration, the largest accepted duration, and the first rejected duration above the supported step range. Assert invalid inputs return exit 2 and create no successful run checkpoint.

---

### P2 — exact replay can enter a billion-frame export after only a warning

**Location**

- `screensaver/tools/ShowReplay.cs:389-406`
- `screensaver/tools/ShowReplay.cs:486-504`
- UI comparison: `screensaver/controlpanel/RenderStep.cs:128-130`

**Actual behavior**

`FrameRatio` correctly computes exact frame counts and rejects counts beyond the signed 64-bit domain. However, any count that still fits in `Int64` is accepted by the replay CLI.

`EncodeFrameReplay` emits only a warning when `count > 100000` or `fps > 120`, then starts FFmpeg and streams every requested frame. There is no CLI confirmation, hard default limit, or explicit opt-in flag.

The control-panel Render path is safer: it computes the estimate and asks the user to confirm large exports. That protection is not enforced inside `ShowReplay` itself and therefore does not cover direct CLI/generated replay execution.

**Reproducer / evidence**

The evidence-only `Phase3Probe` uses the real `FrameRatio` implementation:

- one recorded tick
- `ticks/frame = 0.000000001`

It reports exactly:

`1,000,000,001` frames

and confirms the ratio is valid. `phase3-static-evidence.txt` shows that `ShowReplay` only warns at line 396 and the streaming loop writes all requested copies at line 502.

A smaller ratio whose frame count exceeds `Int64` is correctly rejected; the defect is specifically the enormous-but-representable domain.

**Trigger**

Direct `ShowReplay`/auto-replay usage with a very small positive ticks-per-frame ratio, or an otherwise enormous valid frame count.

**Impact**

Potential runaway CPU time, encoder time and disk usage. Streaming avoids a proportional in-memory scene list, which is good, but it does not bound total work or output size.

**Confidence:** high; exact count dynamically verified and execution path statically traced. The billion-frame render itself was intentionally not executed.

**Suggested minimum fix**

Make the renderer itself enforce the large-export policy. For example, reject above a conservative default threshold unless an explicit `--allow-large-export`/confirmed flag is supplied. Validate before FFmpeg startup and include the estimated frame count in the error. Keep the existing UI confirmation as an additional UX layer, not the sole guard.

**Regression fixture**

Assert a normal count renders, a count just above the policy threshold is rejected without opt-in, the same count is accepted with explicit opt-in, and true `Int64` overflow remains rejected before rendering.

---

### P2 — Headless stop-file cancellation is not observed once auto-replay starts

**Location**

- simulation stop polling: `screensaver/tools/HeadlessShow.cs:688-692`
- auto-replay launch: `screensaver/tools/HeadlessShow.cs:894-913`
- `ShowReplay` argument parser contains no `--stop-file` support.

**Actual behavior**

During simulation, Headless polls the configured stop file and converts it into the `stopping` state. After simulation finishes, auto-replay starts only if it was not already stopping.

Once `ShowReplay.exe` has been started, the parent immediately performs a blocking `process.WaitForExit()`. It does not poll the stop file or its `stopping` flag while waiting, and the replay child has no stop-file option.

Therefore a stop file created **after replay has begun** is not part of the replay cancellation path.

**Trigger**

Headless is run with auto-replay enabled, replay has already started, then the normal stop-file mechanism is requested.

**Impact**

The graceful cancellation contract that works during simulation does not extend through the full Headless job. This is especially relevant to a mistakenly huge exact-frame export: the user must terminate processes externally instead of using the configured stop mechanism.

**Confidence:** high for stop-file behavior from the traced call path. Ctrl+C propagation to the child was not used as evidence and is not part of this finding.

**Suggested minimum fix**

Extend cancellation into replay. Either give `ShowReplay` a stop-file/cancellation input and make its frame/FFmpeg loop honor it, or have Headless poll while the child is alive and terminate the replay/FFmpeg process tree in a controlled way. Preserve temporary-output cleanup and never replace the final MP4 after cancellation.

**Regression fixture**

Start an exact replay long enough to remain active, create the stop file after rendering begins, and assert bounded termination, nonzero/cancel status as defined by the contract, no final-output replacement, and temporary-file/process cleanup.

---

## Verified invariants and clean paths

### Exact-tail v3 arithmetic

**Tested and inspected.** Simulation geometry uses exact `BigInteger` units on a fixed decimal lattice. Tiny finite awards, carry/borrow, shrink/grow, exact split conservation and subnormal deficits are covered. The double `PartialTail`/`TailFraction` projection is presentation state; positive exact values that underflow display precision are clamped for presentation while exact units remain authoritative.

Relevant CPU suite coverage includes `ExactTailArithmeticTests` and `FractionalTailTests`, including interrupted vs uninterrupted arithmetic, `Double.Epsilon`, near-one deficits, exact split conservation and v2→v3 migration.

### Checkpoint and migration boundaries

**Tested and inspected.** `StateStore` version 3 requires canonical exact-tail state, preserves legacy bytes until an upgraded save, retains the previous checkpoint backup, validates log offsets, and can load without wall-clock imprint fading for deterministic Headless resume.

The Phase 3 probe confirmed byte-for-byte world equality after an interrupted save/load sequence versus uninterrupted execution.

### CPU determinism, RNG and AI modes

**Tested.**

The evidence-only Phase 3 probe ran the same seeded world two ways—uninterrupted and save/resume—and compared serialized `World` bytes after equal ticks.

Passed for:

- default CPU movement/AI
- Original Berry / Browser Berry rules with wrap, color preference and lifelong bond enabled

The existing full suite also checks RNG state restoration, repeated CPU turns, lifecycle/event scenarios and Headless resume behavior.

### Engine step and playback defaults

**Tested/inspected.**

- canonical engine step: **0.08 seconds**
- new render default: **30 FPS**
- new timeline default: **1 tick/frame**

The full suite includes the settings migration/default assertions.

### Exact fractional frame mapping

**Tested.**

For `ticks/frame = 1/60`, a two-tick relative timeline produces 121 frames with exact boundaries:

- frame 59 → tick 0
- frame 60 → tick 1
- frame 120 → tick 2

The final recorded state is emitted exactly once.

### Missing states and resumed duplicate ticks

**Inspected and covered by existing tests.**

Frame-relative replay collapses duplicate records at the same tick by retaining the last state, but refuses sparse/out-of-order recordings. It does not invent missing simulation states; callers must opt into legacy timing for sparse logs.

### Replay logging does not mutate simulation state

**Dynamically tested.**

The Phase 3 probe serialized a world before and after `ShowLog.Start`, `Record` and checkpoint-offset flushing. The serialized world bytes were unchanged.

### Log/checkpoint coupling

**Inspected and covered by tests.**

Checkpoint save captures the flushed replay byte offset. Resume truncates uncommitted trailing log data to the committed offset and rejects a log shorter than the checkpoint claim. The replay exact path also holds a stable read handle while validating and streaming, preventing a concurrent writer from changing the source underneath an export.

### Streaming memory behavior

**Inspected.**

The exact frame-relative path streams records and raw frames instead of materializing a list proportional to frame count. Pixel allocation is checked. The remaining concern is bounded total work/output, documented in finding 2, not a proportional scene-memory allocation defect.

---

## Evidence summary

### Executed

1. **Complete deterministic CPU suite**
   - command wrapper: `run-full-tests.ps1`
   - exit: 0
   - result: **PASS 1037 deterministic screensaver checks**
   - output: `full-tests-2.log`

2. **Phase 3 frozen-baseline probe**
   - command wrapper: `run-phase3-probe.ps1`
   - exit: 0
   - output: `phase3-probe-2.log`
   - passes:
     - 0.08-second engine step
     - default save/resume byte parity
     - Browser Berry save/resume byte parity
     - ShowLog non-mutation
     - exact 1/60 mapping
     - exact 1,000,000,001-frame count at 1e-9 ticks/frame
     - rejection beyond Int64 frame-count support

3. **Headless invalid/extreme duration probes**
   - command wrapper: `run-duration-probes.ps1`
   - wrapper exit: 0
   - output: `phase3-duration-probes.log`
   - each tested Headless invocation itself returned success and collapsed to one 0.08-second step.

4. **Static call-path evidence**
   - output: `phase3-static-evidence.txt`
   - captures duration conversion, stop-file vs blocking replay wait, absence of replay stop-file parsing, and warning-only large-export path.

5. **Source fingerprint**
   - `phase3-baseline-hashes.json`
   - all 15 reviewed source/test files: live == frozen candidate
   - final comparison: `ALL_EQUAL=True`
   - dirty inventory: `phase3-git-status.txt`
   - diff summary: `phase3-git-diff-stat.txt`

### Inspected but intentionally not executed

- billion-frame FFmpeg export: not run because the resource risk itself is the finding.
- GPU execution/API/device tests: outside this phase and explicitly excluded.
- live installed binaries/deployment/live simulation: excluded.
- Ctrl+C behavior during child replay: not needed to establish the stop-file finding and not claimed.

### Blocked

None.

---

## Prioritized remediation recommendation

1. Reject non-finite/out-of-domain Headless durations before converting to ticks.
2. Put the large-export policy inside `ShowReplay`, not only the UI.
3. Extend the stop/cancellation contract through auto-replay and its FFmpeg child.

After those repairs, the minimum rerun should be the three new regression fixtures plus the existing full deterministic suite and the Phase 3 probe. The exact-tail and frame-ratio internals do not need redesign based on this review.

## Continuation note

The next bounded review phase, **only if authorized**, is Phase 4: Run/Render/History UX and performance.

Do **not** repeat Phase 2 ecology validation or the clean Phase 3 exact-tail/determinism investigation unless source hashes drift. Do not deploy, touch installed binaries, start GPU execution, merge, or reopen Phase 1/Phase 5 as part of Phase 4.
