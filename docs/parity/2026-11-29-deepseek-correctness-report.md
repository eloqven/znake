# Znake GPU correctness and memory-safety report

**Workstream A — DeepSeek 4.1 Flash Free**

- Report date: 2026-11-30 (work window 2026-11-29/30).
- Model/provider: **DeepSeek V4.1 Flash Free**, provider `opencode`, model ID `deepseek-v4.1-flash-free`.
- Repository: `D:\znake-widget-trial\source`.
- Branch / HEAD: `feat/znake-control-panel` / `90507ec2580373e3f8bd5214b95476328abea164`.
- Scratch workspace: `C:\Users\and_v\AppData\Local\Temp\opencode\znake-deepseek-20261129`.
- Shared-repo writes: **this report only**. All code experiments, builds and fixtures stayed in scratch.

## Status at a glance

- **Confirmed, reachable defect:** `ZnakeGpuWriteBuffer` accepts a short host write and calls `UpdateSubresource(..., nullptr box, ...)`, which writes the whole resource and reads past the short source. The standard tick-12 fixture (zero fruits, 56-byte fruit buffer, zero-byte packed fruit array) reaches it directly.
- **Confirmed, reproduced in isolated models:** dispose-enumeration exception, zero-length resource accounting mismatch, and the short-write over-read. Static review additionally found missing native count validation, stale shader/turn-param references across device release, a fruit-output index bug, a structured-buffer fallback that cannot back an SRV/UAV, and a silent CPU fallback that can masquerade as GPU parity.
- **Candidate repair:** scratch-only patch, 7 files, **+1266 / −49**, applies cleanly. Native and headless builds are clean, **719 deterministic screensaver checks pass**, the CPU smoke reference matches, the oracle's CPU-only self-tests pass, and all **10 fixtures are CPU-deterministic**.
- **Not done:** any real GPU execution. The **memory-safety gate is NOT CLEARED** for live GPU gameplay. The candidate is statically and model-level verified only.
- **GPU path remains non-authoritative.** The HLSL gaps from the prior report (Motion gate, metabolism, steering, growth, ordered collisions, output normalization) are unchanged.

---

## 1. Provenance and constraints

### 1.1 Base state

The shared repository was verified before work and again before this report:

```
branch: feat/znake-control-panel
HEAD:   90507ec2580373e3f8bd5214b95476328abea164
status:
  M screensaver/gpu/GpuSimulation.cs
  M screensaver/gpu/SimulationRuntime.cpp
  M screensaver/tools/HeadlessShow.cs
 ?? .compound-engineering/
 ?? .gitignore
 ?? SESSION_HANDOFF.md
 ?? docs/parity/
 ?? docs/plans/2026-11-29-0521-feat-znake-family-vision-population-fruit-growth-plan.md
 ?? docs/plans/2026-11-29-0909-feat-znake-complete-gpu-simulation-plan.md
 ?? screensaver/tools/parity-first-divergence.ps1
 ?? znake_hlsl_validate.obj
```

The three modified files are HY4's uncommitted work. The scratch copy includes them, not a pristine checkout. The shared status is unchanged at the end of this work; the only new shared file is this report.

Base SHA-256 values are recorded in `scratch/audit/BASE.md`. Key values:

| File | Base SHA-256 |
|---|---|
| `screensaver/gpu/GpuSimulation.cs` | `F1CAB06BAD0BA311DBCC78A48A9F1C0726BB2E28CE017493969946E29C549061` |
| `screensaver/gpu/SimulationRuntime.cpp` | `93EB1479CF2327B96FF81D1A0375B738859F416E237019A06E73AECA2FDB9DF8` |
| `screensaver/gpu/GpuWorld.cs` | `F53811B1864E74051C5FDA610047CFB8906094D91CE1D125E300BD6BBDCBC3D2` |
| `screensaver/gpu/SimulationTurns.hlsl` | `56B17FA0A28144FDBF38163AC581725543D3D58BCABF00BEC0141EDD24A5A5ED` |
| `screensaver/gpu/SimulationMath.hlsli` | `91AD2372222D57C67E18AF4FC372D57EF8FFFC1FAF1388DFE4432A1DE0F1C358` |
| `screensaver/tools/HeadlessShow.cs` | `7ECD6B205BB4635E70F8441129C6B8A16D487741C56E72CFBD910BDE7BB9EB21` |
| `screensaver/tools/parity-first-divergence.ps1` | `A462ACFC96BB5738BC2506DA3356B8AC7BBA46117731F5B80D9D6D99C500857D` |
| `screensaver/World.cs` | `F510AF5535F5028533482060D5D931F5DBBFE05255BDAC3451B8E7D8D9BAE45E` |
| `screensaver/Snake.cs` | `59ED677A37D7D3CDA82EEC2AA1E19A02FF916879588C4EC8B7172C4446CAB627` |
| `screensaver/Ecology.cs` | `D01A980A15DF852D9BAD76C7B88F996B85BBA1F697B56742D8589EDF080048E3` |
| `screensaver/StateStore.cs` | `7FE30507021A84A4DBC2D1294A1FCA5964FBD749D428D2373F6180BD95FA6D67` |
| `screensaver/tests/SimulationParityTests.cs` | `192BBC4D69836F1151909B4A8C704B6B956AF7B0AB135EB9180B27F08E694144` |
| `screensaver/build.ps1` | `167E2711A363D26F84D3A781CB229AE7AFFDBA954D818AD2540A40CF74778525` |
| `screensaver/gpu/build.ps1` | `08E1E6AC5A8340C1BB0309B6C5FCAAE293DF5B060C60609420FA4F5DBE30565E` |

