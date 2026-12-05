# Znake round 2 — independent correctness and GPU safety review

**2026-11-30.** Initial review and scratch work carried forward from DeepSeek V4.1 Flash Free (`opencode`, per the session checkpoint). Final verification and this report: GPT-6.2 Sol (`openai/gpt-6.2-sol`). No production source edits, integration, commit, or push. Existing shared-tree repairs were not used as the frozen reference or modified by this review.

| Gate | Verdict |
|---|---|
| CPU parity for performance patches 01–03 | **Pass for the tested fixtures.** Not a full-suite or performance certification. |
| GPU API/memory safety | **Not cleared.** Static review only; the candidate improves several bounds but has open API and lifecycle gaps. |
| GPU backend identity | **Unverified.** The frozen host writes `CPU` in progress even on the GPU path; a successful probe is not evidence that a gameplay turn used the GPU. |
| CPU/GPU gameplay parity | **Not run.** D7 independently fails a managed decoder fixture; that is neither a D3D11 trace nor a first CPU/GPU gameplay divergence. |

GPT-6.2's benchmark report returned the CPU slot unused. Only bounded correctness checks were run here, with no timing claims. No explicit exclusive GPU clearance was received; no GPU probe, upload, dispatch, or gameplay was executed in this review.

## Performance candidates

All three patches apply cleanly to the exact frozen sources. See `audit/BASE.md` for source and input hashes. The headless tests compare the three patches together; the static reviews are per patch.

| Patch | Verdict and evidence |
|---|---|
| **01 — CPU snapshot guard** | **Pass.** `preStepSnakes` has a single reader, guarded by the same `gpuDevice != null` condition as the allocation. CPU skips a dead allocation; the GPU branch keeps the original allocation. Headless CPU checkpoints and events matched. |
| **02 — Lazy occupancy index** | **Pass for current reachable paths and tested fixtures; keep experimental.** Counts preserve repeated segments and off-board coordinates. The current snake is removed from the cached counts and scanned live while its body changes; in-scope additions update the cache, and a removed current snake is not reinserted. Layer rank, ordered owner/contact scans, and RNG call sites are not replaced. Wrapped coordinates are resolved before lookup. Failures clear the transient cache in `finally`; it is not serialized. `SHADOW` validates queried counts against the scan, not all mutation invariants. |
| **03 — Static flicker guard** | **Pass.** `SampleField` retains the desktop reference, so identity is reachable on a reused grid. For the same valid sample, every channel mask compares the sample to itself. Invalid/NaN samples and distinct grids take the original path. All eight masks matched bit for bit across same valid, distinct valid, same NaN, and mixed valid/NaN cases. |

Patch 02 relies on the scope: the raw `Ecology.SpawnSnakeFromVine` and headless GPU restore adds, agent moves, bulk removal, and tail split do not run while the index is live. Future in-scope callers would have to maintain it. Survival replay uses a separate world with `decompose=false`, hence the scan path; this was verified statically, not by an independently forced nested-replay fixture. `audit/STATIC-REVIEW.md` contains the call-path notes; the GPU table below supersedes its earlier, less conservative D4/D6/D9 wording.

### CPU results

- **Headless cross-build:** seed `20261127`, cast `4`, square `8`, edge spawn, shared background, CPU, ticks `13–20` from a tick-12 checkpoint. Every probe matched typed fields, normalized raw checkpoint text, ordered log records, final progress, and checkpoint RNG. Tick 20: eight moves, RNG `982709879`. Baseline-vs-baseline passed; a deliberate RNG perturbation produced nine checkpoint field differences. A separately generated candidate checkpoint matched the baseline at tick 12. Both cross-build resume directions matched at tick 20, including full normalized logs when resume cadence was the same. Comparing one resume with repeated one-tick resumes changed only `ShowLogOffset` in the checkpoint; the comparison of those different schedules used only tick-20 events. This was not a comparison with an uninterrupted fresh tick-20 run.
- **Adversarial engine:** compiled the same CPU fixture source against baseline, candidate, and candidate with `SHADOW`; all three output files match SHA-256 `0945EDD67A0AA445A4ABE1FF9F6D819883DA7FBF1611F6B0CF34D15C096E4B42`. Covers stacked cells, repeated off-board segments, due egg hatching during the turn with queued fractional growth, a forced Browser Berry contact death (3→2 snakes, one decomposition vine), explicit edge wrap to `(0,10)`, a child reaching its parent, serializer round-trip followed by more turns, and the flicker cases above. The serializer fixture compares each schedule **across builds**; it does not assert split-vs-uninterrupted equality within a build.

