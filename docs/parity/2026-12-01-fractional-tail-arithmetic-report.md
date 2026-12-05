# Znake — 2026-12-01 targeted fractional-tail arithmetic repair

Owner: GPT-6.2. Assignment: docs/parity/2026-12-01-fractional-tail-arithmetic-handoff.md.
**READY FOR FOCUSED INDEPENDENT GPT-5.6 REVIEW. All local requested correctness gates passed. Not installed or integrated.**

## Candidate identity — coordinator / verifier

Freeze exactly this source directory:
`C:\Users\and_v\BCD Workspaces\2b2af5d9-3a49-44a6-b43f-4ab331ec80a1\fractional-tail-r3\arithmetic\candidate`
Source files excluding out/: 82.
Source fingerprint SHA-256: **FDEECE0F953DC4F92F9A97BC4CF598255D68634978F9E9AC63BA1417F4E2EDAB**.
Fingerprint method: SHA-256 of evidence/source-sha256.tsv, UTF-8 no BOM, ordinal-sorted lines of relative path with forward slashes, TAB, uppercase file SHA-256, LF, final LF. Manifest retained; compare every entry to candidate before freezing. This fingerprint uses the explicit manifest convention here, not an assumed identical convention to previous verifier fingerprints.
Key file hashes:
- Snake.cs 08A974738D0FAE7AD9B82F55E11464830A0621C444A4C91177FEFE1BA9D6A79F
- LengthArithmetic.cs C5AF7B2E7B076F21333D7270793F5A9AA37917BA4AC27A3EE8E35CFF634AB987
- StateStore.cs A96A117E3B42CFA000FCE8AAA839EF7D4B2D0FA8B884D90F0F67E89066C2E195
- World.cs D35A0E4442B5E0D6FE34201A8459B06D3CA1DDCDA16F99742084169EE86A7DC8
- tests/ExactTailArithmeticTests.cs 8451428699FE09936CB224CF080445CB812D522F48F2F1770830F446BE278FE2

New patch: `C:\Users\and_v\BCD Workspaces\2b2af5d9-3a49-44a6-b43f-4ab331ec80a1\fractional-tail-r3\arithmetic\patch-series\05-fractional-tail-arithmetic.patch`
SHA-256 **9616A06C4E8D669609FC0E2F0A20677812BD6F4E766D94DA8539C692A1A4D5C5**.
6 files, +287/-53 lines. Base is the previous Round 3 corrected candidate (not production or pre-rule combined). Prior four patches copied byte-identically into new patch-series. All five apply in ordinal filename order with git apply --check --ignore-space-change and actual apply to scratch series-check only. All 82 reconstructed source files match candidate bytes or text modulo line endings/trailing whitespace. Experimental occupancy index and GPU changes remain separate.

Candidate binaries in candidate/out/ (exact byte hashes in evidence/binaries-sha256.csv):
- Znake.scr: 4368EDA2AD1E8FF5827EE92AD86C25F1AF9D7615294F6957F0614F666714B393
- ZnakeWidget.exe: D209C82B25078AEA9033A7D9B34C5719AE320858D61A38B778584EDC31C1C974
- ZnakeHeadless.exe: 376F8DCA79F7159024AC4478BEB853A8E6E524C4031648CBFE9380D6980656AC
- ShowReplay.exe: 2B74D87A66787ECD888CEA1EFC4D27CF4B344068BBE0D686402B66C30EA26AC8
- ZnakeControlPanel.exe: AC9AE3729DDCE15D1C94FCD04184C80F5F29FE0DC97B22A75A3301A49ADB1740
- ZnakeTests.exe: D0A6AA6CAF1883DFDBB05FE15C33EB3F250C7C76DAC5E237A14CEC7BCDC3CBB0