### 1.2 What was and was not run

- Run: static review, guard-page C++ model, C# model, native build, headless build, test suite, CPU-only headless smoke, CPU-only oracle, 10-fixture CPU matrix, patch apply check.
- Not run: any D3D11 device creation, compute dispatch, GPU readback, adapter probe, or GPU gameplay. No shared build output or live checkpoint folder was touched.
- Constraint honored: no git commit, push, reset, stash, checkout, production integration, or OpenCode installation change.

---

## 2. Verified defects

Severity is about the GPU simulation path, not the shipped screensaver widget. The only production caller of `GpuSimulation.Device` in this tree is `screensaver/tools/HeadlessShow.cs`; the live screensaver widget does not call this simulation bridge. The defect still blocks the GPU-authoritative goal and any GPU experiment.

### D1 — Short write over-reads the host source (Critical, reproduced)

**Locations (base files):**

- `screensaver/gpu/SimulationRuntime.cpp`, `ZnakeGpuWriteBuffer`, lines ~177–191.
- `screensaver/gpu/GpuSimulation.cs`, `GpuBuffer.Write`, lines ~238–254.
- Caller: `screensaver/tools/HeadlessShow.cs`, GPU write/readback block, lines ~745–771.
- Initial fruit buffer: `HeadlessShow.cs` ~640, `new byte[Math.Max(1, world.Fruits.Count) * fruitStride]` (56 bytes when empty).

**Condition:** `GpuBuffer.Write` accepts `data.Length <= ByteWidth` (growth is rejected, shrinkage is allowed). It pins exactly `data.Length` bytes and passes that length to native. Native checks only `byteWidth <= capacity`, then calls:

```cpp
g_context->UpdateSubresource(it->second.buffer.Get(), 0, nullptr, data, 0, 0);
```

A null `D3D11_BOX` means "copy the entire resource". D3D11 therefore reads `capacity` bytes from a source that may hold fewer than `capacity` bytes. The tail read is out of bounds on the host.

**Reachability:** the standard CPU fixture at tick 12 has `world.Fruits.Count == 0`. `GpuWorld.PackFruits` returns a zero-length array; the fruit buffer is 56 bytes (one slot, due to `Math.Max(1, ...)`). The write is therefore `byteWidth = 0`, `capacity = 56`, and native copies 56 bytes from a zero-byte allocation. This is the ordinary headless path, not an exotic state.

**Reproducer:** `scratch/audit/ShortWriteOverread.cpp` (guard-page model), compiled to `ShortWriteOverread.exe`. It exits 0 with `RESULT: REPRODUCED`.

| Case | Capacity | Supplied | Bytes copied by base native | Guard page |
|---|---:|---:|---:|---|
| zero fruits, 1-slot fruit buffer | 56 | 0 | 56 | fault |
| fruit shrink 3 → 1 | 168 | 56 | 168 | fault |
| fruit shrink 3 → 0 | 168 | 0 | 168 | fault |
| snake shrink 4 → 3 | 5344 | 4008 | 5344 | fault |
| snake shrink 4 → 0 | 5344 | 0 | 5344 | fault |
| snake steady 4 | 5344 | 5344 | 5344 | clean |
| fruit steady 2 | 112 | 112 | 112 | clean |

The bounded-copy alternative in the same model is clean for every case.

**Impact:** undefined host read. It can return unrelated host memory into the GPU buffer, fault on a guard page, or appear benign when the tail happens to be mapped. It is a memory-safety blocker regardless of whether it has produced an observed crash.

### D2 — Device dispose mutates the collection it enumerates (High, reproduced)

**Location:** `screensaver/gpu/GpuSimulation.cs`, `Device.Dispose`, lines ~211–218.

`Dispose` iterates `Buffers.Values`; `GpuBuffer.Dispose` removes its own entry from `Buffers`. The next MoveNext throws:

```
System.InvalidOperationException: Collection was modified; enumeration operation may not execute.
```

**Reproducer:** `scratch/audit/ScratchModel.cs` / `ScratchModel.exe`:

