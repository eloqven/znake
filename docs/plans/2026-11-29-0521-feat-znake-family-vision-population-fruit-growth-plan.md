---
title: Znake Family Vision, Population, and Fruit Growth - Plan
type: feat
date: 2026-11-29
artifact_contract: ce-unified-plan/v1
product_contract_source: ce-plan-bootstrap
execution: code
---

# Znake Family Vision, Population, and Fruit Growth - Plan

## Goal Capsule

- **Objective** Run the same Znake rules in the Control Panel, tray widget, and native screensaver. Watch young snakes follow their families, manage the widget population, and see fruit change the body of the snake that ate it. Start another run from where the previous one left off.
- **Means** Keep gameplay in the existing shared C# engine (KTD1).
- **Authority** The requirements own product behavior. Technical decisions own implementation choices. User-confirmed scope takes precedence over legacy browser behavior.
- **Execution profile** Ten units in one change set, with each shared rule verified through its consumers. Implementation, rebuild, and any publication follow separately authorized execution.

---

## Product Contract

### Summary

Extend Browser Berry AI with grid-based family behavior and optional baby-only vision circles. Add population controls to the interactive screensaver widget and fruit-grown segments with lunar opacity. Share climb and optional falling rules across hosts. Let the Control Panel start a new run from a previous checkpoint.

### Problem Frame

The headless runner and screensaver compile shared sources, but current initialization ties family and stacking to widget geometry. Browser Berry replay also records a drawable radius for whole-board vision, which can put a large meaningless overlay on every adult. The tray can spawn one snake at a time and head selection is coupled to manual steering.

### Requirements

**Family and vision**

- R1. Follow the old grid-based parent bond in Browser Berry AI. A dependent baby approaches its living parent, then switches between following and nearby berry foraging using its Adventure radius.
- R2. Ordinary dependence ends when a child outgrows its parent or the parent is gone. The old opt-in lifelong bond keeps a child dependent while its parent lives.
- R3. Apply direct-family body protection to dependent parent–child pairs and dependent siblings. Head contact and physical climb cost remain separate from that protection.
- R4. Draw an optional circle around dependent babies using their current foraging radius. Independent snakes scan the whole board and get no circle or cone in Browser Berry AI.
- R5. Use one gameplay implementation across Control Panel runs, the interactive widget, and the native idle screensaver. The idle screensaver exits on input.

**Population and inspection**

- R6. The interactive tray widget can remove all snakes and birth N random snakes or N copies of a selected saved species.
- R7. The widget shows the living snake roster. Selecting a roster entry or clicking a visible head opens that snake in the existing gene editor.
- R8. Starting count applies only to initial placement. Normal births can increase the live population beyond it, and a run to extinction includes viable eggs and descendants.

**Fruit and climbing**

- R9. Each eaten berry, including a poisonous berry, grants tail growth at its effective fruit value. Each full 100 percentage points grants one opaque square, and a positive remainder grants one partially opaque square. At or below 0% no square is created. Food and poison effects still apply.
- R10. Full moon raises the effective fruit value, including across the threshold for bonus squares.
- R11. Each body square can occupy a different height. Climb cost increases with the rise above the head’s current layer. Descending has zero climb cost, including onto a lower occupied square. Turning is charged independently.

**Optional falling**

- R12. With Falling damage on, a snake about to move can fall to one of its two lowest legal neighboring squares. Higher drops and a higher Fall Susceptibility gene increase the chance of falling. A successful fall picks a landing at random and overrides the snake’s intended direction.
- R13. A fall costs one-third of the climb cost for the selected drop. A voluntary downslope move keeps the R11 cost.
- R14. Control Panel Setup and screensaver settings expose separate checkboxes for Falling damage and Flash fall landing.
- R15. Flash fall landing paints the actual landing square bright white for one complete game turn. It changes only the display.

**Run continuation**

- R16. Show **Continue from last run** beside **Proceed →** in the Control Panel Run summary. Enable it for stopped or finished runs with a usable checkpoint and explain why it is unavailable otherwise.
- R17. Start the newly configured run at the previous run’s last saved simulation state, with the same board, snakes, genes, eggs, ecology, game clock, and RNG position.
- R18. Give the continuation its own output folder and History entry. Retain the source run and its replay files.

