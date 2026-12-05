# Znake — independent current-state code review handoff

Date: 2026-12-05 (Europe/Bucharest)
Role: independent Codex reviewer, not implementation agent.
Repository: D:\znake-widget-trial\source
Observed branch: feat/znake-control-panel
Observed HEAD: 90507ec2580373e3f8bd5214b95476328abea164

## 1. Assignment

Review the actual current project, not just HEAD or the last pull request. Include staged, unstaged and relevant untracked sources, current executable provenance and interactions between components. Find correctness, numerical, persistence, lifecycle, concurrency, performance and maintainability defects. Prioritize user-visible bugs, silent data loss and simulation fidelity over stylistic preferences.

Read applicable AGENTS.md and project instructions. Use the installed $ce-code-review skill if available. This is a review-only assignment, not authorization to repair. Use independent evidence rather than treating prior assistants' claims or passing tests as proof.

The user explicitly prefers smaller bounded jobs to avoid repeated context compaction. Complete phase 1 in the first session, report findings and write a continuation handoff; stop before phase 2. Subsequent phases are separate review sessions, each requiring the user's go-ahead. If context becomes constrained, finish the smallest coherent subtask and save a pointer-first handoff with $ce-handoff if available.

## 2. Safety and isolation

- Do not modify live sources, binaries, presets, configuration, checkpoints, registry or running simulations. No install, production build, git reset/clean/stash/checkout, commit, push or dependency upgrades.
- The dirty working tree is intentional and includes concurrent contributions. Never assume untracked files are disposable or that HEAD describes the installed release.
- Create a unique review directory under %LOCALAPPDATA%\ZnakeParityEvidence. Copy the complete relevant source tree (including untracked source) to a scratch location before building. Keep logs, source manifests, diffs and tests there. A new review report or continuation in docs/parity is allowed; do not overwrite existing reports.
- Do not launch the fullscreen overlay on the user's desktop, change the active screensaver or stop any existing process. Use isolated profile directories and off-screen UI fixtures where safe.
- No GPU device creation, upload, dispatch, probe or GPU gameplay without explicit bounded exclusive clearance. CPU-only compilation and static inspection are allowed. Inspect test paths before executing so no GPU initialization occurs. Do not equate CPU fallback with GPU success.
- Keep DeepSeek's GPU evidence and the independent OpenCode GPU candidate intact. No merging their work or copying an old candidate back over current sources.
- Do not alter the user's custom Codex/OpenCode installation. No installing skills or tools into it.
- Stop rather than bypass any permission or safety gate.

## 3. Verified starting state and provenance

At handoff preparation, git status showed 33 modified tracked files (git diff --stat: 1,061 insertions, 391 deletions) plus relevant untracked sources. Recheck on arrival; the project may have advanced. Especially include FrameRatio.cs, LengthArithmetic.cs, controlpanel/FloatingLayerControls.cs, PanelLayout.cs, ScreensaverStep.cs, tests/ExactTailArithmeticTests.cs, FractionalTailTests.cs, FramePlaybackTests.cs and VineRegenerationTests.cs. Inspect git diff --cached, git diff and git ls-files --others --exclude-standard. Record line-ending/BOM-only changes separately from semantic changes.

Machine-local evidence root: %LOCALAPPDATA%\ZnakeParityEvidence
- screensaver-tab-20261204-231629\tests.log: verified saved result PASS 1022 deterministic screensaver checks.
- screensaver-tab-rollback-20261204-231840\manifest.json: nine-file installation/rollback manifest. Installation reported success and responsive panel PID 21248 at that time; PID is historical, not current.
- vine-regeneration-experiment-20261204-225542\integrated-tests.log: PASS 1021; experiment-tests.log: PASS 1016.
- vine-regeneration-rollback-20261204-225946\manifest.json: twelve-file deployment/rollback manifest.
- panel-header-fix-20261204-224156: separate layout candidate. Do not assume it was deployed. The current MainForm.cs still hides the old reparented header; compare actual live code against the candidate and latest user intent.
- panel-revision-rollback-20261204-223934 and 2026-12-04-panel-revision-222322: earlier UI revision evidence.
- 2026-12-01-cpu-release-rollback, 2026-12-01-cpu-integration-stage and 2026-11-30-deepseek-round2: prior release and GPU evidence.
- %LOCALAPPDATA%\Temp\opencode\znake-gpu-continuation-20261201: separate GPU worktree (existence confirmed, current completion state not verified). Inspect its handoff and reports read-only; do not infer status from old notes.