## Round-1 GPU candidate — independent static review

| Defect | Assessment |
|---|---|
| **D1 — Upload/readback bounds** | **Addressed for the reviewed managed path, untested on D3D11.** Managed short writes zero-pad to capacity before the native call; native short writes from direct callers also pad. These are separate paths, not double padding on normal managed calls. Managed empty writes zero-fill the resource; native zero-count writes with a non-null pointer are no-ops, and null is rejected. Native partial readback copies only the requested count. Each managed write still allocates a full unmanaged copy, and a short write also allocates a padded managed array. Native creation has no initial source-size parameter: a non-null pointer must cover the physical allocation. |
| **D2 — Dispose enumeration** | **Addressed statically.** Snapshot buffer values before disposing them so self-removal does not invalidate enumeration. Repeated disposal/recovery is not verified. |
| **D3 — Logical vs physical length** | **Partial.** Headless uses at least one full element and grows by live count, allocating a replacement before disposing the old buffer. The public wrapper's empty structured creation instead selects one **byte** and fails the native stride check. Shrink keeps capacity; stale output needs a live-count boundary (D7). |
| **D4 — Dispatch and resource bounds** | **Substantially hardened, incomplete.** Native checks positive dimensions, integral structured capacity, count products and X coverage; shader checks live snake and relevant coordinate ranges. Native does not verify each slot's exact shader stride, cap dispatch axes at D3D11 limits, or require `groupY=groupZ=1` even though the shader indexes only X. The unsigned `cellCount*3` guard is not by itself a proof for signed shader index arithmetic. Cached parameter metadata is assigned before constant-buffer allocation/update completes, and partially created/detached views need failure-path cleanup. Test rejection and recovery, not just happy-path dispatch. |
| **D5 — Structured-to-plain fallback** | **Addressed statically.** Structured creation fails instead of silently substituting a plain buffer. |
| **D6 — Device state and ABI** | **Partial.** Release clears buffer/shader/constant-buffer state. New managed host rejects a DLL with absent or mismatched ABI version **after** native device creation; constructor failure lacks guaranteed cleanup. The old host has no handshake, and the new DLL still exports the old entrypoints, so old-host/new-DLL is not rejected by the version check. Recreate/recovery and stale-handle use across generations remain unverified. |
| **D7 — Fruit output logic** | **Fail.** `SimulationTurns.hlsl:484–491` writes one result per live snake and encodes a zero-based fruit index (`ateFruitId - 1`). Round 1 now reads that field and deduplicates, but `UnpackFruitOut` still scans capacity. When the population shrinks, untouched slots can report old consumption. The CPU-only decoder test produced a false fruit hit, a false antifruit result, and an out-of-range exception in three separate cases; both live-slot controls passed. Pass the dispatch's live snake count to the decoder and reject truncated data before decoding; preserve zero-based indexing and deduplication. No fix is included in the extracted D7 patch. |
| **D8 — Constant-buffer documentation** | **Correct.** 56 bytes of used fields, rounded to 64 by packing. The native structure asserts 64; the unused C# mirror is documentation, not the P/Invoke argument layout. |
| **D9 — Fallback and evidence** | **Open in the host.** Initialization exceptions can still fall back to CPU. `run-info.txt` is setup/provenance, is not rewritten on resume, and cannot prove executed backend. Moreover, frozen `WriteProgress` hard-codes `SimulationDevice = "CPU"`, not a dynamic fallback-aware value. Make explicit GPU requests fail closed and publish a marker tied to successfully completed GPU turns. The round-2 oracle refuses GPU mode before launching any process. |

**D7 reproduction:** `tools/d7-unpack-fruitout.ps1` loads the archived round-1 assembly and calls only the managed decoder. A one-live-snake case presents two 12-byte slots: live `eaten=0`, stale `eaten=1`. Stale `fruitId=0` falsely reports an in-range fruit; stale `fruitId=3` with one current fruit throws. Retained log: `audit/d7-unpack-fruitout.txt`. This verifies the decoder's treatment of stale bytes, not whether a real D3D11 command executed or read/wrote outside a resource. The prior guard-page model is also not a D3D11 execution trace.