**Random genomes**

- R19. Every random genome can draw from an unbounded distribution for every gene. Past the usual range, doubling the deviation from the gene's typical value makes it one-tenth as likely. Gene editing accepts finite values below 0% and above 100%. Gameplay applies its own ranges where required, including per-square opacity and the fall probability.

### Key Decisions

- **Interactive controls use the tray widget.** (session-settled: user-approved — chosen over interactive controls within the Windows idle session so the idle screensaver can exit on input.) Governs R5, R6, R7.
- **Poison and fruit growth are independent.** (session-settled: user-approved — both matching and poisonous berries can grant growth, and opacity above 100% grants bonus tail squares.) Governs R9, R10.
- **Vision is a baby-only display in Browser Berry AI.** Whole-board search has no directional field to draw. Governs R1, R4.

### Scope Boundaries

- Grid cells only. Subgrid movement, clan hierarchy, and size-changing maturity are deferred.
- Keep the current one-step-per-turn Browser Berry cadence, food scoring, and app profiles. The tray actions apply to the interactive arena. An active endurance show uses its existing **Return to Arena** action before a population reset.

### Acceptance Examples

- AE1. A dependent baby with an effective radius of five follows its parent when the closest eligible berry is six cells away. It can choose an eligible berry within five cells. Losing the parent removes the circle and restores whole-board search. Covers R1, R2, R4.
- AE2. After clearing the widget and reopening it, its snake roster is empty. Birthing three copies of one saved species adds three selectable snakes with distinct IDs. Covers R6, R7.
- AE3. A snake eats a poisonous berry at 0% effective opacity. It receives the poison response and gains no body square. The same event at 35% grants one 35%-opacity square. Covers R9, R10.
- AE4. A head on layer 2 spends twice the climb energy landing on layer 4 as it does landing on layer 3, at equal gene expression. Landing on layer 1 adds zero climb energy while body squares at other cells retain their own layers. Covers R11.
- AE5. A head on layer 4 has legal neighbors at layers 0, 1, 2, and 4. A successful fall selects layer 0 or 1 even if the planned move was toward layer 4. A landing on layer 1 costs one-third of what it would cost to climb three layers. Covers R12, R13.
- AE6. A fall with the flash enabled whites out its landing tile through that turn. The tile returns to its normal color when the next turn begins. Turning the flash off produces the same game state for the same inputs. Covers R14, R15.
- AE7. Stop a run with living snakes and a pending egg. Set a new duration, then choose **Continue from last run**. The new run opens at the saved tick with the same snakes and egg, counts the new duration from zero, and appears as a separate History entry. Covers R16–R18.

---

## Planning Contract

### Key Technical Decisions