Repository references (relative to root):
- docs/parity/2026-12-01-cpu-release-integration-report.md
- docs/parity/2026-12-01-fractional-tail-arithmetic-report.md
- docs/parity/2026-12-01-fractional-tail-arithmetic-verification.md
- docs/parity/2026-11-30-ticks-per-frame-report.md
- docs/parity/2026-11-30-deepseek-round2-report.md
- docs/parity/2026-12-01-gpu-continuation-handoff.md
- docs/parity/2026-11-29-architecture-decision-record.md
- docs/plans/2026-11-29-0521-feat-znake-family-vision-population-fruit-growth-plan.md
- docs/plans/2026-11-29-0909-feat-znake-complete-gpu-simulation-plan.md

Prior results are evidence of earlier builds, not a fresh verification of today's complete source. Check SHA-256 manifests and installed executable/source drift across ControlPanel, Headless, ShowReplay, .scr and Widget. The last screensaver deployment did not replace the standalone widget, replay or headless binaries. Determine whether this creates actual behavioral skew; do not rebuild them in place.

## 4. Review sequence — one phase per session

### Phase 1 — screensaver integration and Control Panel lifecycle (start here)

Scope: screensaver/controlpanel/ScreensaverStep.cs, MainForm.cs, Theme.cs, SettingsDialog.cs, ScreenOverlay.cs, Program.cs, StateStore.cs, AgentControl.cs and relevant tests. Read neighboring code only as needed.

Recent intent: independent fifth Screensaver tab, normal Windows mode versus controllable interactive desktop mode, start/stop, pause/resume, single tick, save, speed, vine shrink/regeneration and existing graphics/rules/birth gene editor. Keep screensaver, widget and recorded worlds independent. Preserve ordinary Windows input-dismiss behavior. Support both light and dark themes. Do not introduce a second engine or unnecessary continuous polling.

The first version was installed; fullscreen/interactive desktop behavior was not practically verified. Live embedded preview, editing individual live snake genes and Windows automatic activation controls are deferred features, not completed functionality.

Investigate (hypotheses, not confirmed bugs):
- Ownership and disposal of StateStore, overlay, timers, normal child process; double close, failure during startup, FormClosed reentrancy, close/save failure, shutdown, restart, other instances and profile-lock race.
- Whether interactive overlay covers the controls or steals input; Z-order, click-through, exit affordance, escape path, Windows mode dismissal and multi-monitor behavior. Do not launch it on the live desktop.
- Settings read/write ordering, lock acquisition before reads, stale settings, atomic saves, external config dialog, invalid/huge numeric inputs, speed zero vs debug pause, single stepping and save-with-no-tick changes.
- Static Ecology.VineShrinkRate and in-process cross-contamination between independent simulations; settings application on initial world creation/resume; profile isolation and checkpoint ownership.
- Toolbar sizing/wrapping, inactive tab work, light/dark palette propagation including dialogs and overlay, DPI/zoom/minimum size and layout regression. Check whether the prior header fix was actually installed.
- Existing tests cover limited isolated settings and layout behavior; determine which lifecycle assertions are missing.

Deliver phase 1 findings and evidence, plus recommended minimum regression fixtures. Run focused CPU-only fixtures if safe and worthwhile. Do not repair.

### Phase 2 — ecology, genetics, world persistence

Scope: Ecology.cs, World.cs, ColorField.cs, Genes.cs, StateStore.cs, Snake.cs, relevant runner/settings and VineRegenerationTests.

User intent: zero natural shrink means no natural decay, not necessarily eternal vines because fruit still costs nutrients. Regeneration is opt-in and happens only when a vine has no own fruit on screen. Use inherited SquareRecovery, local underlying color compatibility and existing night expression; no separate vine genome. Do not enable all proposed 45 gene reinterpretations.

Inspect actual formula: when active, fruit count zero and field exists, recovery = max(0, Express(SquareRecovery,0,night)); fraction = Unit(recovery * Unit(1 - Rgb.Distance(square.Tone, BackgroundAt(position))) * seconds); each square capped at Peak after decay. Check ordering, disappearing squares, inactive vines, fruit ownership, zero/negative/huge rates, local background vs tinted display, night behavior, mutation/fusion and numerical stability. Examine whether different shrink rates should affect net regeneration and whether test fixtures mask extinction or fruit production effects. Verify same-seed repeatability, no extra RNG draws, legacy mode/checkpoint compatibility, preset and CLI round-trip and global-vs-world setting isolation. Check whether current tests actually verify realistic multi-vine runs.

