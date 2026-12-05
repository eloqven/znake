# Znake — critical CPU remediation (X2, X1, S1)

Date: 2026-12-05, Europe/Bucharest
Repository: D:\znake-widget-trial\source
Branch: feat/znake-control-panel
HEAD at final review: 90507ec2580373e3f8bd5214b95476328abea164
Assignment: implementation in isolation, not deployment.

## 1. Objective and authoritative evidence

Read applicable AGENTS.md and project instructions. Use $ce-work (or the installed equivalent) for the bounded implementation; use $ce-code-review on the resulting diff before handoff. Do not install or modify the user's custom agents or skills.

Read docs/parity/2026-12-05-final-cross-model-review.md, especially X2 (P0), X1 (P1), S1 (P1), S9 (closely coupled tick-zero durability) and the remediation order. Review SHA-256 at handoff: 56376586FC498F125F54E9646B7AD1C7CC5688216FDD296925F4909F1C3650D7.

Evidence root: %LOCALAPPDATA%\ZnakeParityEvidence\final-cross-model-20261205-032029
- source-sha256.json, initial-baseline.json, final-hash-comparison.json: frozen source identity; zero drift across 88 screensaver paths at review completion.
- default-overwrite-final.log and run-cli-probes.py: X2 destructive default-folder reproduction (seed 111 replaced by seed 222).
- build-summary.log, build-minimal-proof.log, run-builds.ps1: X1 three failing targets and the initializer proof.
- ui-probe.log, core-probe.log, lifecycle-probe.log, scratch probe sources: S1 failed-save evidence; consult phase-1 report for the exact injection.
- full-tests.log: 1,037 deterministic checks passed, despite these defects.

The reviewed tree is intentionally dirty and includes untracked source files. Treat the reviewed working tree, not HEAD alone, as the baseline. Verify live source hashes on entry against the final review; report discrepancies before integrating. If an unrelated concurrent change makes the baseline unsafe to identify, stop and give a precise blocker.

## 2. Boundaries

- Create a unique candidate under %LOCALAPPDATA%\ZnakeParityEvidence\critical-cpu-remediation-<timestamp>. Preserve an immutable baseline copy and a candidate, including all relevant tracked and untracked source/build inputs. Hash both. Record Git status and diffs; never reset, stash, clean or discard work.
- Do not modify the live source, installed binaries, registry, presets, saved worlds, actual runs or active processes. The Control Panel was observed running during handoff preparation. Do not stop it. All builds and test writes are isolated.
- No GPU device creation/probe/upload/dispatch, hardware-encoder execution or gameplay. No GPU activation or merge. Preserve DeepSeek's candidate at %LOCALAPPDATA%\Temp\opencode\znake-gpu-continuation-20261201 and prior evidence. CPU-only compilation and tests that demonstrably cannot enter GPU execution are permitted.
- No git commit/push or deployment. Produce an implementation patch against the actual frozen working tree, not a patch that accidentally includes all preexisting dirty changes.
- Scope only X2, X1 and S1, plus S9 as an inseparable checkpoint-durability edge case if needed. S3 restart ordering is a related call-path check: do not claim it repaired unless tested; otherwise carry it forward. Do not opportunistically implement remaining P2/P3 findings. Record dependencies rather than silently broadening scope.
- Keep existing semantics: exact fractional-tail arithmetic, seed/RNG determinism, Original Berry AI, inherited vine rebirth without new RNG draws, vine regeneration, explicit zero and fractional shrink values, legacy checkpoint compatibility, independent world profiles. Do not introduce artificial parameter caps or rewrite the engine.

## 3. Work order and acceptance criteria

### A. X2 — P0: protect existing recordings (first)

Locations from review: screensaver/tools/HeadlessShow.cs:313–315,489–505 and ShowLog.cs:87–94; inspect actual lines and all preflight/error paths. Fresh runs without --folder currently reuse show-89 or show-extinction; ShowLog.Clear and series deletion run after StateStore.Open. Continue has a partial occupied-folder guard, ordinary fresh runs do not.