```
Dispose enumeration model (GpuSimulation.cs:211-218)
  current Dispose throws InvalidOperationException: Collection was modified; enumeration operation may not execute.
  RESULT: dispose enumeration defect REPRODUCED
  copy-then-clear Dispose: clean, remaining=0
```

**Impact:** device teardown can fail partway through, leaving buffers and device references alive. This is both a lifetime bug and a resource-leak path on repeated device creation.

### D3 — Zero-length buffer accounting is inconsistent (High, reproduced in model)

**Locations:** `SimulationRuntime.cpp` create path (~80/162), `GpuSimulation.cs` create/read (~151/259).

The base `CreateByteBuffer` coerces a zero width to 1 for D3D11, but `ZnakeGpuCreateBuffer` stores the original `byteWidth = 0` in the bridge slot. A subsequent read requests 0 bytes, yet `ReadbackMs` copies the resource's actual `desc.ByteWidth` (1 byte) into the 0-byte host destination: a 1-byte host over-write. The model labels this `READ OVER-READ 1 byte(s)` because it checks the copied length against the slot capacity.

**Reachability:** `HeadlessShow.cs` allocates `snakeBuf`, `snakeOutBuf`, `cellOutBuf` and `fruitOutBuf` as `world.Snakes.Count * stride` with no minimum. A zero-snake checkpoint therefore requests zero-byte buffers at GPU init. The zero-snake fixture (t=123, 0 snakes) is such a state.

**Reproducer output:**

```
Zero-length buffer creation model (SimulationRuntime.cpp:80/162, GpuSimulation.cs:151/259)
  zero-length create: requested=0 actualD3D=1 slot=0 readRequest=0 nativeCopy=1 => READ OVER-READ 1 byte(s)
```

### D4 — Native dispatch does not validate element counts (High, static)

**Location:** `screensaver/gpu/SimulationRuntime.cpp`, `ZnakeGpuRunTurn`, base ~360–430.

The base view creation derives the element count as:

```cpp
desc.Buffer.NumElements = (stride > 1 && bd.ByteWidth % stride == 0) ? bd.ByteWidth / stride : 1;
```

A non-divisible size silently becomes **1 element**, and there is no check that the buffer holds `snakeCount`, `cellCount`, `fruitCount`, `snakeCount * 3`, etc. The shader indexes `g_snakes[s]` for `s < snakeCount` and reads `g_fruits[f]`. A count larger than the resource becomes an out-of-bounds structured-buffer access on the device.

**Candidate repair:** retain the turn counts in native state; require structured buffers; require integral element counts; require `available >= required` for every input and output; require positive dimensions and dispatch; require the dispatch to cover at least `snakeCount`. See §3.

**Evidence type:** static. No device dispatch was run.

### D5 — Structured-buffer creation can fall back to a plain byte buffer (High, static)

**Location:** `screensaver/gpu/SimulationRuntime.cpp`, `CreateByteBuffer`, base ~80–110.

The base helper tries `D3D11_RESOURCE_MISC_BUFFER_STRUCTURED` and falls back to a plain byte buffer if structured creation fails. A plain byte buffer cannot back a `StructuredBuffer` SRV or UAV; the later view creation fails, or the binding is wrong. The fallback converts a clear initialization failure into a less obvious downstream failure.

**Candidate repair:** fail loudly when structured creation fails; validate `elementStride` and `ByteWidth % stride == 0`; require `stride > 1` for all turn bindings.

### D6 — Device release leaves shader and turn-param references alive (Medium, static)

**Location:** `screensaver/gpu/SimulationRuntime.cpp`, `ZnakeGpuReleaseDevice`, base lines ~147–153.

The base release clears `g_buffers` and resets the context, but leaves `g_computeShaders` and `g_turnParamsBuffer` holding device objects. Recreating a device can reuse stale shader handles or a constant buffer created on the old device.

**Candidate repair:** clear `g_computeShaders`, reset `g_turnParamsBuffer`, reset the turn-param cache flags, then release buffers and context.

### D7 — Fruit output is unpacked with the wrong index (High logic, static)

**Location:** `screensaver/gpu/GpuWorld.cs`, `UnpackFruitOut`, base ~262–285.

`SimulationTurns.hlsl` writes `g_fruitOut[s]` for snake slot `s` and records the actual fruit in `fruitId`. The base C# unpack loop treated the array slot as the fruit index. Eaten/spawned fruit therefore lands on the wrong `Fruit` object, and duplicate outputs are not suppressed.

**Candidate repair:** index by `outs[s].fruitId`, skip `fruitId == 0`, and deduplicate with a `HashSet<uint>`.

### D8 — `TurnParamsCs` size comment is stale (Low, documentation)

**Location:** `screensaver/gpu/GpuSimulation.cs`, line ~90.

`Marshal.SizeOf(typeof(TurnParamsCs))` is **64** bytes; native `static_assert(sizeof(TurnParams) == 64)` agrees. The comment says 56. The layout is correct; the comment is wrong. The candidate patch adds an explicit ABI version export/check so a future layout mismatch fails fast instead of being diagnosed from behavior.

