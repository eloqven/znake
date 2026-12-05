# Znake — Coordinator round 2: independent correctness review and GPU safety validation

Date: 2026-11-30. Continue DeepSeek V4.1 Flash-Free's existing session, Max reasoning if available. Read the prior DeepSeek correctness report in docs/parity and the performance-v2 PERFORMANCE-REPORT.md and COORDINATOR-HANDOFF.md (ask coordinator for exact location if not found; do not guess). Preserve the shared production tree, HY4 repairs, and existing artifacts. Work in isolated scratch copies. No commit, push or production integration.

## A. Start now: independent static review
- Review GPT-6.2's 01-cpu-snapshot-guard.patch, 02-lazy-occupancy-index-experimental.patch and 03-guarded-static-flicker.patch against the same frozen reference sources.
- Examine occupancy multiplicity, owner/layer semantics, off-board/wrap, current-snake exclusion and live body mutations, ordered additions/removals, growth, births, death, nested survival replay, cache lifetime/resume, and decision-sensitive RNG and numerics. Identify precise counterexamples or justified invariants. Test adversarial fixtures after the exclusive CPU benchmark slot is released; avoid heavy builds or tests during that slot.
- Review your GPU safety candidate independently of shader gameplay correctness. Specifically check fruitId zero/index convention against packer and shader, actual versus logical lengths, native stride and count overflow, ABI mismatch in both directions, padding ownership and allocation behavior, failed allocation and disposal/recreation. Separate D1-D6 safety changes, D7 logic correction, D8 documentation and D9 oracle/fallback policy; do not bundle them as one safety verdict.
- Improve the oracle to compare different candidate and baseline builds (not merely two runs of the same candidate), including ordered event/RNG traces where observable. Preserve strict validation. Distinguish checkpoint summary traces from actual internal decision traces.

## B. Wait for explicit exclusive device clearance
- Do not execute base GPU gameplay or any unsafe upload to test the original fault. Guard-page model evidence is not a D3D11 execution trace.
- After CPU benchmarking is done and coordinator authorizes the GPU slot, validate candidate safety in a disposable process using bounded API-level tests before gameplay: creation, short/zero/full uploads, growth/shrink, readback bounds, malformed stride/count rejection, stale DLL/ABI checks, repeated dispose/recreate, recovery. Use D3D11 debug layer if available and report device identity and diagnostic limitations.
- Only if API-level gate is supported, proceed with bounded repaired GPU smoke fixtures. CPU/GPU behavioral differences do NOT automatically imply memory unsafety; equal CPU/GPU states do NOT prove safety. Report safety, backend identity, and parity as distinct outcomes. Do not require gameplay parity to declare a particular upload bound verified. Do not claim whole-backend safety from a handful of tests.
- Then expand parity fixtures (Motion, normal/Browser Berry steering, collision contention, ordered mutations, nested replay, extreme finite genes, checkpoint portability). Locate first divergences without speculative fixes. No broad HLSL rewrite.

## Deliverables
Write docs/parity/2026-11-30-deepseek-round2-report.md with per-patch verdict, reproducible evidence, split safety/logic/tooling candidates, outstanding coverage, and a separate safety-gate and parity-gate verdict. Preserve candidate patch files and hashes in durable scratch storage. No integration. Coordinate before heavy tests.
