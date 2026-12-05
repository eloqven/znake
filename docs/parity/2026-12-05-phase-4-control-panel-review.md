# Znake Phase 4 — Run / Render / History UX and performance review

Reviewed: 2026-12-05 03:10 +02:00  
Repository: `D:/znake-widget-trial/source`  
Branch: `feat/znake-control-panel`  
HEAD: `90507ec2580373e3f8bd5214b95476328abea164`  
Dirty entries at review start: 51  
Frozen review candidate: `C:/Users/and_v/AppData/Local/ZnakeParityEvidence/phase4-review-20261205-030553/candidate`  
Evidence root: `C:/Users/and_v/AppData/Local/ZnakeParityEvidence/phase4-review-20261205-030553`

Phase 4 was **report-only**. No Phase 4 source was modified. The reviewed live files and frozen candidate were SHA-256 identical before report generation; see `reviewed-source-hashes.json`.

## Executive result

No P0 or P1 issue was found in the reviewed Run / Render / History baseline.

Five actionable **P2** findings and one **P3** UX mismatch remain:

1. Live preview/log polling performs synchronous file I/O and JSON parsing on the WinForms UI thread, including while the Run page is hidden.
2. Setup edits synchronously flush and replace `settings.json` on every value change / text keystroke.
3. History startup and refresh synchronously rescan every run folder and scale linearly with history size.
4. Render child processes are not owned by the UI lifecycle; closing/disposing the panel can leave ShowReplay/FFmpeg running.
5. Render history records the requested encoder mode, not the actual encoder used after selection/fallback.
6. Floating preview controls keep hard-coded dark colors in Light mode.

The requested panel structure is present: Run, Render and History are separate views; Run controls are lifted into the top toolbar; History paths are clickable; Setup says “Original Berry AI”; zoom options include 5 and 55; old presets are normalized when loaded; standard controls support light/dark palettes; and render statistics have optional background/opacity controls.

---

## Findings

### P2 — live replay polling and parsing runs on the UI thread even when Run is hidden

**Location**

- `screensaver/controlpanel/RunStep.cs:40-41`
- `screensaver/controlpanel/RunStep.cs:144`
- `screensaver/controlpanel/RunStep.cs:172-173`
- `screensaver/controlpanel/RunStep.cs:339-392`
- `screensaver/controlpanel/RunStep.cs:424-425`
- `screensaver/controlpanel/MainForm.cs:376-386`
- `screensaver/controlpanel/LogTail.cs:35-91`

**Actual behavior**

A running simulation starts two WinForms timers. Statistics poll every 750 ms. Geometry polling is changed to **50 ms** when fall flashes are enabled and **100 ms** otherwise.

The geometry timer calls `LogTail.Poll()` directly on the WinForms UI thread. Poll opens the replay log, allocates a byte array for all unread bytes, reads the whole pending chunk, splits it into lines and deserializes each complete record.

Switching away from Run only calls `SetHeaderActive(false)`; the simulation timers continue until `FinishRun`. The hidden Run page therefore keeps consuming replay-log I/O/parsing and preview-state work even though no preview is visible.

**Measured evidence**

Scratch CPU probe:

- 10,001-record / 731,251-byte backlog: **132.145 ms**
- 1,000 newly appended records: **22.549 ms**
- 1,000 empty polls: **91.188 ms total**

The expensive case is accumulated parsing, especially with per-tick recording and an unlimited/fast simulation.

Evidence: `phase4-probe-2.log`, `phase4-static-evidence.txt`.

**Impact**

Visible UI stalls and uneven interaction during fast runs. Work continues when the Run page is hidden, reducing the benefit of separate Run/Render/History pages and creating avoidable contention with the simulation writer.

**Confidence:** high; call path inspected and parsing cost measured against the frozen candidate.

**Suggested minimum fix**

Keep lightweight completion/status observation, but move replay-log parsing off the UI timer. Coalesce to the newest required preview state, bound bytes/records processed per cycle, and suspend or greatly reduce geometry polling when Run is not visible. Marshal only the finished scene update back to the UI thread.

**Regression fixture**

Feed a synthetic replay backlog while the UI message loop is active. Assert the UI callback remains bounded, newest preview state is eventually shown, partial lines are preserved, and hidden Run view does not perform geometry parsing/redraw work.