### D9 — Silent CPU fallback can masquerade as GPU parity (High for the oracle, product behavior unchanged)

**Location:** `screensaver/tools/HeadlessShow.cs`, lines ~646–651.

If GPU initialization throws, the tool prints `GPU init failed, falling back to CPU: ...`, sets `simulationDevice = "cpu"`, and continues. A parity harness that only compares worlds would compare CPU to CPU and report "parity".

**Candidate mitigation:** the production fallback is deliberately left in place (no behavior change in this workstream). The new oracle treats the fallback text and a mismatched `progress.json.simulationDevice` as **exit 2 (setup/fallback failure)**, never as parity. The matrix applies the same check.

### D10 — GPU path is still not authoritative (Known, unchanged)

The prior forensic report and this audit agree:

- `SimTurn` lacks the fractional Motion gate, metabolism, faithful steering, growth and ordered collisions.
- `UnpackSnakesOut` normalizes `LayerOrder`, `RecentPath` and `Motion`.
- The current GPU path executes a full CPU step and selectively restores geometry before GPU recomputation.

No claim of GPU equivalence should be made from the current path. The safety repair does not change this.

---

## 3. Candidate repair (scratch only)

### 3.1 Patch

- Path: `C:\Users\and_v\AppData\Local\Temp\opencode\znake-deepseek-20261129\patches\2026-11-29-deepseek-candidate.patch`
- SHA-256: `BB3BEC5B41636DCFDF66CD3272FB05F3415CA7AAA3D302BB9173F79CC45BBD3C`
- Size: 81,486 bytes.
- Diffstat:

```
 screensaver/gpu/GpuSimulation.cs      |   63 ++++-
 screensaver/gpu/GpuWorld.cs           |   33 ++
 screensaver/gpu/SimulationRuntime.cpp |  144 +++++++++-
 screensaver/tools/FixtureFactory.cs   |  147 +++++++++++
 screensaver/tools/HeadlessShow.cs     |   53 +++-
 screensaver/tools/fixture-matrix.ps1  |  421 +++++++++++++++++++++++++++++++
 screensaver/tools/parity-oracle.ps1   |  454 +++++++++++++++++++++++++++++++++
 7 files changed, 1266 insertions(+), 49 deletions(-)
```

`git apply --check` passes against a tree containing the five base files. Applying the patch reproduces the four modified-file hashes exactly. The three new files differ only by CRLF normalization after `git apply`; their normalized text matches the scratch originals.

The patch bundles production safety changes with test tooling. **Integrate the safety subset separately**; `FixtureFactory.cs`, `parity-oracle.ps1` and `fixture-matrix.ps1` are test-only and should not be treated as product code.

### 3.2 Per-file changes

| File | Change |
|---|---|
| `screensaver/gpu/GpuSimulation.cs` | Export/check `ZnakeGpuAbiVersion` (`ExpectedAbiVersion = 1`); create at least one zeroed element when initial data is null or empty; pad short writes to full capacity with a zero-filled array before pinning; reject null/zero-capacity writes; copy-then-clear dispose. |
| `screensaver/gpu/SimulationRuntime.cpp` | Export `ZnakeGpuAbiVersion`; retain turn counts; validate structured buffers, integral element counts, required counts, positive dimensions/dispatch and dispatch coverage before binding; bounded zero-filled staging copy for short writes; zero-fill zero-length creation and enforce at least one byte; structured-only buffer creation; bounded readback; clear shaders and reset turn params on release. |
| `screensaver/gpu/GpuWorld.cs` | 32-bit range checks for snake/fruit IDs and moves; unpack fruit outputs by reported `fruitId`; skip zero IDs; deduplicate; guard packing counts. |
| `screensaver/tools/HeadlessShow.cs` | Capture all strides; minimum-one snake/fruit/output capacities; `EnsureGpuBuffer` growth helper before each write; minimum-one dispatch group; keeps the production CPU fallback (oracle catches it). |
| `screensaver/tools/parity-oracle.ps1` | New test-only oracle (see §4). |
| `screensaver/tools/fixture-matrix.ps1` | New test-only 10-fixture matrix (see §5). |
| `screensaver/tools/FixtureFactory.cs` | New test-only checkpoint mutator for synthetic states. |

### 3.3 Design rules the repair enforces

1. A short host write is always padded to the full resource capacity with zeros; native never reads past the supplied byte count.
2. A buffer always has at least one element; zero-length requests are zero-filled and accounted consistently.
3. Buffer growth is explicit (`EnsureGpuBuffer`), never a silent shrink followed by a whole-resource copy.
4. Every turn binding is validated against the counts the shader will use before dispatch.
5. Turn bindings must be structured buffers with integral element counts; no plain-byte fallback.
6. Device release clears shaders, turn params and buffers.
7. ABI layout is versioned and checked at device creation.