## Oracle and reproducibility

Durable evidence root: `%LOCALAPPDATA%\ZnakeParityEvidence\2026-11-30-deepseek-round2`. `SHA256SUMS.txt` covers the archived sources, patches, scripts, tests, inputs, binaries and logs; manifest SHA-256 `EBF40B38DB651A3BDEB4DAE759D87DAD526A47FA3CDFBF8820266DA231B51325`. Working trees remain in `%LOCALAPPDATA%\Temp\opencode\znake-deepseek-round2-20261130`.

- `patches/`: original performance patches 01–03, unchanged. `round1/`: original combined GPU candidate (`BB3BEC5B41636DCFDF66CD3272FB05F3415CA7AAA3D302BB9173F79CC45BBD3C`) and its oracle.
- `round1/split/`: four **review-only** extractions, each independently `git apply --check`-clean against the frozen baseline: `D1-D6-safety.patch` (including headless allocation changes), `D7-logic.patch`, `D8-doc.patch`, and `tooling.patch` (round-1 tooling). These extract existing edits; they are not repaired or executable safety sign-offs. D9 needs a separate host change.
- `tools/parity-oracle-r2.ps1`: independently selected baseline/candidate paths, executable/shader/DLL hashes (including explicit absent DLLs), strict per-tick comparison, identical-checkpoint clones, and bidirectional checkpoint resume. `show.log.jsonl` is an **ordered presentation-event trace**; `world.json.RandomState` is a **checkpoint RNG summary**. Neither is an internal decision/RNG-draw trace. If a producer emits a recognized decision JSONL, the oracle validates and compares it in order; none existed in this run. Fresh headless runs use the host's starting clock and may load a machine-local saved snake; the archived run found no saved snake. Reuse the retained checkpoint and clock evidence when diagnosing a mismatch. The same-path checkpoint clones in the primary probe share the clock; the fresh comparison at tick 12 is an additional, separate check.

From PowerShell on this host (select an unused output path):

```powershell
$w = "$env:LOCALAPPDATA\Temp\opencode\znake-deepseek-round2-20261130"
$e = "$env:LOCALAPPDATA\ZnakeParityEvidence\2026-11-30-deepseek-round2"
& "$w\tools\parity-oracle-r2.ps1" -BaselineRoot "$w\baseline" `
  -CandidateRoot "$w\candidate" -Background "$e\inputs\show-final.png" `
  -BaseSteps 12 -ProbeTicks 8 -WorkRoot "$w\repro-normal" -Keep
& "$e\tools\d7-unpack-fruitout.ps1" -Exe "$e\binaries\round1-headless.exe"
# D7 exits 1 on the archived candidate (expected defect).
```

To rebuild headless, run `screensaver/build.ps1 -Headless` in each scratch tree. The baseline `screensaver` tree is the archived `reference` directory; the candidate is that tree plus patches 01–03 applied from its parent. To replay the CPU fixture outputs, run the archived `baseline-asserted.exe`, `candidate-asserted.exe`, and `shadow-asserted.exe`. To rebuild those, compile `tools/AdversarialFixtures.cs` with each tree's top-level C# sources plus the same four managed GPU source files and framework references as `build.ps1 -Headless`, selecting `/main:Znake.AdversarialFixtures` and `/define:SHADOW` only for the shadow build. The fixture entry point does not call native GPU code. `logs/oracle-final-normal.txt` and `oracle-final-normal/oracle-result.json` hold the pass evidence.

## Next gate

After **explicit exclusive GPU clearance**, use a disposable candidate-only process and start with bounded API checks: creation and actual capacity, short/zero/full uploads, growth/shrink, readback bounds, malformed stride/count rejection, stale-DLL/ABI in both directions, repeated disposal/recreation, and recovery after failure. Record the adapter/driver/runtime and whether D3D11 debug-layer diagnostics were available. Do not execute baseline GPU gameplay or unsafe uploads. Treat passing tests as evidence for those tested bounds, not whole-backend safety. Only after the API gate and positive backend identification, run bounded repaired GPU smoke and expand first-divergence fixtures for Motion, normal/Browser Berry steering, collision contention, ordered mutations, nested replay, extreme finite genes and checkpoint portability. Full CPU regression, broader seeded/dense cases and independently forced nested replay/extreme finite genes remain outstanding; no broad shader rewrite is warranted by these results.