- KTD1. **Share gameplay without tying it to a viewport.** `screensaver/build.ps1` already compiles shared C# sources. Separate layered movement and family/egg eligibility from `World.WidgetSquare` so the native host can use them without inheriting widget-specific presentation and square nutrition. Expose Browser Berry AI in native/widget settings and preserve the headless run's saved rule choice on resume.
- KTD2. **Use one read-only family radius for targeting and display.** Extend `DependentParentId` with the old approach state and applicable protection. Use the existing five-cell Adventure calculation, the old 1.5-cell forage limit before reaching the parent, and the shared wrap-aware board distance. Consider berries inside the current allowance before applying food preference so a near berry cannot send a baby to a distant one.
- KTD3. **Treat height and contact as separate inputs.** Derive start and landing levels from existing per-cell layer order. Use positive rise for upward cost and zero for descent. Keep the existing one-unit occupied landing cost when the layers are equal. Preserve legal-move and manual-control rules independently of the numeric climb cost.
- KTD4. **Persist intentional emptiness.** Use ordered arena commands on the overlay's frame thread and the existing checkpoint writer. Remove active snakes, pending eggs, and earlier queued births together. Clear stale selection and control links, leave the board ecology in place, and keep IDs monotonic. A later explicit birth repopulates the arena.
- KTD5. **Attach opacity to a body segment.** Record the effective fruit value at consumption. Apply one square per legal tail-retaining growth opportunity, in order, with opaque squares before any partial square from the same berry. Keep the awards separate from energy and calm growth, and preserve them across blocked and vacating-tail moves and checkpoints. Carry segment opacity through motion, tail loss, body replacement, and splits.
- KTD6. **Use the game's clock for the moon.** Reuse the local/solar peak the existing egg scheduler calls full moon, with the same clock input in each host. Use a reproducible zero-to-peak lift and a maximum of 10 percentage points at the peak. Headless uses its saved game clock, including at resume. Saved species retain their allele, hatchlings inherit through the existing genome path, and old missing alleles get a deterministic 0% baseline. Random founders use the shared genome distribution.
- KTD7. **Keep the overlay out of simulation.** Capture an optional baby radius in body snapshots and filter by `browserBerryAi` in the log start record. Browser Berry recordings without baby metadata show no circle. The other steering mode retains its existing overlay behavior. Add a saved native/widget baby-circle setting and reuse the Control Panel Vision controls. Default Browser Berry MP4 burn-in to off. With it on, draw a clipped outline for eligible babies. Capture optional segment opacity for replay and default old body records to their existing look.
- KTD8. **Separate live population from founders.** Keep genuine initial placement checks and report live count separately from starting cast and surviving founders. One terminal predicate handles fresh and resumed extinction runs and admits viable orphan eggs until they can hatch.
- KTD9. **Resolve falling at the move boundary.** Reuse the shared movement layer lookup. Gather launch and neighboring landing heights together and keep the two lowest distinct legal destinations below the head. Compute one probability from their mean drop, then use the world RNG to pick uniformly among the finalists if the roll succeeds. The proposed initial probability is `1 - 0.9^(mean drop × susceptibility multiplier)`. A signed gene from −100% to +100% scales that exponent from zero to twice the neutral value. Use the existing maneuver unit cost to price the selected landing per R13. A forced heading change adds no voluntary turn surcharge.
- KTD10. **Separate the physics flag from the visual preference.** Keep both flags off by default for old profiles and checkpoints. CP saves the physics choice in the run and reuses it on resume. Live and replay drawing use the presentation flag and a tick-stamped landing mark. Draw the mark after the board and body without adding it to the sampled color field. Replay schedules the mark’s start and expiry against game time even when the ordinary snapshot cadence spans several turns.
- KTD11. **Start a separate run from the committed checkpoint.** Use the run shown in the summary as the source. When restoring the summary on reopen, use the most recent stopped or finished run by time. Load and validate its latest checkpoint without wall-time aging or silent backup fallback. Preserve the simulation tick, elapsed biological time, IDs, and RNG. Reset only the new run’s reporting time, move baseline, completion state, and replay offset. Record the source folder and tick in the new run metadata and write the inherited state as the first replay scene before the first new move.
- KTD12. **Apply the current setup where it can preserve the inherited board.** The continuation uses the configured duration, pace, snapshot interval, output location, and gameplay options, including options switched off. It inherits the grid, population, and RNG and skips founder placement and saved-snake import. Reuse the source background unless the user explicitly selects a replacement with the same grid dimensions. Explain inherited fields and any incompatibility on the Run screen before launch.

### High-Level Technical Design

```mermaid
flowchart LR
    CP[Control Panel] --> Runner[Headless runner]
    Runner --> World[Shared World and Snake]
    Native[Native screensaver] --> World
    Tray[Tray widget] --> World
    World --> View[Live screensaver and widget view]
    World --> Log[Body and vision snapshots]
    Log --> Preview[Control Panel preview]
    Log --> MP4[Optional replay overlays]
```

```mermaid
stateDiagram-v2
    [*] --> Approach: hatch or split with a living parent
    Approach --> FollowOrForage: reach parent radius
    Approach --> Independent: bond ends
    FollowOrForage --> Independent: bond ends
    Independent --> [*]
```