---

## 4. Parity oracle

### 4.1 What it does

`scratch/screensaver/tools/parity-oracle.ps1` strengthens `parity-first-divergence.ps1`:

- Unique `WorkRoot`; refuses to delete an unrecognized folder.
- Immutable CPU reference plus per-clone SHA-256 manifest of the six simulation sources (`GpuSimulation.cs`, `GpuWorld.cs`, `SimulationMath.hlsli`, `SimulationRuntime.cpp`, `SimulationTurns.hlsl`, `HeadlessShow.cs`).
- CPU-to-CPU comparison, deliberate RNG perturbation self-test, and CPU resume comparison.
- Typed, order-aware comparison with double bit patterns; raw canonical serializer text; decision trace.
- Two tiers: strict (everything) and gameplay (excludes `ShowLogOffset`, which is append-position bookkeeping and legitimately differs after resume or when log line counts differ).
- Exit codes: **0** parity/self-tests passed, **1** first gameplay divergence, **2** setup/build/hardware/adapter/silent-CPU-fallback failure, **3** oracle self-test failure.
- `-SkipGpu` CPU-only validation mode; `-ProbeAdapter` cannot be combined with it.

### 4.2 Oracle defects found and fixed during validation

These were oracle bugs, not product defects:

1. Windows PowerShell 5.1 `Set-Content -Encoding UTF8` wrote a BOM; the checkpoint reader rejected the perturbed file. Fixed with `UTF8Encoding(false)` / `File.WriteAllText`.
2. `ShowMoves` is omitted when zero; direct property access produced `$null`. Fixed with a `Get-Moves` default of 0.
3. Native stderr under `ErrorActionPreference = "Stop"` aborted the script before exit-code handling. Fixed by temporarily using `Continue` around native invocations.
4. CPU resume legitimately differs only in `ShowLogOffset`. Fixed by adding the gameplay tier rather than weakening the strict comparison.

### 4.3 CPU-only result

Command:

```powershell
$scratch = "C:\Users\and_v\AppData\Local\Temp\opencode\znake-deepseek-20261129"
& "$scratch\screensaver\tools\parity-oracle.ps1" `
  -RepoRoot $scratch -BaseSteps 6 -ProbeTicks 2 -SkipGpu `
  -WorkRoot "$scratch\oracle-cpu-final" -Keep
```

Result: exit 0.

```
base: t=6 moves=0 rng=4157040829 snakes=4 fruits=0
self-test: CPU-to-CPU identical (fields, raw text, trace).
self-test: deliberate RNG perturbation detected (1 field(s)).
note: CPU resume differs only in downstream bookkeeping (1 field(s), e.g. ShowLogOffset).
self-test: CPU resume matches uninterrupted gameplay.
self-test: GPU probe skipped (-SkipGpu); CPU reference/resume checks only.
CPU-ONLY ORACLE OK: reference, CPU-to-CPU, perturbation and resume checks passed (t=6).
```

The GPU probe is implemented but unexecuted. It requires an agreed device slot.

---

## 5. Fixtures

### 5.1 Matrix

`scratch/screensaver/tools/fixture-matrix.ps1` generates natural checkpoints and synthetic states, then for each fixture runs two CPU clones for one tick and requires byte-identical gameplay fields, normalized raw text and decision trace. GPU comparison is gated behind `-IncludeGpu`.

Command:

```powershell
$scratch = "C:\Users\and_v\AppData\Local\Temp\opencode\znake-deepseek-20261129"
& "$scratch\screensaver\tools\fixture-matrix.ps1" `
  -RepoRoot $scratch -WorkRoot "$scratch\fixtures-check" -Keep