---

### P2 — Setup persists settings with a durable disk flush on every edit

**Location**

- text/value event wiring: `screensaver/controlpanel/SetupStep.cs:319-343`
- form-change path: `screensaver/controlpanel/SetupStep.cs:357-362`
- save subscriber: `screensaver/controlpanel/MainForm.cs:220-223`
- atomic writer: `screensaver/StateStore.cs:321-340`

**Actual behavior**

Text fields including background path, saved snake path, output root and vine shrink rate use `TextChanged`. Each edit calls:

1. `PersistToSettings()`
2. `RefreshCliPreview()`
3. `SettingsChanged`
4. `settings.Save(dataRoot)`

The save is not a cheap in-memory update. `JsonFiles.Write` writes a temporary file, performs `stream.Flush(true)`, then atomically replaces the live settings file while maintaining the previous-file backup.

**Measured evidence**

200 sequential settings saves in the scratch candidate:

- total: **2381.813 ms**
- average: **11.9091 ms per save**

Evidence: `phase4-probe-2.log`, `phase4-static-evidence.txt`.

**Trigger**

Typing or editing any text-backed Setup field, plus many spinner/checkbox changes.

**Impact**

Keystroke-level UI blocking and unnecessary durable-write/replace churn. On slower, busy or synchronized storage this can become more pronounced.

**Confidence:** high; event chain inspected and disk-write cost measured.

**Suggested minimum fix**

Update the in-memory Setup model and CLI preview immediately, but debounce durable settings persistence or commit on edit completion / focus loss / launch / close. Keep the existing atomic write and backup behavior for the actual persisted commit.

**Regression fixture**

Generate a burst of many `TextChanged` events and assert the live model updates immediately while disk persistence is coalesced to one final write after the debounce/commit boundary. Verify close/start still persists the final value.

---

### P2 — History startup and refresh synchronously rescan every run folder

**Location**

- `screensaver/controlpanel/HistoryStore.cs:63-75`
- `screensaver/controlpanel/HistoryStore.cs:96-106`
- `screensaver/controlpanel/HistoryStore.cs:153-183`
- startup: `screensaver/controlpanel/MainForm.cs:89`
- History navigation: `screensaver/controlpanel/MainForm.cs:386`
- list population: `screensaver/controlpanel/RenderStep.cs:60-71`

**Actual behavior**

`HistoryStore.List()` loads the history catalog and then calls `RefreshFromFolder` for every entry. Each existing run folder may read and deserialize both:

- `progress.json`
- `render.json`

This happens synchronously on the caller thread.

Control-panel construction calls `runStep.RestoreLastSummary()`, which calls `LatestCompletedRun()`, which calls `List()`. Entering History calls `RefreshHistory()`, which calls `List()` again.

**Measured evidence**

Synthetic 400-run catalog, with progress and render sidecars:

- first `List()`: **344.298 ms**
- second warm `List()`: **317.730 ms**
- `LatestCompletedRun()`: **311.856 ms**

Evidence: `phase4-probe-2.log`.

**Impact**

Startup delay and History-tab freezes grow roughly with the number of recorded runs. This also explains why combining History work with Render can make the panel feel slower even when rendering itself is not active.

**Confidence:** high; measured on the exact frozen implementation.

**Suggested minimum fix**

Treat `history.json` as the fast catalog. Refresh folder metadata lazily/asynchronously, or only when an entry is selected/stale/visible. Avoid a full folder scan merely to obtain the latest completed run. Keep missing-folder handling and refresh semantics intact.

**Regression fixture**

Create several hundred synthetic history entries. Assert startup/latest lookup and initial History navigation do not synchronously read every folder; asynchronously refreshed entries must converge to the same metadata/order.

---

### P2 — Render process can outlive the control panel with no cancellation ownership

**Location**

- `screensaver/controlpanel/RenderStep.cs:101-173`
- `screensaver/controlpanel/MainForm.cs:248-265`
- `screensaver/controlpanel/MainForm.cs:279-281`

**Actual behavior**

`StartRender` creates the replay process as a local variable, attaches an `Exited` callback and disposes the `Process` object only after the child exits. `RenderStep` retains no process field and exposes no render cancellation/stop method.

