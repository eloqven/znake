# Znake — Coordinator round 2: certify CPU acceleration

Date: 2026-11-30. Continue the existing GPT-6.2 performance-v2 workspace. Read docs/parity/2026-11-29-deepseek-correctness-report.md and the prior performance report/coordination handoff. Preserve all prior evidence and production files. No commit, push, production integration or GPU gameplay.

## A. Preparation
- Record exact absolute paths and SHA-256 hashes for frozen sources, three candidate patches and benchmark artifacts. Save the complete performance report in docs/parity/2026-11-30-gpt-6.2-performance-round2-report.md (or link the full existing report by exact local path in that file).
- Keep snapshot guard, occupancy index, and flicker independent. Do not combine until individual correctness and benefits are established.
- The coordinator allocates you the first exclusive CPU benchmark slot, conditional on verifying that other resource-heavy activity is idle. Check process CPU deltas and system load, not merely process existence. If it is not quiet enough, report blocker and do only preparation; do not stop unrelated processes. DeepSeek is restricted to light static review during your measurement slot.

## B. Verification and measurement
- Run the full deterministic regression suite for baseline and each candidate. Compare baseline-to-candidate, not just candidate-to-candidate. Verify checkpoints, ordered events and RNG state, CPU resume and multi-turn progression. Use DeepSeek's ten fixtures plus adversarial occupancy cases and mature/high-churn states. Coordinate if the oracle needs changes.
- Repeat randomized/interleaved paired baseline and candidate runs at 987 and 3333, normal and Browser Berry separately, both ordinary and forced-Motion stress fixtures. Add mature checkpoint, multiple consecutive ticks, deaths, births and nested replays. Use fixed seeds/config, pinned game clock, identical input/output cadence and hardware conditions. Warmup, disclose sample counts, median/dispersion, run order, CPU load/thermal and limitations; no exaggerated sustained speedup claims from single-turn evidence.
- Distinguish simulation-only and complete runner costs including checkpoint persistence and live preview if available; offline replay is not live preview. Measure index construction, maintenance, queries, allocations, working set and GC. Snapshot guard directly removes 1.63 MB over four ticks in prior test, but 7.4% total improvement is noisy; quantify causality with paired repeats.
- For Browser Berry, separate local occupancy/contact and global color attraction without changing iteration/accumulation order or RNG. Profile segment counts and head-layer queries; prototype only justified low-risk candidates in scratch after certification. Investigate nested replay independence before proposing parallelism, with deterministic tie/order checks. Do not change semantics or approximate global scoring without explicit user authorization.
- Preserve full GPU-authoritative goal as a product requirement; CPU optimization is independent and not a decision to abandon it.

## C. Completion
Report candidate-specific regression and parity results, raw timings and repeated-run distributions, mature fixture outcomes, exact patch paths/hashes, remaining risk, and proposed integration order. Note explicitly which claims are exploratory. Save all reports and return the exclusive benchmark slot to the coordinator so DeepSeek can perform isolated device validation. Do not integrate production changes.