```

Result: exit 0; 10/10 fixtures CPU-deterministic; GPU checks `GATED`.

| Fixture | Base tick | Base entities | Next tick | Next entities | Intended coverage |
|---|---:|---|---:|---|---|
| `entry` | 1 | 4 snakes, 4 entering | 2 | 4 snakes, 4 entering | entering geometry |
| `zero-fruit` | 12 | 4 snakes, 0 fruits | 13 | 4 snakes, 0 fruits | **D1 short-write path** |
| `death-window` | 165 | 4 snakes, 0 vines | 166 | 3 snakes, 1 vine | death + vine creation |
| `fruit-vine` | 240 | 2 snakes, 2 fruits, 2 vines | 241 | 2 snakes, 2 fruits, 2 vines | steady fruit/vine |
| `multi-snake` | 200 | 3 snakes, 1 fruit, 5 vines | 201 | 3 snakes, 1 fruit, 5 vines | multi-snake packing |
| `zero-snake` | 123 | 0 snakes, 1 vine, extinct | 123 | unchanged | zero-population init/load |
| `egg-ready` | 10 | 1 snake, 1 egg | 11 | 2 snakes, 0 eggs | hatching |
| `long-body` | 10 | 1 snake, 21 segments | 11 | 1 snake, 1 egg | egg laying |
| `antifruit` | 10 | 1 snake, 1 antifruit | 11 | 1 snake, 0 fruits | antifruit consumption |
| `fruit-adjacent` | 10 | 1 snake, 1 fruit, 1 vine | 11 | 1 snake, 0 fruits, 1 vine | fruit consumption |

Manifest: `scratch/fixtures-check/matrix.txt`. Exact base hashes and transitions are recorded there; all lines report `cpuDet=True cpuStrict=True gpuChecked=False`.

### 5.2 Synthetic fixture factory

`scratch/screensaver/tools/FixtureFactory.cs` loads a valid CPU checkpoint, applies one narrow state change, and saves through `StateStore` so the production validator still accepts it. Verified effects:

- `egg-ready`: snakes 1 → 2, eggs 1 → 0.
- `long-body`: body 21, eggs 0 → 1.
- `antifruit`: fruits 1 → 0.
- `fruit-adjacent`: fruits 1 → 0, vine remains.

A fixture-authoring error was found and corrected: the initial synthetic antifruit set a nonzero `VineId`, which `StateStore.Valid` correctly rejects. The production `DropAntifruit` path uses `VineId = 0`, and the validator's disjunction is correct. This was **not** a product defect and no `StateStore` patch was made.

### 5.3 Coverage gaps

Not yet covered by a dedicated fixture:

- Fractional Motion gate.
- Normal steering vs Browser Berry steering as separate traced fixtures (Browser Berry natural states exist, but there is no dedicated steering assertion).
- Layer order / recent path / entering beyond the entry fixture.
- Direct collisions and fruit contention.
- Decomposition / vine merges (death-window creates a vine but does not merge).
- Survival replay.
- Extreme finite gene values / unusual genes.
- Cross-version portable checkpoints (same-build resume is covered).
- A stepping zero-snake turn: the extinct fixture loads and re-saves without advancing a tick, so it validates zero-population initialization, not a zero-snake dispatch.
- GPU parity on any fixture: all GPU columns are `GATED`.

---

## 6. Test evidence and commands

All commands use:

```powershell
$scratch = "C:\Users\and_v\AppData\Local\Temp\opencode\znake-deepseek-20261129"
```

### 6.1 Reproducers

```powershell
& "$scratch\audit\ShortWriteOverread.exe"   # exit 0, RESULT: REPRODUCED
& "$scratch\audit\ScratchModel.exe"         # exit 0, all predictions reproduced
```

`ShortWriteOverread.exe` exercises the guard-page model; `ScratchModel.exe` exercises dispose, capacity and ABI models.

### 6.2 Builds

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "$scratch\screensaver\gpu\build.ps1"
# exit 0; produces ZnakeGpuProbe.dll and ZnakeGpuRuntime.dll

powershell -NoProfile -ExecutionPolicy Bypass -File "$scratch\screensaver\build.ps1" -Headless
# exit 0; produces ZnakeHeadless.exe

powershell -NoProfile -ExecutionPolicy Bypass -File "$scratch\screensaver\build.ps1" -Test
# exit 0; PASS 719 deterministic screensaver checks
```

The native file also compiles standalone with `/std:c++17 /W4 /WX /O2 /EHsc /MT`.

### 6.3 CPU smoke

```powershell
& "$scratch\screensaver\out\ZnakeHeadless.exe" `
  --simulation-device cpu --seconds 0.96 --no-replay `
  --folder "$scratch\smoke-cpu-final" `
  --background "$scratch\screensaver\out\show-final.png" `
  --cast 4 --square 8 --spawn edge --seed 20261127 `
  --snapshot 1000 --progress 1000 --status 1000
