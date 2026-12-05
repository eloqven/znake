# Znake — Frame-relative simulation playback implementation

Date: 2026-11-30, Europe/Bucharest. Investigator: OpenAI GPT-6.2.
Assignment: docs/parity/2026-11-30-ticks-per-frame-handoff.md.
**Status: isolated feature candidate implemented and tested; not integrated. 377-snake rerun requires separate approval.**

## Provenance and boundaries

Repository D:\znake-widget-trial\source, feat/znake-control-panel, HEAD 90507ec2580373e5f8bd5214b95476328abea164.
Frozen baseline includes the existing three tracked GPU-related edits (44 insertions, 27 deletions). All work in:
`C:\Users\and_v\BCD Workspaces\2b2af5d9-3a49-44a6-b43f-4ab331ec80a1\ticks-per-frame`
- baseline/screensaver: frozen source.
- candidate/screensaver: feature source and builds.
- evidence/: original regressions, initial end-to-end results, resume and explicit CPU auto-render results.
- evidence-final/: final-code encoded and state parity verification, decoded tick sequences, binary manifest, shared source verification.
- patch-check/: isolated reconstruction from candidate patch.

77 frozen source files compared by SHA-256 to live repository at completion: zero mismatches. Shared tracked diff unchanged; no commits/pushes/production integration. No DeepSeek scratch files modified. No GPU gameplay or native D3D validation. **Coordination deviation:** the first short headless auto-render smoke test inherited existing automatic encoder selection; ffprobe identified h264_amf, so hardware video encoding (and potentially encoder probes) occurred despite the CPU-only validation constraint. Immediately added explicit headless --encoder and repeated the same smoke with --encoder cpu (libx264 confirmed). All dedicated new encoded-frame verification runs were CPU-only. No sustained performance certification attempted.

## Implementation and policy

FrameRatio.cs uses reduced BigInteger numerator/denominator, exact decimal or fraction text (e.g. 1/60), no accumulated double drift. Reject invalid/nonpositive/nonfinite ratios; only representational limits (e.g. 64-bit total frame count), no arbitrary UI cap. FPS editable independently and positive finite. For initial tick I, final tick F, elapsed ticks D=F-I, positive ratio r and frame index f:
- displayed tick = I + min(D, floor(f*r))
- frames = ceil(D/r)+1
- nominal duration = frames/FPS.
Frame 0 shows initial state. Final frame shows final state exactly once, including if r>1 skips it. A fractional r repeats state; >1 intentionally samples; no interpolation. At 30 FPS, r=1 means 30 tick transitions per video second away from endpoints; r=1/60 means 0.5 ticks/s. The extra endpoint frame holds the final state for one frame interval.

World.StepSeconds remains 0.08 seconds; no changes to World, Snake, Ecology, RNG or checkpoint validator. The capture-only change affects log bytes and hence ShowLogOffset; it is not a gameplay change.

ShowLog.cs: exact per-tick recording bypasses floating-point nextSnapshot threshold when cadence <= World.StepSeconds; initial and final state captured by existing runner calls; perTick start metadata. Headless defaults to exact capture; --per-tick explicit, --snapshot 0.08 supported, old larger intervals still available as sparse compatibility recording. Resume retains run-info cadence unless overridden. Extinction still records every tick. Headless accepts --fps, --ticks-per-frame and --encoder; emits equivalent rerender script. Explicit ratio with sparse snapshot interval rejected. Sparse legacy logs cannot be upgraded by relabeling; exact replay checks actual tick continuity.

ShowReplay.cs: default FPS 30 and ratio 1. --ticks-per-frame supports fractions; --legacy-speed explicit compatibility path (old --speed alias and older hold/game-time command lines recognized with compatibility message and legacy 12.5 default). Refuse mixed legacy speed and explicit ratio. Frame-relative path shared across regular/extinction; stream frames with bounded memory and repeat already-painted scene pixels, not a full in-memory log or PNG per frame. Validate the entire contiguous tick range first; hold read lock during validation/encoding, refuse active writer; malformed records and gaps fail. Deduplicate same-tick snapshots from finalization/resume; use latest state, preserve same-tick fall event, clear stale intermediate complete flag when later ticks exist. Fall flash follows the mapped tick: repeats during repeated state, omitted if a tick is intentionally skipped. Final state always emitted once. No retroactive sparse reconstruction. CPU frame-mode regular rendering retains original dimensions with even padding; extinction keeps existing 1920x1080 letterbox output. Writes MP4-adjacent .render.json with exact canonical ratio, FPS, first/final ticks, frame count. Warnings for large frame counts/FPS; atomic temporary video replacement as in existing stream path.