| Event | Shared engine | Consumer |
| --- | --- | --- |
| Land on a new grid cell | Compute cost from head height and destination, then resolve body changes | Native view or captured frame |
| Eat a berry | Apply food effects, capture lunar opacity, and retain the growth award until it can apply | Body checkpoint and body renderer |
| Clear the arena | Apply population command, remove stale controls, and save zero snakes | Widget roster and gene editor |
| Baby gets a new target | Resolve bond, foraging allowance, and target | Optional live circle or replay drawing |
| A moving head can fall | Check the two lowest legal landings, roll, and apply the selected drop cost | Optional one-turn landing flash |
| Continue from last run | Load the committed world, then start separate reporting and replay | New run opens on the source tick |

### Risks and dependencies

- `World.WidgetSquare` currently gates habitat, eggs, and presentation. Verify both a fresh native profile and a legacy zero-square checkpoint.
- `ShowLog` currently reports radius 100 for all Browser Berry bodies, and per-segment opacity is absent. Preserve older checkpoint and replay readers while choosing fields that support mixed old/new logs.
- `StateStore` currently expects one resident in regular arenas. Verify intentional empty and repopulated worlds without broadly weakening the legacy validation.
- Measure overlay cost at execution time. Drawing and blending many radii adds work, while impact on total MP4 time also depends on capture and encoding.
- The existing runner’s `--resume` appends to the source folder and reuses its progress counters. Continuation needs its own launch mode and the same checkpoint validation. A missing, busy, corrupt, or fully extinct source must give a specific reason and leave the source untouched.

---

## Implementation Units

### U1. Share gameplay configuration and relative climb cost

- **Goal** Cover R5 and R11 using KTD1 and KTD3.
- **Files** `screensaver/World.cs`, `screensaver/Snake.cs`, `screensaver/StateStore.cs`, `screensaver/SettingsDialog.cs`, `screensaver/ScreenOverlay.cs`, `screensaver/tools/HeadlessShow.cs`, `screensaver/tests/WidgetTests.cs`, `screensaver/tests/StateTests.cs`, `screensaver/tests/HeadlessControlTests.cs`.
- **Approach** Wire native/widget settings to the shared rules. Initialize layer metadata on legacy native bodies before their next movement. Keep the display mode, control permission, and ecology settings separate from climb arithmetic.
- **Test scenarios**
  - Covers AE4. Compare equal-genome landings above, level, and below the starting head. Verify a lower occupied landing takes no climb energy and a direction change still has its turn cost.
  - A fresh native profile and a resumed legacy checkpoint produce the same climb result as the widget/headless path from equivalent board and clock inputs.
  - The idle saver still ends on user input and the settings preview still opens.

### U2. Complete the grid family lifecycle

- **Goal** Cover R1–R3 and the engine portion of R4 using KTD2.
- **Dependencies** U1.
- **Files** `screensaver/BrowserBerryAi.cs`, `screensaver/World.cs`, `screensaver/Snake.cs`, `screensaver/Egg.cs`, `screensaver/StateStore.cs`, `screensaver/widget/Widget.cs`, `screensaver/SettingsDialog.cs`, `screensaver/controlpanel/SetupStep.cs`, `screensaver/tools/HeadlessShow.cs`, `screensaver/tests/BrowserBerryAiTests.cs`, `screensaver/tests/WidgetTests.cs`, `screensaver/tests/StateTests.cs`.
- **Approach** Extend the existing hatch and split paths, clean up bonds when a parent leaves, and share the protection and target eligibility logic with scoring and actual movement. Keep adulthood a gameplay state on the same cell grid.
- **Test scenarios**
  - Covers AE1. Before reaching the parent, test the near-food allowance. After reaching it, test Adventure at the radius edge, wrapping on and off, and a farther berry ranked above an eligible close one.
  - Check equal length, outgrowth, lifelong bond, and parent death or exit. Verify release in the same tick and after checkpoint resume.
  - Parent, dependent sibling, unrelated snake, and a head contact exercise the family rule without weakening physical climb cost.

### U3. Add tray population actions and roster selection