```

Result: exit 0; `ticks=12 moves=4 rng=3013675583 snakes=4 fruits=0 vines=0`, matching the known CPU reference.

### 6.4 Oracle and matrix

See §4.3 and §5.1. Both exit 0 in CPU-only mode.

### 6.5 Patch

```powershell
git -C "$scratch\patch-check" apply --check "$scratch\patches\2026-11-29-deepseek-candidate.patch"
# exit 0
```

After applying, the four modified files match the scratch hashes exactly. The three new files are text-identical modulo CRLF.

### 6.6 Patched-file hashes

| File | Patched SHA-256 |
|---|---|
| `screensaver/gpu/GpuSimulation.cs` | `1A8B056435C3BF606A80D68925D16FE0131EE8E6EE4490B0E13CBD7AA09571A4` |
| `screensaver/gpu/GpuWorld.cs` | `ECD2CFFE5F677A550777B8E8C319B70E1391D48F652F42145C47150AE660AA67` |
| `screensaver/gpu/SimulationRuntime.cpp` | `F2EF01182B993933E0BA129849F440BA7733AEDDCB51612CC784252BE57ED365` |
| `screensaver/tools/HeadlessShow.cs` | `B2497D498F78422429501931CE04CEE6F3FD356CFEE0135A1B5FAF374AA1E236` |
| `screensaver/tools/parity-oracle.ps1` | `FF74E8FD52E44A51B31A62837FD1C8707E9D60D46B33D53187953EF14ADB76CE` |
| `screensaver/tools/fixture-matrix.ps1` | `68DDCC637808A654335CBF8642532A77A896F016CC9A303B175F327CF9172325` |
| `screensaver/tools/FixtureFactory.cs` | `ECCAE849E1F4817F10C32E57487FE50F08FB5229B2741139A31C848C381F9E6D` |

---

## 7. Evidence ledger

### Observations

- The shared repo has only HY4's three modified files and the pre-existing untracked set; no new shared modifications were introduced by this work.
- The standard CPU fixture reaches tick 12 with zero fruits, so the short-write path is ordinary, not contrived.
- The GPU simulation bridge is used only by the headless tool in this tree; the live screensaver widget does not call it.
- `ShowLogOffset` legitimately differs after resume; treating it as a gameplay field produces a false oracle failure.
- `StateStore.Valid` correctly requires antifruit to have `VineId == 0`; the production `DropAntifruit` path complies.

### Confirmed defects

- D1 short-write over-read (reproduced with guard pages).
- D2 dispose enumeration (reproduced).
- D3 zero-length accounting (reproduced in model).
- D4 missing native count validation (static).
- D5 structured-to-plain fallback (static).
- D6 release leaves shaders/turn params (static).
- D7 fruit output indexed by slot instead of `fruitId` (static).
- D8 stale `TurnParamsCs` comment (documentation; layout is correct at 64 bytes).
- D9 silent CPU fallback can masquerade as parity (static, mitigated in oracle).

### Rejected ideas

- **"GPU growth is silently corrupted."** Rejected: C# rejects `data.Length > ByteWidth` with `ArgumentOutOfRangeException`. The over-read is on shrink/zero, not growth.
- **"The antifruit validator is wrong because production antifruit is rejected."** Rejected: the synthetic fixture was wrong. Production uses `VineId = 0`, which the validator accepts.
- **"The `TurnParamsCs` layout is 56 bytes."** Rejected: `Marshal.SizeOf` and native `static_assert` both say 64; only the comment is stale.
- **"A CPU-to-CPU match proves GPU parity."** Rejected: the oracle requires the requested device in `progress.json` and rejects the fallback text.

### Unresolved questions

- Does the real D3D11 path fault, silently read adjacent heap, or appear benign on the zero-fruit short write? The guard-page model proves the read is out of bounds; device behavior needs a slot.
- Does the ABI version check correctly reject a stale `ZnakeGpuRuntime.dll` built from the base source?
- Do the repaired buffers and dispatch validation hold for fruit growth/contraction, births, deaths and zero-snake states on device?
- Which HLSL parity gaps dominate the first real divergence: Motion gate, steering, collisions, or output normalization?
- Can a zero-snake fixture be made to advance a tick, rather than stopping as extinct?

---

## 8. Memory-safety gate verdict

**Verdict: NOT CLEARED for live GPU gameplay.**

The base GPU path has a reachable host over-read (D1), inconsistent zero-length accounting (D3), and missing dispatch-count validation (D4, static risk). The candidate repair closes these at the model and static level, and all CPU-only checks pass, but **no D3D11 device validation has been performed**. A static/model-level repair is not sufficient to declare the GPU path safe.

Conditions to clear the gate:

1. Apply the candidate patch in a scratch copy (not the shared repo).
2. In an agreed device slot, run the oracle without `-SkipGpu` and the matrix with `-IncludeGpu`, starting with `zero-fruit`, `fruit-vine`, `multi-snake`, `death-window` and `zero-snake`.
3. Confirm the zero-fruit tick advances without a device-removed error or access violation, and that readback matches the CPU reference.
4. Confirm the ABI mismatch test: base DLL + patched C# (and the reverse) fails with the explicit version error, not a silent fallback.
5. Confirm dispose/recreate cycles do not throw and do not leak device references.
6. Only then consider the safety subset for integration; keep HLSL parity work separate.

Until then, do not run GPU gameplay and do not describe the GPU backend as equivalent to CPU.

---

## 9. Cross-review checklist for GPT-6.2 optimizations

GPT-6.2 owns performance. These checks keep its changes from invalidating safety or parity evidence.

1. **Snapshot gating (Workstream B item 2).** Any gating of CPU-only GPU snapshots must keep `progress.json.simulationDevice` accurate and must not suppress the `GPU init failed, falling back to CPU` text. The oracle treats either as exit 2. Verify with `-SkipGpu` and exact world/RNG equality.
2. **Buffer lifecycle.** Changes to `HeadlessShow` allocation or write paths must preserve: minimum one element, growth before write, correct strides, zero-filled padding for short writes. Re-run `ShortWriteOverread.exe` and the matrix.
3. **Occupancy index / live mutations.** Must not change ordered RNG draws or selection. Compare the decision trace (heading, head, moves, energy, stress, motion, speed, body, layer, recent, entering) and raw `world.json`; all matrix fixtures must stay `cpuDet=True`.
4. **Parallelization.** Must preserve deterministic selection and accumulation. Any float reduction order change will fail the raw bitwise comparison; do not relax the oracle to accommodate it.
5. **Static flicker / Oklab / global scoring / gene-expression profiling.** Profiling-only changes must not alter gene-expression side effects or checkpoint schema. Caches must be invalidated on load/resume.
6. **Persistent GPU state proposals.** Must respect the ABI version gate, structured-buffer requirement, capacity validation and release-on-device-recreate rules. No persistent state may survive a device change without revalidation.
7. **Benchmark fixtures at 987/3333.** Do not run GPU gameplay benchmarks until the gate clears. Do not call CPU and GPU measurements equivalent while the backends diverge.
8. **Checkpoint I/O.** Preserve `StateStore.Valid` semantics (unique IDs, antifruit `VineId == 0`, egg bounds, imprint validity) and the `savedUtcTicks` normalization the oracle relies on.
9. **Instrumentation hygiene.** If GPT-6.2 uses instrumented `World.cs` / `Snake.cs`, keep them in its scratch tree. Shared `World.cs` and `Snake.cs` must remain at the base hashes in §1.1.

---

## 10. Next handoff

1. **Do not integrate yet.** The patch is a candidate, not a production change. Keep it in scratch until the coordinator reviews this report.
2. **Request a device slot** for the GPU validation sequence in §8. The highest-value first test is `zero-fruit` at t=12→13, because it exercises the exact short-write path with a 56-byte buffer and a zero-byte source.
3. **Validate ABI mismatch** in both directions with the patched and base DLLs.
4. **Run the full oracle and matrix with GPU enabled** on the agreed adapter; capture `matrix.txt` with `gpuChecked=True`.
5. **Then split the patch:** safety subset (`GpuSimulation.cs`, `SimulationRuntime.cpp`, `GpuWorld.cs`, `HeadlessShow.cs`) vs test tooling (`FixtureFactory.cs`, `parity-oracle.ps1`, `fixture-matrix.ps1`). Integrate only after explicit authorization.
6. **Continue fixture work** for fractional Motion gate, separate normal/Browser Berry steering, collisions, fruit contention, decomposition/vine merges, survival replay, extreme genes, portable checkpoints, and a stepping zero-snake state.
7. **Keep the GPU path labeled non-authoritative** until the HLSL parity gaps are addressed and measured.

---

## Appendix A — Scratch artifact index

| Artifact | Path |
|---|---|
| Base manifest | `scratch/audit/BASE.md` |
| Guard-page reproducer | `scratch/audit/ShortWriteOverread.cpp` / `.exe` |
| Dispose/capacity/ABI model | `scratch/audit/ScratchModel.cs` / `.exe` |
| Candidate patch | `scratch/patches/2026-11-29-deepseek-candidate.patch` |
| Oracle | `scratch/screensaver/tools/parity-oracle.ps1` |
| Fixture matrix | `scratch/screensaver/tools/fixture-matrix.ps1` |
| Fixture factory | `scratch/screensaver/tools/FixtureFactory.cs` |
| Matrix manifest | `scratch/fixtures-check/matrix.txt` |
| Oracle CPU run | `scratch/oracle-cpu-final/` |
| CPU smoke run | `scratch/smoke-cpu-final/` |

## Appendix B — Command summary

```powershell
$scratch = "C:\Users\and_v\AppData\Local\Temp\opencode\znake-deepseek-20261129"

# Reproducers
& "$scratch\audit\ShortWriteOverread.exe"
& "$scratch\audit\ScratchModel.exe"

# Builds and tests
powershell -NoProfile -ExecutionPolicy Bypass -File "$scratch\screensaver\gpu\build.ps1"
powershell -NoProfile -ExecutionPolicy Bypass -File "$scratch\screensaver\build.ps1" -Headless
powershell -NoProfile -ExecutionPolicy Bypass -File "$scratch\screensaver\build.ps1" -Test

# CPU-only oracle
& "$scratch\screensaver\tools\parity-oracle.ps1" -RepoRoot $scratch -BaseSteps 6 -ProbeTicks 2 -SkipGpu -WorkRoot "$scratch\oracle-cpu-final" -Keep

# CPU-only fixture matrix
& "$scratch\screensaver\tools\fixture-matrix.ps1" -RepoRoot $scratch -WorkRoot "$scratch\fixtures-check" -Keep

# Patch check
git -C "$scratch\patch-check" apply --check "$scratch\patches\2026-11-29-deepseek-candidate.patch"
```