AppSettings/RenderStep/HistoryStore: new 30 FPS, ratio 1; explicit versioned migration resets old speed settings to requested new defaults rather than translating legacy speed. Arbitrary editable text fields with presets, fraction input, derived ticks/s label. Existing legacy speed metadata field retained for read compatibility. Render history persists ratio; UI warns/asks before large estimated exports; invalid input rejected, rerender doesn't rerun simulation. Setup always requests --per-tick; previous snapshot-seconds UI now labeled Preview refresh (s), still used by RunStep's live latest-snapshot monitoring. This preview is not a playback timeline and is independently polled/throttled; no frame-sequence player added to it. Manual interactive GUI testing not performed; compilation and settings/CLI tests passed.

## Verification

Frozen baseline full suite: PASS 719 deterministic screensaver checks.
Final candidate full suite: PASS 887 deterministic screensaver checks. Headless, ShowReplay and ControlPanel builds succeeded under warnings-as-errors. Initial candidate had 886 checks before adding intermediate resume-complete flag test. One wrapper invocation failed because PowerShell Stop treated expected native stderr from negative tests as terminating; retry with Continue exited 0 and verified 887 checks. Old legacy rendering tests remain passing. Tests/FramePlaybackTests.cs covers exact sequence, rational 1/60, >1 endpoint, zero-step, nonzero initial tick, decimal canonicalization, small values, invalid input, sparse rejection, same-tick fall/duplicate resume, intermediate complete marker, migration and independent settings. RenderHistoryTests updated for new explicit ratio and metadata persistence.

Final-code actual CPU headless: small 4-snake 192x160 fixture, square 8, random spawn, seed 20261127, no saved snake. New default logs every tick 0..3. Copy each initial checkpoint and resume both frozen baseline and candidate to tick 12, same saved game clock and --snapshot 0.08; compare raw serialized gameplay excluding only savedUtcTicks and ShowLogOffset. Both modes exact.
| Mode | final tick | moves | RNG |
|---|---:|---:|---:|
| normal | 12 | 4 | 1494239455 |
| Browser Berry | 12 | 48 | 1358780761 |
Candidate distinct log ticks 0..12, no gaps. Separate candidate resume without explicit cadence also 0..12. This demonstrates state and RNG parity on exercised cases, not exhaustive gameplay equivalence. No physics code changed.

Final-code encoded test: synthetic four distinct scenes at ticks 10,11,12,13, color marker at each tick; separate tick-11 fall overlay. CPU libx264. ffprobe counts actual frames and frame rate. Decode every output frame to RGB, identify correct tick marker and verify white flash iff tick 11. All passed:
| FPS | ticks/frame | count | nominal duration seconds |
|---:|---:|---:|---:|
| 30 default | 1 default | 4 | 4/30 |
| 30 | 0.5 | 7 | 7/30 |
| 30 | 2 | 3 | 3/30 |
| 30 | 1/60 | 181 | 181/30 |
| 48 | 0.5 | 7 | 7/48 |
| 24 | 1.5 | 3 | 3/24 |
Exact encoded tick sequence and overlay passed all six. ffprobe stream duration of 7 frames at 30 was 0.233008 rather than mathematical 0.233333 (small muxer rounding); counts and declared frame rate correct. Synthetic extinction mode with same log and 30 FPS, ratio 2: 1920x1080, 3 frames, decoded ticks 10,12,13. Sparse log with ticks 10 and 13 rejected exit 1, no output created; explicit --legacy-speed successfully encoded sparse log. Headless auto-render with --encoder cpu --fps 48 --ticks-per-frame 0.5 produced 7 frames, rate 48/1, encoder Lavc62.11.100 libx264, metadata exact 1/2 and replay script propagated ratio/FPS/encoder. Conflicting explicit ratio/sparse cadence rejected exit 2 (wrapper inherited expected exit 2, both assertions passed). Initial auto-encoder deviation described above.