- **Goal** Cover R6 and R7 using KTD4.
- **Dependencies** U1, U2.
- **Files** `screensaver/widget/Widget.cs`, `screensaver/ScreenOverlay.cs`, `screensaver/World.cs`, `screensaver/GenePanel.cs`, `screensaver/SpeciesLibrary.cs`, `screensaver/StateStore.cs`, `screensaver/tests/WidgetTests.cs`, `screensaver/tests/StateTests.cs`.
- **Approach** Extend the existing Birth menu with a positive-integer count and selected species. Use stable snake IDs for both roster and head hit testing. Reuse existing gene editing and save handling.
- **Test scenarios**
  - Covers AE2. Clear while paused with a selected snake, queued births, and eggs. Save and reopen, then repopulate with a selected species.
  - Spawn N random snakes and N copies of a saved species through the tray path. Preserve distinct IDs and independent genomes.
  - Cancel or enter an invalid count. Remove a selected snake before an edit completes. The command changes no unintended snake and the inspector shows the current state.

### U4. Add fruit growth, opacity, and full-moon expression

- **Goal** Cover R9 and R10 using KTD5 and KTD6.
- **Dependencies** U1.
- **Files** `screensaver/Ecology.cs`, `screensaver/Snake.cs`, `screensaver/World.cs`, `screensaver/Genes.cs`, `screensaver/Daylight.cs`, `screensaver/GenePanel.cs`, `screensaver/StateStore.cs`, `screensaver/tests/EcologyTests.cs`, `screensaver/tests/SnakeTests.cs`, `screensaver/tests/LightTests.cs`, `screensaver/tests/StateTests.cs`.
- **Approach** Extract the fruit-growth event from successful consumption, including color-insensitive eaters. Append the gene before `Gene.Count` and extend legacy genome and learned vectors. Keep handling of poison, fruit nutrition, and other growth as separate outcomes.
- **Test scenarios**
  - Covers AE3. Consume matching and poisonous berries at 0%, intermediate values, and above 100%. Verify that 135% grants one opaque square and one 35%-opacity square.
  - Compare off-peak and full-moon opacity with the same allele and timestamps across hosts. A saved pending award and a saved species retain their values after reload.
  - Exercise consecutive berry awards, simultaneous ordinary growth, a vacating-tail landing, and a split followed by normal motion and tail loss. Verify opacity stays aligned with the right segments.

### U5. Render baby vision and body opacity

- **Goal** Cover R4 and the visible part of R9 using KTD2 and KTD7.
- **Dependencies** U2, U4.
- **Files** `screensaver/ScreenOverlay.cs`, `screensaver/BrowserSnakeSkin.cs`, `screensaver/StateStore.cs`, `screensaver/SettingsDialog.cs`, `screensaver/ShowLog.cs`, `screensaver/controlpanel/AppSettings.cs`, `screensaver/controlpanel/GridPreview.cs`, `screensaver/controlpanel/GdiGridRenderer.cs`, `screensaver/controlpanel/GpuGridRenderer.cs`, `screensaver/controlpanel/RenderStep.cs`, `screensaver/tools/ShowReplay.cs`, `screensaver/tests/ReplayOverlayTests.cs`, `screensaver/tests/GridRendererTests.cs`.
- **Approach** Use shared eligibility for the native/widget view and snapshots. Wire the live setting and existing Control Panel Vision controls. Compose segment opacity with existing skin, split, and layer rendering.
- **Test scenarios**
  - A mixed baby/adult scene draws one small outline for each dependent baby and none for the adults. Disable and reopen the live setting, and test Vision off in preview and export. Simulation state is identical with either setting.
  - Verify wrap and board clipping, an old Browser Berry log with radius 100, a legacy non-Browser log, and new captures with partial segment opacity in GDI, GPU, and replay.

### U6. Verify population growth and extinction

