# Znake — Round 3 targeted arithmetic correction (GPT-6.2)

Continue the completed fractional-tail candidate, not the old production tree. The independent GPT-5.6 review identified one narrow correctness blocker; do not redo the broader audit or discard the working playback/CPU patches.

## Inputs
- docs/parity/2026-11-30-fractional-tail-correction-report.md
- Independent report: C:\Users\and_v\BCD Workspaces\fe3c933c-0657-408c-acb5-21adbf1c4cbf\2026-11-30-gpt-5.6-round3-verification-report.md
- Report SHA-256: 1CADB0A9DE81C6391D410F994D284BD6A1B123EFDF33C7E114BAFA39180EB62E
- Corrected implementation: C:\Users\and_v\BCD Workspaces\2b2af5d9-3a49-44a6-b43f-4ab331ec80a1\fractional-tail-r3\corrected\screensaver
- Verifier's Round3EdgeProbe.cs and Round3BehaviorProbe.cs in its workspace above.

## Required fix
The user requires genuine fractional body length, not mixed interior alpha or a rendering mask. A three-cell body at tail 0.10 plus 900 awards of 0.001 must become three complete cells, not four cells with a microscopic ghost tail. Three full cells minus 1000 removals of 0.001 must become two full cells, with canonical null/full tail. An explicitly awarded legitimate 1e-20 overflow from a full tail must remain nonzero. All physical Body cells count for occupancy, so false residual cells alter gameplay.

Choose and implement a coherent conserved arithmetic representation. Investigate compensated accumulation, exact decimal/rational or residual representations as appropriate; do not impose an arbitrary global epsilon, minimum gene value, or precision cutoff. Compensation alone does not necessarily make binary inputs add to an intended decimal integer: define how decimal-intended values and genuinely computed binary quantities are interpreted, and how intended exact boundaries are distinguished from explicit tiny awards. Preserve extreme finite gene inputs, huge queued integer awards, movement cadence, split conservation, ordering and RNG. Document the chosen numerical contract and any unavoidable representational limits. Persist any necessary accumulator/residual in checkpoints with a clear migration/default policy, including compatibility with v1 and existing v2 candidate saves. Update all paths that mutate length, not just the two reproductions.

## Execute
Reproduce independent failures on the exact frozen candidate, implement the smallest coherent repair, and add tests for the two monotonic sequences, explicit tiny overflow, exact boundaries on either side, repeated alternating sequences, split/motion/consumption, occupancy/collision sets, and midway checkpoint/reload equivalence for both sequences. Run the independent edge/behavior probes, full regression suite, normal/Browser Berry deterministic resume, actual encoded frame mapping, and GPU simulation rejection. Keep independent failing cases intact; if expectations require clarification, report it explicitly rather than weakening tests. Use CPU for this work; existing GPU backend work is separate. Ordinary machine activity is not a reason to defer correctness testing.

## Deliver
Provide an immediately reviewable patched candidate, exact patch/hash, runnable binaries and concise evidence. Save docs/parity/2026-12-01-fractional-tail-arithmetic-report.md and notify the coordinator of the exact candidate path/fingerprint for GPT-5.6. Do not spend another round on unrelated optimization or profiling. Prepare integration and rollback instructions, including save backup and migration, so that once the focused independent tests pass the coordinator can move directly to installing the CPU release and running the next evolutionary experiment. Preserve the existing historical recordings and genome #202. Work independently in your existing isolated candidate; don't overwrite the other agent's workspace or live saves.