The form-closing path coordinates only an active simulation run. `IsRendering` prevents a self-update restart, but it does not prevent ordinary form closure and does not terminate the render child.

**Dynamic evidence**

The Phase 4 probe launched a harmless dummy replay child, confirmed `RenderStep.IsRendering == true`, disposed the Render control, and checked the child:

`RENDER_DISPOSE renderingBefore=True ... childAliveAfterDispose=True`

Evidence: `phase4-probe-2.log`.

**Impact**

Closing the control panel during a render can leave ShowReplay and its FFmpeg work running after the UI disappears. The user also has no cooperative Render-cancel operation, and the final UI/history callback is lost when the owner is gone.

**Confidence:** high; dynamically reproduced without FFmpeg/GPU.

**Suggested minimum fix**

Own the render `Process` as RenderStep state, add a cooperative cancel/stop path, and include active render handling in form close. Coordinate child/FFmpeg cleanup with ShowReplay rather than only disposing the wrapper object. Do not publish/update final render metadata after cancellation.

**Regression fixture**

Use a long-running dummy replay child. Start render, request cancel/close, and assert bounded child termination, no orphan process, correct UI state, and no success sidecar/final-output replacement after cancellation.

---

### P2 — render provenance records requested encoder rather than actual encoder used

**Location**

- codec selection/fallback: `screensaver/tools/ShowReplay.cs:402-408`
- replay-owned render metadata: `screensaver/tools/ShowReplay.cs:411-415`
- control-panel sidecar: `screensaver/controlpanel/RenderStep.cs:176-205`
- `screensaver/controlpanel/HistoryStore.cs:13-22`

**Actual behavior**

ShowReplay resolves an encoder from the requested value. If the selected hardware codec fails, exact replay retries with `libx264`.

After success, the control panel writes its own history sidecar with:

`Encoder = enc`

where `enc` is the **requested** UI mode such as `auto`, `nvenc`, `amf` or `qsv`.

ShowReplay's own `.render.json` records timeline/FPS/ticks/frame range but not the final codec. There is therefore no authoritative persisted field for “actual encoder used,” and History can imply hardware encoding even when the successful output was the CPU fallback.

**Trigger**

Auto/hardware encoder selection followed by fallback, or any situation where requested and resolved codec differ.

**Impact**

Incorrect render provenance, weaker reproducibility and misleading troubleshooting/history data.

**Confidence:** high from the deterministic control flow. No GPU encoder was executed.

**Suggested minimum fix**

Have ShowReplay persist both the requested encoder and final successful codec in its authoritative render metadata. RenderStep/History should consume that result rather than infer actual encoder from the request.

**Regression fixture**

Use an injectable/fake encoder-selection path where the first codec fails and libx264 succeeds. Assert the resulting metadata contains distinct requested and actual codec fields and History displays/retains the actual one.

---

### P3 — floating layer controls remain dark-themed in Light mode

**Location**

- `screensaver/controlpanel/FloatingLayerControls.cs:54-68`
- theme traversal: `screensaver/controlpanel/Theme.cs:66-143`

**Actual behavior**

The floating preview control correctly uses a shaped Region, so the gaps around its labels/sliders are genuinely transparent rather than one solid rectangular panel.

However, its custom paint code hard-codes a dark fill plus white/black/light-green drawing colors. Theme application can change ordinary control colors, but `FloatingLayerControls.OnPaint` does not use them or receive a palette. The same dark visual treatment is therefore painted in Light mode.

**Impact**

The main control-panel theme switches, but the floating preview controls do not fully participate. Contrast may still be readable, but the component is visually inconsistent with the requested light/dark treatment.

**Confidence:** high from custom paint path inspection.

**Suggested minimum fix**

Make the custom control theme-aware while preserving the shaped transparent Region. Derive label/outline/accent/backdrop colors from the active palette and, if desired, expose a controlled backdrop alpha rather than a fixed dark fill.

**Regression fixture**

Offscreen-paint the floating control under both palettes. Verify theme-dependent colors and that the known transparent gap remains outside the Region.

---

## Verified requested UX and clean paths

### Separate Run, Render and History views