Evidence:
`C:\Users\and_v\BCD Workspaces\2b2af5d9-3a49-44a6-b43f-4ab331ec80a1\ticks-per-frame\evidence\baseline-regression.log`
`C:\Users\and_v\BCD Workspaces\2b2af5d9-3a49-44a6-b43f-4ab331ec80a1\ticks-per-frame\evidence\candidate-final-regression-retry.log`
`C:\Users\and_v\BCD Workspaces\2b2af5d9-3a49-44a6-b43f-4ab331ec80a1\ticks-per-frame\evidence-final\verify-frame-playback.ps1`
`C:\Users\and_v\BCD Workspaces\2b2af5d9-3a49-44a6-b43f-4ab331ec80a1\ticks-per-frame\evidence-final\encoded-results.txt`
`C:\Users\and_v\BCD Workspaces\2b2af5d9-3a49-44a6-b43f-4ab331ec80a1\ticks-per-frame\evidence-final\headless-parity.txt`
`C:\Users\and_v\BCD Workspaces\2b2af5d9-3a49-44a6-b43f-4ab331ec80a1\ticks-per-frame\evidence-final\extinction-decoded-ticks.txt`
`C:\Users\and_v\BCD Workspaces\2b2af5d9-3a49-44a6-b43f-4ab331ec80a1\ticks-per-frame\evidence\resume-and-autorender.txt`
`C:\Users\and_v\BCD Workspaces\2b2af5d9-3a49-44a6-b43f-4ab331ec80a1\ticks-per-frame\evidence\auto-render-cpu-final.txt`
`C:\Users\and_v\BCD Workspaces\2b2af5d9-3a49-44a6-b43f-4ab331ec80a1\ticks-per-frame\evidence-final\shared-source-verification.csv`
`C:\Users\and_v\BCD Workspaces\2b2af5d9-3a49-44a6-b43f-4ab331ec80a1\ticks-per-frame\evidence-final\candidate-binaries-sha256.csv`

## Candidate patch and coordinator handoff

Patch: `C:\Users\and_v\BCD Workspaces\2b2af5d9-3a49-44a6-b43f-4ab331ec80a1\ticks-per-frame\2026-11-30-ticks-per-frame-candidate.patch`
SHA-256: 359F7801B2536AC0A22E221AC42676B8E84AEF58C821A96ACC7F6C7D67CCDAFF
52,308 bytes, 11 files, +351/-73. git apply --check --ignore-space-change passed on scratch baseline. Actual scratch apply reconstructed all 11 candidate files (text equality modulo line endings/trailing whitespace). Not applied to shared repository.

Candidate runnable binaries:
`C:\Users\and_v\BCD Workspaces\2b2af5d9-3a49-44a6-b43f-4ab331ec80a1\ticks-per-frame\candidate\screensaver\out\ZnakeHeadless.exe`
`C:\Users\and_v\BCD Workspaces\2b2af5d9-3a49-44a6-b43f-4ab331ec80a1\ticks-per-frame\candidate\screensaver\out\ShowReplay.exe`
`C:\Users\and_v\BCD Workspaces\2b2af5d9-3a49-44a6-b43f-4ab331ec80a1\ticks-per-frame\candidate\screensaver\out\ZnakeControlPanel.exe`

Review before integration: reconcile HeadlessShow.cs changes with DeepSeek's candidate safety patch and separate CPU snapshot guard; do not overwrite either. Verify existing GPU repairs unchanged. UI manual smoke test and high-volume log size/preview responsiveness still outstanding; exact capture increases persistence cost, so previous sparse-log performance baselines are not comparable to per-tick capture. Do not mix playback feature with performance certification or GPU-authoritative architectural decision. Full GPU goal remains independent. No live device/GPU gameplay.

377 snakes, 8 px/cell requested only after approval. No such run performed. After explicit approval, choose source background/settings and duration or extinction termination; run candidate CPU headless with --per-tick --cast 377 --square 8 --spawn random --no-replay, fixed seed and explicit saved-snake choice; ensure output folder new; verify contiguous tick range from initial to final, then render with ShowReplay --fps 30 --ticks-per-frame 1 --encoder cpu; ffprobe actual frame count and rate. Coordinate resource-heavy export/benchmarks separately. The patch can be reviewed and staged independently; do not integrate without validation/authorization.