- **Goal** Cover R8 using KTD8.
- **Dependencies** U2, U3.
- **Files** `screensaver/World.cs`, `screensaver/StateStore.cs`, `screensaver/tools/HeadlessShow.cs`, `screensaver/controlpanel/RunStep.cs`, `screensaver/tests/ShowTests.cs`, `screensaver/tests/HeadlessControlTests.cs`.
- **Approach** Reuse original founder IDs for survival reporting. Apply the same terminal decision at startup, on resume, and after each terminal tick.
- **Test scenarios**
  - Start with one snake and hatch descendants. Confirm population exceeds one without resetting the founder count.
  - Resume a run with zero living snakes and a viable orphan egg. It hatches and the run continues. A board with no snakes and no viable eggs completes and saves the terminal frame.

### U7. Add optional falls and the susceptibility gene

- **Goal** Cover R12, R13, and the Falling damage control in R14 using KTD9 and KTD10.
- **Dependencies** U1, U2, U4, U6.
- **Files** `screensaver/World.cs`, `screensaver/Snake.cs`, `screensaver/BrowserBerryAi.cs`, `screensaver/Genes.cs`, `screensaver/GenePanel.cs`, `screensaver/StateStore.cs`, `screensaver/SettingsDialog.cs`, `screensaver/controlpanel/AppSettings.cs`, `screensaver/controlpanel/SetupStep.cs`, `screensaver/tools/HeadlessShow.cs`, `screensaver/tests/WidgetTests.cs`, `screensaver/tests/StateTests.cs`, `screensaver/tests/SetupStepTests.cs`, `screensaver/tests/HeadlessControlTests.cs`.
- **Approach** Add the flag and gene migration. Run the fall check once at a valid move opportunity, using current heights after previous snakes have moved. Treat walls, wrap, occupancy and own-body legality consistently with shared movement. A forced downhill landing can choose a legal reverse and does not depend on the manual boost key. Keep paused snakes still and skip the extra check and RNG draw when the flag is off.
- **Test scenarios**
  - Covers AE5. Verify zero, one, two, and more than two lower exits. Exclude a wall and a blocked self-intersection. Verify equal-height ties are reproducible with the same seed and the same two finalists.
  - With controlled rolls, compare shallow and deep drops at negative, neutral, and positive susceptibility. Exercise a forced direction that differs from the manual or autonomous target.
  - Compare ascent, voluntary descent, and forced descent for the same drop and gene values. Check energy and maneuver stress using the shared cost path.
  - Verify both host settings and a checkpoint resume reproduce the same rule. An old save and a disabled control preserve the non-falling movement and RNG path.

### U8. Add the one-turn fall flash

- **Goal** Cover Flash fall landing in R14 and all of R15 using KTD10.
- **Dependencies** U5, U7.
- **Files** `screensaver/ScreenOverlay.cs`, `screensaver/ShowLog.cs`, `screensaver/StateStore.cs`, `screensaver/SettingsDialog.cs`, `screensaver/controlpanel/AppSettings.cs`, `screensaver/controlpanel/SetupStep.cs`, `screensaver/controlpanel/GdiGridRenderer.cs`, `screensaver/controlpanel/GpuGridRenderer.cs`, `screensaver/tools/HeadlessShow.cs`, `screensaver/tools/ShowReplay.cs`, `screensaver/tests/WidgetTests.cs`, `screensaver/tests/ReplayOverlayTests.cs`, `screensaver/tests/GridRendererTests.cs`, `screensaver/tests/SetupStepTests.cs`.
- **Approach** Publish the actual landing cell and turn after a successful fall. Coalesce simultaneous marks on one tile and use the same expiry in live and recorded views. Persist the display preferences independently of the physics flag.
- **Test scenarios**
  - Covers AE6. Verify the bright-white landing tile for the falling turn, including while paused on that turn. Advance one turn and verify the tile color is restored.
  - Render a capture whose ordinary snapshots straddle a fall. Check the flash appears for one game turn and never extends to a later turn due to a held frame.
  - Toggle only the flash and compare movement, gene activity, damage, food, occupancy, and RNG state.

### U9. Continue the last simulation in a new run

