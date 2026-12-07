# GPU replay rendering — Phase 1 export benchmarks (CPU-only)

Date: 2026-12-08
Status: Phase 1 plumbing, diagnostics, and CPU benchmarks complete; GPU work blocked on an explicit idle GPU slot.
Candidate: `feat/gpu-replay-rendering` in `D:/znake-widget-trial/gpu-replay-work` (parent checkpoint `481e9ac`).
Evidence: `C:\Users\and_v\AppData\Local\ZnakeParityEvidence\gpu-replay-m1-20261207-235604\`.

## Scope and safety

- CPU reference export only. No GPU device was created, no hardware encoder was
  probed, and no long GPU benchmark was run.
- Inputs were copied read-only into the evidence folder. Real runs, production
  binaries, user presets, checkpoints, and GPU simulation state were not modified.
- Every benchmark used `--encoder cpu`, which selects `libx264 -preset medium -crf 18`.
- Encoder diagnostics used `--probe none`; advertised hardware encoders were listed
  but never launched.
- The original checkout `D:/znake-widget-trial/source` remains untouched.

## Implementation under test

- Frame-relative replay keeps the exact rational tick-to-frame mapping
  (`--ticks-per-frame`, `FrameRatio`, final state always emitted once).
- Bounded producer/consumer pipeline with reusable BGRA buffers and one writer
  thread. Depth is `--pipeline-depth 1..8`, default 2.
- `HudPainter` reuses its font, mask bitmap, mask `Graphics`, and measurement
  surface; `HudMaskReuseIsPixelExact` proves pixel equality against a fresh mask.
- Separate timing for validation, draw, HUD, readback, pipe write, queue wait,
  encoder+mux+finalize, and overlap.
- Encoder diagnostics CLI: `--encoder-diagnostics`, `--ffmpeg`, `--probe
  none|nvenc|amf|qsv|all`, `--report`. The report captures FFmpeg version,
  advertised H.264 encoders, hwaccels, bounded stderr (2048 chars), exit code,
  timeout, start error, not-advertised status, and a compact fallback reason.
- Encoder CPU is now measured with a Windows job object. This matters because the
  configured `ffmpeg.exe` is a Chocolatey shim that launches the real encoder as a
  child; measuring only the started process under-reported encoder CPU by roughly
  two orders of magnitude. Sidecars now record `encoderCpuSource` (`job` or
  `process`) and `encoderProcesses`.
- `RenderStep` and `HistoryStore` carry the new provenance fields. The Control
  Panel target compiles; it has not been deployed.

## Timing definitions

| Field | Meaning |
| --- | --- |
| `validationSeconds` | Read and validate the whole log, build the shared scene list. |
| `encodeSeconds` | Wall time of the streaming loop, including writer drain and encoder exit. |
| `paintSeconds` | Wall time spent in GDI scene painting on the producer thread. |
| `hudSeconds` | Wall time spent painting the HUD. |
| `readbackSeconds` | Wall time copying the composed `Bitmap` into the pipe buffer. |
| `pipeSeconds` | Wall time blocked writing raw BGRA into FFmpeg's stdin. |
| `queueWaitSeconds` | Wall time the producer waited for a free pipeline buffer. |
| `encodeMuxFinalizeSeconds` | `encodeSeconds` minus producer busy and queue-wait time (encoder, mux, faststart, drain). |
| `overlappedSeconds` | Producer busy + pipe + queue time that overlapped encoder wall time. |
| `renderCpuSeconds` | Process CPU time of `ShowReplay` during streaming. |
| `encoderCpuSeconds` | CPU time of the encoder job tree (shim + real FFmpeg). |
| `encoderCpuCores` | `encoderCpuSeconds / encodeSeconds`. |
| `throughputFps` | `frameCount / encodeSeconds`. |
| `realtimeFactor` | `outputDurationSeconds / encodeSeconds`; >1 is faster than real time. |
| `totalSeconds` | Validation + encode + publication, measured from export entry. |

## Environment and inputs

| Item | Value |
| --- | --- |
| CPU | AMD Ryzen 5 3550H, 4 cores / 8 logical processors |
| RAM | 15.8 GB |
| OS | Windows 10 Pro 10.0.19045 |
| FFmpeg | 8.0.1-essentials_build-www.gyan.dev |
| FFmpeg path | `C:\ProgramData\chocolatey\bin\ffmpeg.exe` (shim) |
| Real FFmpeg | `C:\ProgramData\chocolatey\lib\ffmpeg\tools\ffmpeg\bin\ffmpeg.exe` |
| ShowReplay SHA256 | `6F9979129E6B4F3B00BD80B47069E21A17BBE6E25644CC73E7D4DE5D9B32C7D6` |
| Busy log SHA256 | `D24374324FC6C6DFEED0DBB787A2483775CF0406CD45B249D08B775AC64378B4` |
| Extinction log SHA256 | `AA6B5B8CF9C819703582C88B4761E29A862C55146C155974BABEC909BEDEDFC4` |
| Background SHA256 | `223DE78BDB0BA08874FF25BDA639C77937B8010229C38E7A1256AD6F415408BE` |

| Recording | Source | Ticks | 8 ticks/frame | Full rate |
| --- | --- | --- | --- | --- |
| Busy, 120 s | `987-snakes-120s-20261128-201304-5104f4` | 0..1500 | 189 frames, 6.300 s | 1501 frames, 50.033 s |
| Extinction | `987-snakes-extinction-20261128-211211-35afac` | 0..2231 | 280 frames, 9.333 s | 2232 frames, 74.400 s |

The extra frame is the guaranteed final-state emission.

## Commands

Sampled matrix (repeated for `--pipeline-depth 1` and `2`):

```powershell
ShowReplay.exe --log <copied-log> --out <evidence>\runs\<name>.mp4 `
  --encoder cpu --ticks-per-frame 8 --fps 30 --pipeline-depth 2
```