**Inspected.** Render and History are distinct main panels. History hosts `renderStep.HistoryView`, while Render hosts the render controls. Navigation toggles those panels independently.

### Header and preview space

**Inspected.** Run command/state controls are moved into the top toolbar and their former local header is hidden/collapsed. The Run body gives its remaining percentage row to the preview.

### Clickable History paths

**Inspected.** The folder column is hit-tested; clicking it opens the exact run folder through Shell execution.

### Original Berry AI wording

**Inspected.** Setup's checkbox text is exactly **“Original Berry AI.”**

### Zoom options

**Inspected and covered by tests.** Setup contains **5, 8, 13, 21, 34, 55**. App/UI zoom separately supports 100–550%.

### Existing presets / migration

**Inspected and covered by tests.** Older presets are cloned and passed through `NormalizeDefaults()` when loaded, so newly introduced Setup fields receive defaults. Existing preset CRUD is preserved.

### Render statistics background and opacity

**Inspected.** Render exposes a Statistics background checkbox and 0–100 opacity control; values persist through AppSettings and render sidecar data.

### Standard light/dark theming

**Inspected and tested.** Normal panels, labels, inputs, buttons and list views are palette-driven. The custom floating overlay exception is finding 6.

### Preview bitmap/GDI lifecycle

**Inspected.** GDI cached background images are disposed on replacement and renderer disposal. Temporary offscreen backgrounds are disposed in `finally`. `GridPreview.SetRenderer` removes/disposes the previous renderer.

No actionable GDI bitmap leak was found in the reviewed paths.

### Log tail partial/truncation handling

**Inspected.** `LogTail` retains incomplete trailing JSON in `pending` and resets its offset/state if the writer truncates the file. The performance issue is synchronous parsing frequency, not loss of partial lines.

---

## Evidence summary

### Executed

1. **Complete deterministic CPU suite**
   - wrapper: `run-full-tests.ps1`
   - output: `full-tests.log`
   - exit: 0
   - result: **PASS 1037 deterministic screensaver checks**

2. **Phase 4 performance/lifecycle probe**
   - source: `Phase4Probe.cs`
   - wrapper: `run-phase4-probe.ps1`
   - output: `phase4-probe-2.log`
   - measured:
     - settings save: 200 writes / 2381.813 ms, 11.9091 ms average
     - History 400 entries: 344.298 ms then 317.730 ms
     - latest completed lookup: 311.856 ms
     - 10,001-record log backlog: 132.145 ms
     - 1,000-record incremental parse: 22.549 ms
     - render child remains alive after RenderStep disposal

3. **Static call-path evidence**
   - `phase4-static-evidence.txt`
   - captures hidden run polling, Setup persistence chain, History rescans, render-process ownership, encoder provenance, requested UX and floating-overlay paint colors.

4. **Source fingerprints**
   - `source-hashes.json` — initial snapshot
   - `reviewed-source-hashes.json` — 21 reviewed files
   - live vs frozen candidate before report: **DRIFT_COUNT=0**

### Inspected but intentionally not executed

- GPU preview API/device behavior.
- hardware encoder execution/failure.
- GPU simulation.
- installed/live control-panel binary.
- live user's active simulations.
- production deployment.

### Harness note

The initial snapshot wrapper surfaced Robocopy exit code `1`, which is Robocopy's normal “files copied successfully” status. The candidate and hashes were produced successfully; this was not a repository/test failure.

---

## Prioritized remediation recommendation

1. Move/coalesce live replay parsing away from the UI thread and suppress hidden geometry work.
2. Debounce/coalesce Setup settings persistence instead of fsyncing each edit.
3. Make History catalog display fast and refresh run-folder metadata lazily/asynchronously.
4. Give Render explicit process ownership and cancellation/close cleanup.
5. Record the actual encoder selected after fallback.
6. Make the floating preview overlay palette-aware.

These changes should be independently measurable. None require simulation-physics changes.

## Continuation note

The next bounded review phase, **only if authorized**, is Phase 5: static/CPU-only GPU architecture and integration audit.

Do **not** repeat Phase 2 ecology, Phase 3 exact-tail/replay, or Phase 4 control-panel work unless source hashes drift. Do not deploy, merge, alter installed binaries, or execute GPU APIs/devices as part of Phase 5.