### Phase 3 — exact-tail arithmetic, simulation and replay fidelity

Scope: Snake.cs, LengthArithmetic.cs, FrameRatio.cs, World.cs, StateStore.cs, ShowLog.cs, tools/HeadlessShow.cs, tools/ShowReplay.cs and parity tests.

Respect canonical v3 exact-tail semantics, including tiny nonzero awards, carry/borrow and full-body geometry. Investigate serialization boundaries, resumed determinism, RNG, normal and Original Berry AI, fractional ticks/frame (e.g. 1/60), default 30 FPS and 1 tick/frame, 0.08-second engine step, frame mapping and missing recorded states. Rendering must not change simulation physics. Inspect streaming and cancellation, checkpoint/replay version compatibility, overflow, resource limits and evidence of first divergence. Compare CPU reference using identical state and seed; avoid GPU execution.

### Phase 4 — Run/Render/History, UX and performance

Scope: controlpanel/RunStep.cs, RenderStep.cs, SetupStep.cs, HistoryStore.cs, GridPreview.cs, FloatingLayerControls.cs, PanelLayout.cs, Theme.cs, GdiGridRenderer.cs, GpuGridRenderer.cs, AppSettings.cs, MainForm.cs and relevant replay code.

User intent: separate Run, Render and History tabs (merging Render and History slowed the panel); minimal header and maximal preview area; controls floating over preview without solid background; contrast against scene, optional background and opacity; light/dark support; existing presets retained. Original Berry AI label; zoom options include 5 and 55 where previously requested. Review against actual code and clarify any mismatch rather than assuming all requests shipped.

Check UI-thread IO, repeated rendering/layout invalidation, history enumeration, polling when hidden, bitmap/GDI disposal, snapshot races, cancellation and process cleanup, settings migration, old presets and export provenance. Measure before optimizing; preserve deterministic behavior. No heavy benchmark on live processes.

### Phase 5 — GPU architecture and integration audit (static/CPU-only)

Scope: gpu/GpuSimulation.cs, GpuWorld.cs, SimulationRuntime.cpp, SimulationTurns.hlsl, associated docs and separate GPU candidate. Coordinate with other agent; inspect latest evidence instead of assuming previous open defects persist. Review ABI, live counts, resource lifetimes, bounds, stale outputs, fruit ID indexing, exact-tail CPU-authoritative boundary, backend evidence and fail-closed behavior. Distinguish code in live tree from scratch candidate. Do not run any GPU API/device tests without clearance. Do not call an unverified GPU candidate production-ready.

## 5. Evidence and reporting standard

For each phase:
1. Record branch/HEAD, dirty-file inventory, hashes of reviewed sources, timestamp and candidate path. Check for source drift at the end.
2. Identify invariants and trace actual call paths. Review tests for assertions and coverage; do not infer correctness from test count.
3. Produce findings ordered by severity (P0 critical, P1 high, P2 medium, P3 low). Each finding must have a concise title, exact file:line range, actual behavior, triggering conditions, impact, supporting evidence/reproducer, confidence, suggested minimal fix and proposed regression test. Mark unverified hypotheses separately. Avoid duplicate findings and speculative style complaints.
4. Distinguish tested, inspected, inferred, not tested and blocked. Record command, exit status, output location and tool limitations. If no actionable issues found, say so plainly and state coverage gaps.
5. Provide prioritized remediation recommendations, but no implementation. Write the report under docs/parity or unique evidence directory; include source fingerprints. End with a continuation note specifying the next bounded phase and what not to repeat.

Build context: Windows PowerShell 5.1 and .NET Framework csc.exe; screensaver/build.ps1 supports -Test, -ControlPanel, -Headless, -Replay, -Widget and no switch for .scr. -Test builds and runs the suite. Only use these commands in the isolated copy after verifying CPU-only safety. Existing replay tests may require FFmpeg; report missing dependencies rather than silently installing them.

## 6. First response and stop condition

Orient briefly, verify current source and instructions, then execute phase 1 only. Write the review report and continuation handoff, give their exact paths and concise findings summary. Stop. Do not start phase 2, fix findings, merge or deploy anything without explicit user authorization.