Full-rate runs:

```powershell
ShowReplay.exe --log <copied-log> --out <evidence>\runs\<name>.mp4 `
  --encoder cpu --ticks-per-frame 1 --fps 30 --pipeline-depth 2
```

Safe diagnostics (no hardware probe):

```powershell
ShowReplay.exe --encoder-diagnostics --probe none `
  --report <evidence>\encoder-diagnostics.json
```

## Results — 8 ticks/frame (sampled export)

| Run | Frames | Wall s | Validation s | Encode s | Paint s | HUD s | Readback s | Pipe s | Queue s | Enc+mux s | Throughput fps | Render CPU s | Encoder CPU s | Encoder cores |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| busy, depth 1 | 189 | 30.649 | 24.02 | 6.22 | 5.06 | 0.10 | 0.22 | 0.26 | 0.00 | 0.84 | 30.38 | 4.59 | 25.77 | 4.14 |
| busy, depth 2, run 1 | 189 | 32.219 | 24.55 | 7.04 | 5.73 | 0.11 | 0.23 | 0.27 | 0.00 | 0.98 | 26.83 | 4.88 | 26.61 | 3.78 |
| busy, depth 2, run 2 | 189 | 31.370 | 24.50 | 6.42 | 5.23 | 0.10 | 0.22 | 0.27 | 0.00 | 0.88 | 29.43 | 4.95 | 25.66 | 4.00 |
| extinction, depth 1 | 280 | 38.052 | 29.30 | 8.34 | 6.96 | 0.13 | 0.35 | 0.39 | 0.00 | 0.90 | 33.59 | 6.72 | 31.06 | 3.73 |
| extinction, depth 2, run 1 | 280 | 39.082 | 29.83 | 8.80 | 7.35 | 0.13 | 0.37 | 0.41 | 0.00 | 0.94 | 31.81 | 6.81 | 30.91 | 3.51 |
| extinction, depth 2, run 2 | 280 | 38.191 | 29.94 | 7.83 | 6.52 | 0.12 | 0.31 | 0.38 | 0.00 | 0.87 | 35.76 | 6.66 | 30.36 | 3.88 |

Validation is 78–79% of wall time at this sampling rate. The streaming stage itself
runs at 27–36 fps and overlaps painting with encoding.

## Results — full rate (one tick per frame)

| Run | Frames | Output s | Wall s | Validation s | Encode s | Paint s | HUD s | Readback s | Pipe s | Queue s | Enc+mux s | Throughput fps | Realtime | Render CPU s | Encoder CPU s | Encoder cores |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| busy | 1501 | 50.03 | 70.738 | 24.73 | 45.54 | 40.76 | 0.71 | 1.71 | 1.99 | 0.01 | 2.35 | 32.96 | 1.10 | 40.86 | 126.47 | 2.78 |
| extinction | 2232 | 74.40 | 94.783 | 29.33 | 65.01 | 57.85 | 1.02 | 2.69 | 2.99 | 0.02 | 3.43 | 34.33 | 1.14 | 55.77 | 173.45 | 2.67 |

At full rate validation falls to 31–35% of wall time. The CPU reference exports
about 1.10–1.14x real time on this machine. Painting is ~89% of streaming wall
time; HUD is negligible; readback and pipe writes are a few percent; queue wait is
effectively zero.

## Pipeline depth

