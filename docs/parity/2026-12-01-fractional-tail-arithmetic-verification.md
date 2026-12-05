# Znake — fractional-tail arithmetic focused independent verification

Date: 2026-12-01 (local). Coordinator rerun of the independent GPT-5.6 verifier harnesses against the supplied GPT-6.2 arithmetic repair. Handoff: `docs/parity/2026-12-01-fractional-tail-arithmetic-verification-handoff.md`.

## Verdict

**PASS — the previously demonstrated arithmetic release blocker is cleared for this exact CPU candidate. Recommend proceeding to staged CPU integration and rollback-backed installation after coordinator authorization.** GPU simulation remains explicitly unavailable; no GPU parity or performance certification is implied. No production implementation edits, installation, commit, push, or new lineage run were performed in this verification pass.

## Frozen identity and evidence

- Source supplied: `C:\Users\and_v\BCD Workspaces\2b2af5d9-3a49-44a6-b43f-4ab331ec80a1\fractional-tail-r3\arithmetic\candidate`
- Independent frozen copy: `%LOCALAPPDATA%\ZnakeParityEvidence\2026-12-01-coordinator-arithmetic-verify\candidate-latest`.
- 82 source files excluding out/. Manifest verified against the supplied files and rechecked against the frozen files after the tests. Manifest SHA-256: `FDEECE0F953DC4F92F9A97BC4CF598255D68634978F9E9AC63BA1417F4E2EDAB`. Manifest convention is the implementation report's sorted relative-path/tab/SHA-256 list, not the earlier verifier fingerprint convention.
- Snake.cs: `08A974738D0FAE7AD9B82F55E11464830A0621C444A4C91177FEFE1BA9D6A79F`.
- LengthArithmetic.cs: `C5AF7B2E7B076F21333D7270793F5A9AA37917BA4AC27A3EE8E35CFF634AB987`.
- Preserved independent probe hashes: Round3EdgeProbe.cs `B7F1BA4646EA7507F1DFBEA5C4C00EE90437EEC76650354E3D93AF3FC311B85B`; Round3BehaviorProbe.cs `1DA14DBBD73838DC7129290E0C60A735F04E4A4F1E75CCC20B79F5DF80E7DE3A`; FocusedArithmeticProbe.cs `C9955A1704BC58A7587416AFD788591E37780F9203D1F276D1B8A8B8463D9DEF`. No assertions relaxed.
- Evidence root: `%LOCALAPPDATA%\ZnakeParityEvidence\2026-12-01-coordinator-arithmetic-verify`. Contains source manifest, compiled probes, raw logs, checkpoint evidence, decoded video evidence, and completion.txt. Earlier BLOCKED report archived here as `verification-report-before-candidate.md`; SHA-256 15E164CB61375F374E75EA61D18F3CD954F693596687EAF6998F1542C697ACC6. Historical failed probes and recordings retained.

## Independently executed results

| Gate | Result |
|---|---|
| Round3EdgeProbe | 10/10 pass |
| Round3BehaviorProbe | 11/11 pass |
| FocusedArithmeticProbe | 15/15 pass (previously 7 failures) |
| Full deterministic suite | 980 checks pass |
| Same-build normal resume | PASS: tick 12, RNG 1494239455, moves 4; exact ticks 0..12 |
| Same-build Browser Berry resume | PASS: tick 12, RNG 1358780761, moves 48; exact ticks 0..12 |
| Decoded CPU MP4 frame mapping | 5/5 pass |
| Sparse exact log | rejected, exit 1 |
| GPU request | rejected, exit 1, no output folder |
| Post-run frozen source manifest | unchanged |

The original monotonic growth/shrink cases end at 3 and 2 full cells respectively with null PartialTail. 9900 tiny growth awards reach 12 full cells; 10000 shrink operations from 12 reach 2 full cells. 10000 alternating growth/shrink cycles, midpoint checkpoint interruption in both directions, physical occupancy checks, exact preservation and checkpoint reload of an explicit 1e-20 tail, ordinary movement and tail removal, legacy tiny-fraction migration, and normal/browser split conservation passed. No residual ghost cell was created at the required exact decimal boundary. The interrupted final checkpoints were byte-deterministic (apart from the harness's defined normalization, where applicable).

The complete candidate suite includes v2 import/backup, v1 conversion, exact tail/queued-award serialization, subnormal and huge finite values. These were recompiled and run in the full suite rather than asserted from the implementation report alone.

Decoded MP4 mapping: ratio 1 at 30 FPS gives 5 frames, 0.5 at 24 FPS gives 9, 1/2 at 48 FPS gives 9, ratio 2 at 30 FPS gives 3, 1/60 at 30 FPS gives 241. Decoded marker ticks match the expected sequences including the final tick once. CPU libx264 was used.

The first combined regression wrapper stopped early on expected native stderr emitted by negative tests under PowerShell ErrorActionPreference Stop. This was a harness issue, not a reported simulation assertion failure. Retried with separate stdout/stderr redirection and actual child exit-code checks; the complete suite and subsequent gates exited successfully. Both logs retained. See `regression-retry.log`, `resume-retry.log`, `frames-retry.log`, `gpu-rejection.stderr.log`, and the three probe logs.

## Numerical contract review

The candidate maps finite nonnegative double input to an exact decimal integer lattice of 10^-340 cells via its documented decimal round-trip representation (exact integer conversion for integral doubles). It does not apply a blanket epsilon to discard small amounts. Exact integer arithmetic determines geometry; PartialTail is a projection for compatibility/display. The below/above-boundary tests and recorded adjacent-double observations are consistent with this contract: distinguish adjacent inputs, preserve genuine nonzero excess, and make decimal-intended repeated operations exact. This is intentionally not an exact binary IEEE summation contract, nor can a double recover pre-conversion source-text intent. V3 stores exact tail and award units; v1/v2 conversion follows the documented policy, including preserving existing v2 geometry rather than guessing which microscopic tails were unintended. Do not load migrated v3 checkpoints with older binaries. The full suite and interrupted probe checks cover the tested serialization paths; no exhaustive all-double/runtime portability guarantee is made.

## Integration conditions and limitations

Production HEAD observed after verification: `90507ec2580373e3f8bd5214b95476328abea164`. The three pre-existing tracked modifications to screensaver/gpu/GpuSimulation.cs, screensaver/gpu/SimulationRuntime.cpp and screensaver/tools/HeadlessShow.cs are still present. No production implementation file was written by this verifier. The coordinator must verify the dirty diff against the prior capture, stage the five intended patches in an isolated copy, preserve the pre-existing GPU work, and back up live profiles, installs and checkpoints before migration. Never overwrite shared source from the frozen folder or reset dirty changes.

Manual GUI validation, installation, performance measurement and long-duration evolutionary experiments are not part of this focused sign-off. GPU remains fail-closed. The exact numerical contract can incur BigInteger and checkpoint overhead; performance testing is not a prerequisite for the CPU correctness release. Proceed with staged integration and backup-backed rollout, not unconditional installation or GPU enablement.