Production HEAD 90507ec2580373e3f8bd5214b95476328abea164, branch feat/znake-control-panel. 77 original frozen shared source files hash-checked, zero mismatches; same existing three dirty GPU-related files +44/-27. No production source edits, installs, commits/pushes, GPU simulation or hardware encoding. Existing previous corrected candidate and other verifier workspace untouched. No generational experiment or unrelated optimization.

## Reproduction on blocked source

Read prior report and independent GPT-5.6 report, hash verified 1CADB0A9DE81C6391D410F994D284BD6A1B123EFDF33C7E114BAFA39180EB62E. Exact blocked key source hashes matched. Recompiled unmodified copies of independent probes with frozen corrected top-level C# sources, Framework64 v4.0.30319 csc /nologo /warnaserror+ /optimize+ /unsafe /target:exe, references System.Numerics, System.Windows.Forms, System.Drawing, System.Runtime.Serialization, /main:Znake.Verification.<probe class>.
- Round3EdgeProbe.cs SHA-256 B7F1BA4646EA7507F1DFBEA5C4C00EE90437EEC76650354E3D93AF3FC311B85B: 8 pass, 2 fail. 0.10 + 900 x 0.001 -> four cells, 7.7628875549962117E-16 tail; 3.00 - 1000 x 0.001 -> two cells, 0.99999999999999911 tail.
- Round3BehaviorProbe.cs SHA-256 1DA14DBBD73838DC7129290E0C60A735F04E4A4F1E75CCC20B79F5DF80E7DE3A: 10 pass, 1 fail (physical occupancy of ghost cell).
Both exit 1 as expected; evidence/*-before.txt and executables retained.

## Numerical contract and implementation

At the physical-length API boundary, interpret finite nonnegative double inputs as follows:
1. Integral double: use the exact represented integer via BigInteger, including huge finite alleles; do not turn a huge integer into a rounded decimal scientific approximation.
2. Nonintegral double: invariant-culture G1 through G17, first formatted decimal whose .NET Framework parse round-trips to the same input double. The terminal G17 text is the fallback if the legacy parser does not round-trip. No inference of original input text or computation provenance is possible after double conversion. Thus ordinary literals 0.1 and 0.001 mean their simple decimal values; a distinct computed 0.1+0.2 is distinct from 0.3. Binary neighbor inputs are retained as distinct shortest representations (independent probe observes below and above 0.9). This is an explicit decimal-intended boundary contract, not exact binary IEEE arithmetic for each operation. Computed doubles with identical bit patterns cannot be distinguished. The tested host passed extreme subnormal and huge integer cases; no claim of exhaustive coverage of every 64-bit double or cross-runtime formatting identity.
3. Convert text to exact integer units on lattice 10^-340 cells; scale derives from up to 17 significant decimal digits and the minimum double exponent (-324), not a minimum accepted gene or epsilon. Every accepted nonzero double is represented without truncating small amounts. All subsequent arithmetic is exact BigInteger addition/subtraction/division/remainder; geometry boundaries compare exact integers, not projected doubles. Decimal source precision before conversion to double is necessarily unavailable.

Snake stores exactTail (nullable BigInteger) with persisted tailUnits decimal integer string, plus PartialTail for legacy API/visual projection. Full cells have both null, no microscopic extra physical cell at exact boundaries. A nonzero exact fraction below display resolution projects to Double.Epsilon; a fraction just below 1 that rounds to 1 projects to next representable double below 1. This is display-only, never used to decide geometry. LengthMass convenience double can round tiny differences away, so exact conservation tests sum integer units instead. No epsilon snapping.

All active length paths: GrowAfterMove (one awarded unit or fraction per eligible movement, prior queue order unchanged), whole-cell growth, ShrinkTail (derive remaining total mass and occupied cell count by exact division/remainder), ordinary movement (carry exact remainder), manual/stress EatTail (remove physical tip directly, not its rounded display projection), death/DropTail (clear exact and projected fields together), split (transfer exact original tail units to clone, exact half shared cell subtraction), v1 mixed-opacity migration (exact mass sum). FruitGrowthAward computes whole/partial together from input units, retains BigInteger whole queue, persists exact partialUnits, and consumes exact units; avoids prior binary modulo on 1.35 etc. New exact data is only stored for partial state. Existing RNG call sites, steering/collision rule order, body count thresholds, playback, 0.08s physics interval and CPU guards unchanged. GPU implementation remains gated; no port or safety change.

## Persistence and migration

Checkpoint schema version 3 protects exact state from older readers that would ignore exact fields. Validation checks canonical positive fractions strictly below one, exact unit range, and projection consistency. Version 1 loads with prior geometry/style archive and now exact decimal sum; version 2 loads its already-stored PartialTail and partialSquare as new decimal boundary inputs, preserving geometry, genes and queued integers; no attempt to infer whether an existing v2 microscopic tail was deliberate or old arithmetic drift. Existing v2 residual/geometry is preserved, not silently deleted. V1 old-rule headless resume remains rejected in place; use --continue-from new output folder. V2 can load/resume through upgraded v3 state; prefer cloning any historical run before migration. Load does not rewrite files; first successful Save writes version 3 and retains prior valid version as world.previous.json. Old versions cannot read v3, so rollback requires pre-upgrade save backup, not merely replacing executables. Old recordings and genome #202 remain historical; do not infer fitness transfers.

## Final results (local execution of independent harnesses, not independent agent sign-off)

| Gate | Result |
|---|---|
| Unchanged Round3EdgeProbe | 10/10 pass, exit 0 |
| Unchanged Round3BehaviorProbe | 11/11 pass, exit 0 |
| Unchanged newer FocusedArithmeticProbe | 15/15 pass, exit 0 |
| Full regression | PASS 980 deterministic screensaver checks (951 prior +29) |
| Five targets | all compiled |
| Normal and Browser Berry cloned resume | exact normalized checkpoint and ordered log, contiguous ticks 0..12 |
| Five independent CPU MP4 cases | all decoded tick sequences and ffprobe rates/counts pass |
| Sparse exact log | rejects exit 1, no output |
| GPU request | rejects exit 1 before output directory created |

FocusedArithmeticProbe.cs SHA-256 C9955A1704BC58A7587416AFD788591E37780F9203D1F276D1B8A8B8463D9DEF, copied verbatim from GPT-5.6 focused-2026-12-01 workspace. Passes required short monotonic boundaries, 9900 tiny growth to 12 full cells, 10000 shrink from 12 to 2 full cells, 10000 alternating cycles, both near-boundary sides, occupancy, explicit 1e-20, byte-deterministic final checkpoints after interrupted growth and shrink, and tiny-tail save/reload. No failing assertion relaxed. Existing edge and behavior probe source hashes unchanged. Raw evidence in evidence/*-after.txt.

New tests/ExactTailArithmeticTests.cs exercises both interrupted sequences with real StateStore save/reload, occupancy sets, 5000 alternating cycles, positive tiny award and its exact removal, min positive double and exact near-one deficit below display resolution, restoration, binary computed/literal distinction, whole/partial queue, Double.MaxValue exact integer queue paydown, v2 import and backup, normal/browser split conservation using exact integer mass after near-one checkpoint reload, and min-positive subnormal tail plus queued award persisted. Final full suite evidence/regression-final.log. Previous first full run 979, last test-only addition brought 980; runtime sources unchanged between full suite runs. All five runnable binaries compiled from final runtime code, tests binary rebuilt after addition.

Same-build independent scripts copied with only candidate folder path adapted; source verifier scripts untouched. Round3ResumeVerify-latest.ps1 and Round3FrameVerify-latest.ps1 in arithmetic root.
- normal tick 12, RNG 1494239455, moves 4; browser tick 12, RNG 1358780761, moves 48. Logs normalize only timestamps, checkpoints normalize timestamps/log offset as verifier did; exact ticks 0..12. Raw resume-evidence-latest/summary.txt.
- Frames for synthetic ticks 41..45: 30 FPS ratio 1 ->5; 24 FPS ratio 0.5 ->9; 48 FPS ratio 1/2 ->9; 30 FPS ratio 2 ->3; 30 FPS ratio 1/60 ->241. All actual decoded tick markers match scheduler, final once. Explicit CPU libx264 only. frame-evidence-latest/summary.txt and MP4/decoded sequences.
- GPU explicit request returns 1 with expected unavailable message and no output folder. Combined wrapper returned exit 1 because native expected negative-test status was inherited; explicit assertions printed GPU fail-closed PASS. No GPU execution. evidence/gpu-rejection.txt.
- No manual GUI interaction, benchmark, sustained high-volume capture or new lineage run; correctness-only handoff. BigInteger conversion, arithmetic and 340-digit fractional checkpoint fields have potential overhead; no performance claim or requirement to delay CPU release for unrelated profiling.

## Coordinator integration / rollback (after focused independent pass and authorization)

1. GPT-5.6: freeze candidate above; validate source TSV fingerprint and per-file hashes, run original edge/behavior probes, focused probe, full suite, resume/frame/GPU checks. Report exact candidate identity in docs/parity/2026-12-01-fractional-tail-arithmetic-verification.md. Do not review stale corrected/screensaver. This report is the durable notification of candidate readiness.
2. Coordinator: verify production HEAD and dirty tracked diff unchanged; preserve all three current GPU repairs. Stage five patches in a separate disposable copy of captured dirty source first. git apply --check --ignore-space-change each in order, then apply individually. Do not include experimental occupancy or GPU candidate. Compare source against manifest modulo documented line endings, rerun suite and explicit GPU rejection. Do not overwrite shared source with a full folder copy or reset dirty changes.
3. Discover actual installed paths and profile/runner/replay paths from installed configuration and control panel settings before replacing anything. Stop only Znake processes after user authorizes installation; ensure no writer holds world.lock. Back up entire %LOCALAPPDATA%\Znake tree (includes standard profile, Widget, Widget\Show, species library), actual control panel settings and external run folders used by installation, all installed executables and any associated DLLs/config, and shared dirty source changes to a new timestamped rollback directory. Hash backup and record original file paths. Keep original historical recordings and genome #202 untouched. Do not assume a default installation path or overwrite active runs. No such backup/install executed by this agent.
4. Test isolated CPU release binaries (all five) with copies of profiles/runs and explicitly CPU renderer/encoder. For existing v1 headless runs use --continue-from into new directory; for v2 prefer clone then resume/migrate. Verify version 3 checkpoint and exact fields, per-tick recording, GPU simulation fail-closed, 30 FPS and ratio 1 default, 0.08s step unchanged. Only then install matching CPU release binaries together, updating control panel runner/replay targets as necessary. Do not install unvalidated GPU DLLs. Record installed hashes.
5. Rollback: stop new Znake processes, move new v3 profiles/runs to separate retained evidence, restore old executables/config and complete pre-upgrade backup to exact original paths, verify hashes; do not open v3 in old binaries or silently rely on world.previous.json after multiple saves. Reverse only authorized integration patch series if source rollback needed, in reverse order with applicability checks; preserve original dirty repairs. Never reset shared tree or delete historical lineage.
6. Once independent focused tests pass and coordinator authorizes, run new evolutionary experiment separately using 377 founders, 8 px/cell, ten generations, 60 game seconds/generation, exact tick capture, explicit CPU backend and encoder. Preserve original lineage; document seeds, settings, survivor selection and exact checkpoint versions. No evolutionary run started here.

**Handoff status: focused repaired candidate supplied; independent reviewer can proceed immediately.** No direct agent messaging channel was used; coordinator report and final user response provide the exact path/fingerprint.