- Depth 1 and depth 2 produced byte-identical MP4s for both recordings.
- Throughput difference is within run-to-run noise (busy 30.4 vs 26.8–29.4 fps;
  extinction 33.6 vs 31.8–35.8 fps).
- Pipe writes total 0.26–0.41 s and queue wait is zero, so the pipe is not the
  bottleneck. Depth 2 remains the bounded default for one-frame overlap and
  memory safety; it is not a measured speedup at this scale.
- Depth 1 is a valid lower-memory mode and preserves the same frames.

## Correctness evidence

- Full suite: `PASS 1279 deterministic screensaver checks` (baseline 1260; +19
  checks across diagnostics, pipeline, HUD, metadata, and encoder-job accounting).
- `ffprobe` confirms 189 / 1501 / 280 / 2232 frames at 1920x1080, 30 fps, H.264,
  with the expected 6.300 / 50.033 / 9.333 / 74.400 s durations.
- SHA256 of depth-1 and depth-2 outputs is identical:
  - busy: `76063FE6A824FBD513E437179A1287FB1035F5735175A2BB25D24278778D6157`
  - extinction: `97B32DBACE1CFF21D7C4F2FC771BEC5242F934A6A79C5CA0C2C70F58E9D09C94`
- `HudMaskReuseIsPixelExact` passes.
- Metadata/history round-trip covers every new timing and provenance field.

## Encoder diagnostics (`--probe none`)

Report: `encoder-diagnostics.json` in the evidence folder.

- `probe: none`, `deviceSelection: ffmpeg-default`.
- Advertised H.264 encoders: `h264_amf`, `h264_mf`, `h264_nvenc`, `h264_qsv`,
  `h264_vaapi`.
- Compiled hwaccels: `cuda`, `vaapi`, `dxva2`, `qsv`, `d3d11va`, `d3d12va`, `amf`.
- No probe process was launched; hardware availability is advertised, not verified.

## Findings

1. **Validation dominates sampled exports.** At 8 ticks/frame, 24–30 s of the
   30–39 s wall time is spent reading and validating the log. At full rate the
   same cost is amortized to 31–35%.
2. **The CPU reference is already faster than real time at full rate** (1.10–1.14x),
   with painting as the largest streaming cost and the encoder using ~2.7 cores.
3. **Pipeline depth 2 is not a measurable speedup here.** The bounded writer keeps
   memory predictable and preserves exact frames, but the pipe is not saturated.
4. **Encoder CPU accounting was untruthful before this milestone.** The Chocolatey
   shim made the sidecar report 0.03–0.09 encoder CPU-seconds (about 0.006 cores).
   Job-object accounting now reports 25–31 CPU-seconds for sampled runs and
   126–173 for full-rate runs, with `encoderCpuSource: "job"` and 3 processes.
5. **First-run conditions roughly doubled validation time.** The first matrix
   measured 49.5 s validation for the busy log; later runs measured ~24.5 s.
   The benchmark did not isolate file-cache warmth from concurrent post-copy
   activity, so future reports must state first-run versus warm-run conditions
   rather than attributing the difference to one cause.
6. **No GPU claim is made.** GPU rendering, hardware encoders, and shared-texture
   interop remain unmeasured and blocked.

## Blockers and next steps

- **Blocked:** true D3D11 offscreen rendering, CPU/GPU parity measurements, hardware
  encoder probes (`--probe nvenc|amf|qsv|all`), and GPU-resident encode paths
  require an explicitly granted idle GPU slot. No GPU device has been created.
- **Next CPU optimization:** reduce the single full-log decode/validation cost with
  a safe indexed or streamed scene reader. Acceptance must preserve exact frame
  counts/order, final-state emission, duplicate/fall-flash handling, and the
  one-decode retry path; benchmark cold and warm cache separately.
- **Panel:** build succeeds; deployment waits for independent review.
- **Review:** run `$ce-code-review` on the milestone diff, then `$ce-handoff`.

## Evidence index

`C:\Users\and_v\AppData\Local\ZnakeParityEvidence\gpu-replay-m1-20261207-235604\`

- `environment.txt` — machine, binary, and input hashes.
- `busy/`, `extinction/` — read-only log and background copies.
- `runs/` — post-fix MP4s, sidecars, stdout/stderr.
- `runs-pre-job-fix/` — first matrix retained to document the shim CPU defect.
- `bench-runs.txt`, `bench-runs-full.txt` — wall times and exact commands.
- `encoder-diagnostics.json`, `encoder-diagnostics.log` — safe diagnostics.
- `run-bench.ps1`, `run-bench-full.ps1` — reproducible runners.