Required contract:
- Fresh runs without an explicit destination receive unique, human-identifiable run folders. Reservation must be race-safe, including concurrent CLI processes and time/name collisions. Default timed and extinction runs must not reuse fixed folders. Report the effective resolved destination using the existing output/provenance conventions.
- For an explicit fresh destination, accept a new folder or a genuinely empty/unclaimed run directory. Refuse existing run data before any destructive operation, while holding the existing writer lock (or a strictly equivalent reservation protocol). Recognize partial and recoverable runs: primary/previous checkpoints, log, first frame, series, progress, run metadata, snapshots and other run-owned artifacts. Treat unknown nonempty destinations conservatively; do not delete arbitrary files. A lock file alone is not a recording, but a held lock is busy.
- No implicit overwrite or new destructive flag in this milestone. --resume must keep the original destination and checkpoint semantics; audit omitted-folder Resume behavior so it cannot silently select an unrelated run. --continue-from writes a distinct destination and never modifies its source. Preserve existing explicit valid output paths and panel-generated commands.
- A rejected launch must not rewrite progress.json, error metadata, checkpoint slots, replay bytes, sidecars, or the previous recording through catch/finally handlers. Do not clear files until ownership and fresh-run eligibility are established; avoid mutating an existing recording even on invalid arguments, validation-only, busy lock, alias or preflight failure. Normalize paths consistently; refuse unsafe source/destination aliases including case and relative aliases, and junction/reparse aliases where applicable. Document any residual filesystem alias limitation.
- Keep status/output useful and return nonzero for occupied/busy/invalid destinations. Do not claim a run started when it did not.

Mandatory evidence (use scratch background and tiny CPU runs; never target real data):
1. Reproduce old failure using seed 111 then 222 with default destination. New build creates two distinct run directories. Hash first log, both checkpoint slots and existing metadata before second launch, and prove no change afterward.
2. Repeat with the same explicit directory: second fresh launch rejected, original files byte-identical; include primary-only, backup-only, truncated/partial log, metadata-only, and unrelated-file destinations.
3. Two competing fresh launches (default and same explicit path), stale lock vs held lock, normalized aliases. At most one writer for one destination; no cross-run contamination.
4. Repeat for extinction defaults and --continue-from; prove source untouched; verify valid --resume still progresses from original checkpoint and retains log/checkpoint coupling. Cover explicit zero and fractional shrink values.
5. Validation-only and failure before reservation or initialization leave existing recordings unchanged; ensure no accidental output creation where current validate-only contract forbids it.
6. Add maintainable regression tests, preferably exercising actual separate processes where isolation or locking is under test. Show red on baseline and green on candidate, or explain why an equivalent existing reproducer is used.

### B. X1 — P1: restore all target builds

Review locations: World.cs:47; build.ps1:31,67–83,104–105; tools/HeadlessShow.cs:603. The nullable World.VineShrinkRate was assigned only from HeadlessShow. Standalone Replay, Widget and Saver fail CS0649 with /warnaserror+. Combined Test and ControlPanel builds include HeadlessShow and mask the failure.

Use the reviewed minimal proof: explicitly initialize the nullable field to null (or an equally justified shared initialization). Do not default it to 0 or 1 in serialized state; retain absent-vs-explicit-zero semantics. Keep compiler warnings-as-errors. Do not remove the field, silence the warning globally or add HeadlessShow to unrelated targets.

The coordinator independently built all five CPU executable targets and reran 1,037 checks after making only this initializer change in an isolated proof copy:
%LOCALAPPDATA%\ZnakeParityEvidence\crash-rebuild-20261205-033153
This is supplementary evidence, not the integration baseline and not a deployment. The live installed binaries at the time still predated Phase 2's null-RNG rebirth fix.

Mandatory acceptance: execute the full six-target build matrix in the candidate using the repository build.ps1: default Saver (.scr), -Widget, -Replay, -Headless, -ControlPanel, -Test. Verify each exit code and fresh binary hash/time, not merely the existence of stale binaries. -Test both compiles and executes. PowerShell 5.1 can turn expected native stderr into terminating errors when redirecting: capture process streams and actual exit codes correctly, do not hide real failures. Verify legacy absent field, explicit zero and fractional shrink persistence. Preserve the prior Phase 2 rebirth tests and its no-new-RNG behavior.

### C. S1 — P1: preserve unsaved progress on automatic dismissal

Review locations: ScreenOverlay.cs:784–809, controlpanel/ScreensaverStep.cs:144–149; trace Frame(), pointer/key/mouse dismissal, desktop switch, native shutdown, normal and interactive overlays, Program.cs, widget ownership, StateStore and JsonFiles. OnFormClosed calls Save() too late to veto; failure is traced and discarded while the profile lock can be released. The final review reproduced tick 1 in memory, tick 0 on disk and a close notification despite write failure.