- **Goal** Cover R16–R18 using KTD11 and KTD12.
- **Dependencies** U1, U2, U4, U6, U7, U8.
- **Files** `screensaver/controlpanel/RunStep.cs`, `screensaver/controlpanel/RunStateMachine.cs`, `screensaver/controlpanel/MainForm.cs`, `screensaver/controlpanel/SetupStep.cs`, `screensaver/controlpanel/HistoryStore.cs`, `screensaver/tools/HeadlessShow.cs`, `screensaver/StateStore.cs`, `screensaver/ShowLog.cs`, `screensaver/tests/RunStepTests.cs`, `screensaver/tests/SetupStepTests.cs`, `screensaver/tests/HeadlessControlTests.cs`, `screensaver/tests/RenderHistoryTests.cs`.
- **Approach** Add a distinct runner source-folder argument and make it mutually exclusive with in-place resume. Cancel the automatic render countdown when continuation is selected. Validate the finalized source and a new unique output path before writing. Reuse the normal Run progress and History flow once the new runner accepts the checkpoint.
- **Test scenarios**
  - Covers AE7. Continue both a stopped and a time-limit run. Compare the new run’s first saved state with the source checkpoint and verify the first new turn against in-place resume with equivalent rules. Keep the old checkpoint, progress, and replay bytes intact.
  - Change compatible settings and verify they take effect on the new run’s first turn. Verify fresh-run-only inputs do not reset the inherited population or RNG. Treat a checkpoint with viable orphan eggs as usable even when no snakes are alive.
  - Keep **Proceed →** opening Render and **Resume** operating on the same folder. Verify that a click on continuation cancels countdown navigation, and that duplicate clicks cannot start two runners.
  - Reopen the app and resolve the latest stopped or finished run. Verify actionable errors for an active or locked source, a missing/corrupt checkpoint, an incompatible background, and a board with no snakes or viable eggs.

### U10. Extend random genome variation

- **Goal** Cover R19.
- **Dependencies** U4, U7.
- **Approach** Use the same seeded distribution in all random birth paths. Give each gene a tail on both sides of its typical value, with a tenfold probability reduction for each doubling of deviation. Persist and edit the raw finite value. Preserve saved alleles and the existing inheritance path.
- **Verification** Check deterministic draws, the tail probability, representative negative and greater-than-100% values, and checkpoint and species round trips.

---

## Verification Contract

- Run `./screensaver/build.ps1 -Test`. Build the native default plus `-Widget`, `-Headless`, `-Replay`, and `-ControlPanel` separately.
- Verify the idle screensaver, tray population controls, and Control Panel setup and replay in an isolated Windows desktop or the repo's existing smoke harness. Check a fresh profile and an older saved board.
- Render one deterministic, baby-containing Browser Berry capture twice at identical resolution, frame rate, and encoder settings. Compare Vision off and baby circles on. Record render/encode elapsed time and the number of drawn circles. Include a populated stress case with a 987-start capture if practical and report the actual baby count. No slowdown estimate is asserted before measurement.
- Measure the optional fall check in the same populated workload. Verify the disabled path does no extra layer or RNG work, and compare the enabled path with the flash on and off to isolate rendering cost.
- Exercise **Continue from last run** from both stopped and finished Run summaries. Open the first scene of the new replay and confirm that its source tick matches the previous checkpoint.

## Definition of Done

- All units satisfy their cited requirements and pass the applicable checks as one shared-engine build.
- Checkpoints keep family, population, and segment state across resume. The widget, native screensaver, and Control Panel use the same game rules for equivalent inputs.
- Replay fixtures cover both overlay settings, legacy inputs, and new opacity. Temporary probes and abandoned code stay out of the change set.

### Sources

- Current shared rules and rendering are grounded in `screensaver/World.cs`, `screensaver/Snake.cs`, `screensaver/BrowserBerryAi.cs`, `screensaver/ShowLog.cs`, and `screensaver/tools/ShowReplay.cs`.
- Machine-local legacy references are the browser baseline at `D:/znake/snake_fibonacci_subpixel_tail_fusion_fixed.baseline.html` (`resolveDependentTarget`, `familyBodyPass`, and `chooseAI`) and `D:/znake/src/maternal_bond_and_adventure.js` (`calculateEffectiveAdventureRadius` and `shouldChildRemainDependent`). The requirements above govern differences between the ports.
