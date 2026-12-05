# Phase 2 ecology fixes — verified 2026-12-05

Baseline: `D:/znake-widget-trial/source`, branch `feat/znake-control-panel`, HEAD `90507ec2580373e3f8bd5214b95476328abea164`.

Evidence root:
`C:/Users/and_v/AppData/Local/ZnakeParityEvidence/phase2-fixes-20261205-012856`

## Fixed findings

1. **P2 — CLI precision loss**
   - `SetupStep.BuildRunnerArgs` now emits the vine shrink rate with invariant round-trip formatting (`R`).
   - Verified `0`, `0.003`, `0.125`, `10.01`, and `Double.MaxValue`.

2. **P2 — Resume resets effective shrink rate**
   - The effective rate is now checkpoint state (`World.VineShrinkRate`).
   - Precedence: explicit CLI value wins; otherwise Resume/Continue inherits the persisted value; legacy checkpoints with no field default to `1.0`.
   - New-run metadata and generated scripts record the effective rate.
   - Separate-process zero and fractional Resume checks pass.
   - Fractional Resume without the flag and explicit `0.003` produced identical normalized world hash:
     `0a947c610d536a7c7433ffc123bbb5b610ac12a79e20abfbba5e4c86e9eceaef`.
   - Explicit Resume override `0.125` persisted and produced a distinct world hash:
     `c6b1e338ff8a03790833754f339090f6af7bf3fd5649c84d39310c56a4e95583`.

3. **P1 — vine rebirth null RNG crash**
   - Rebirth no longer calls `RollColorMutation(null)`.
   - Rebirth is exact inheritance and does not add a new RNG draw.
   - Verified through ordinary `World.Step` in native and widget worlds.

4. **P2 — widget rebirth unreachable**
   - Empty-vine rebirth is checked before the widget inactive-vine gate.
   - Inactive non-empty widget vines remain gated.
   - Native and widget empty-vine rebirth both spawn exactly once in the deterministic fixture.

5. **P2 — final fruit spend loses rebirth footprint**
   - Natural decay and fruit spending now share the same square-removal helper.
   - The final two removed positions are retained in `LastSquare1/LastSquare2`.
   - Verified by focused fixture and checkpoint test.

6. **P2 — UI hard cap/overflow**
   - The shrink-rate editor is now invariant finite-double text input rather than a decimal `NumericUpDown` capped at 10.
   - Existing/preset values `10.01` and `Double.MaxValue` load without clipping or overflow.

## Verification

- Focused Phase 2 probe: **218 checks**, exit 0.
  - `fixtures-fixed-3.log`
- Separate-process zero-rate Resume: exit 0.
  - `cli-fixed.log`
- Separate-process fractional Resume / override precedence: exit 0.
  - `fractional-resume.log`
- Complete deterministic suite including replay/encoding: **PASS 1037 deterministic screensaver checks**, exit 0.
  - `full-tests-2.log`

All compilation and execution used the scratch candidate under the evidence root. The live checkout was not built, deployed, or run as a simulation.