Required contract:
- Final save happens before the point of irreversible close where feasible. Stop or pause further simulation while preserving the newest in-memory world. Avoid redundant writes and reentrant close/timer handlers. Release profile ownership only after successful save or a demonstrably recoverable durable outcome.
- Interactive mode: failed final save must retain recoverable in-memory state, notify the user clearly and allow retry after permissions/lock recover. No silent discard. Stop/close/restart must not claim success if the world was not saved or safely recovered.
- Normal Windows screensaver: input dismissal, desktop switch and system shutdown must not trap the user behind a fullscreen overlay, impede lock/security behavior or indefinitely block system shutdown. Design a bounded recovery mechanism (e.g. isolated, validated, atomically written recovery checkpoint when primary replacement fails) that preserves the newest tick when a writable recovery destination exists. If all writes are impossible, report the failure honestly and preserve in-memory state for as long as practical without compromising Windows dismissal. No impossible guarantee for forced termination, power loss or unavailable storage.
- If an emergency recovery format/path is used, make recovery deterministic, profile-scoped, validated with the existing checkpoint contract and documented. Never silently replace a newer valid primary with stale recovery; preserve the last known-good checkpoint and backup. Avoid leaking one world's state into another profile.
- Include S9 where needed: tick zero is a valid unsaved world. Track existence/dirty state separately from numeric tick equality; explicit save or close of a newly initialized paused world must persist the seed and world, including same-tick user changes where relevant. Do not pretend an absent checkpoint has already been saved.
- Trace parent panel restart/close and settings-dialog modal timer behavior. If S3 remains, state the remaining risk explicitly rather than triggering a new process or silently broadening the patch.

Mandatory evidence:
1. Reproduce baseline failed-save close using existing unshown/offscreen review probe. Inject failure (e.g. file replacement blocked), assert no successful close/discard is reported for interactive mode, latest tick remains available, prior disk checkpoint remains valid.
2. Restore access and retry. Load in a fresh store/process; compare newest tick, serialized world identity, exact tail/RNG state and relevant flags. Verify no duplicate close notification or ownership leak.
3. Test normal dismissal recovery without real fullscreen launch: injected write failure and recovery success; validate reopening and preference of latest valid primary/recovery. Also test recovery destination failure, repeated save failures, and deterministic handling of stale/corrupt recovery. If no suitable destination exists, prove truthful reporting and bounded safe dismissal.
4. Test initial paused tick-zero world, existing unchanged checkpoint, same-tick dirty settings/world changes, successful close, dispose paths and simulated system-shutdown boundary. No interactive freeze or indefinite retry.
5. Preserve widget and normal/interactive profile separation, existing save/restore semantics and all deterministic regressions.

Native Windows dismissal and real shutdown are manual acceptance items unless separately authorized. Do not simulate actual shutdown or open a full-screen overlay on the user's desktop. Label untested OS message-delivery behavior explicitly.

## 4. Verification and deliverables

Work in bounded steps A, B, C; capture each diff and focused red/green evidence before moving to the next. If the context is nearing capacity or a major blocker arises, finish the smallest coherent verified step and issue a continuation handoff rather than compaction or unverified broad changes.

Before delivery:
- Review the candidate diff independently using ce-code-review if available. Prioritize data loss, lock/race behavior, save failure, and scope creep. Do not count unrelated old findings as new regressions.
- Run all six build targets on the final candidate and the full safe CPU deterministic suite. Preserve the existing 1,037 checks and add meaningful checks. If a prior test must change because of the explicitly corrected contract, explain why. Inspect GPU-related rejection fixtures before running; do not execute device probes.
- Run targeted failure-injection and concurrency regressions separately; retain logs and exact commands. Test both normal and Original Berry AI save/resume fidelity where the changed persistence path can affect them.
- Verify live reviewed source hash comparison at end. No silent changes. No production binary replacement or process restart.
- Produce a clean candidate-to-baseline implementation patch including new tests and sources. Verify application against a copy of the exact dirty frozen baseline and compare resulting hashes. Record BOM/line-ending noise separately.
- Deliver: candidate path, patch, test/build matrix logs, focused repro logs, source and binary SHA-256 manifest, concise remediation report and a fresh-session independent verification handoff. Use unique names under the evidence root; a new pointer report under docs/parity is allowed, but do not overwrite historical reports.
- Report each X2, X1, S1 and associated S9 as FIXED / PARTIAL / NOT FIXED / BLOCKED, with file:line, evidence and residual risk. Explicitly identify whether S3 is still open. No claims of GPU parity or performance.

## 5. Stop condition and next assignment

Stop after delivering the isolated verified candidate and handoff. Do not deploy even if all checks pass. The next independent agent must challenge the implementation, especially accidental overwrites and failed saves, before any coordinated CPU release.

Remaining review queue stays in the authoritative final report, including X5 (replay output can overwrite checkpoint) and X10 (corrupt backup rotation): these are data-integrity findings in the next batch, not authorization to fix them here. The next coordinator should reassess their priority before a full production deployment. DeepSeek GPU reconciliation comes after the corrected CPU baseline is verified and approved. No GPU clearance is implied by this assignment.
