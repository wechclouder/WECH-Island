# WECH ISLAND Music 1.2 · QA matrix

Separate candidate. Prior releases and their test evidence remain intact; no production installation, OS settings or user media changes in QA.

| ID | Requirement | Expected evidence | State |
|--|--|--|--|
| V12-01 | Build | Actual win-x64 .NET 10 build result | pending |
| V12-02 | Layout | Actual compact/expanded dimensions and current DPI | pending |
| V12-03 | Real session | Read-only SMTC, actual spectrum aggregate, no playback command | pending |
| V12-04 | Timeline | Real duration/seek availability + five synthetic states | pending |
| V12-05 | Time | Visible local clock and read-only system status | pending |
| V12-06 | Pet | Actual vector/rendered hippo, visible in intended mode(s), no extra clutter | pending |
| V12-07 | Position | Synthetic in-process move/reset state, boundary clamp and normalized coordinates; QA prefs isolated | pending |
| V12-08 | Drag | Code path / test-window coordinates only; no drag of user production window | pending |
| V12-09 | Settings/focus | Actual routed right-button settings, no user settings modified, focus style and readability | pending |
| V12-10 | Optics | Generated fixture shader and dark/light/mixed contrast, no private desktop capture | pending |
| V12-11 | Package | Independent release/music-v1.2, CRC/SHA, setup payload verifier, no install | pending |
| V12-12 | Performance | Actual process samples if available; no controlled idle, FPS or 240Hz promises | pending |

Private real media screenshots remain local; public preview uses only generated fictional art/title/bars and silent visual fixtures.

## Executed v1.2 evidence

- Integrated music1.2 build 0 errors, one WFO0003 DPI manifest warning in QA rebuild; real Manrope glyph font verified. Geometry PASS 3/3 exact 80×24, 150×32, 290×128 DIPs (96 DPI physically equal). Other DPI/high refresh unverified.
- Read-only current SMTC playing media title/artist, UI/adapter match. Real session known duration/seek permitted; UI flags and duration label match. Actual spectrum 5/5 valid, nonzero, varied, max normalized .6887; no audio saved, no media commands; synthetic FFT 8/8.
- Timeline synthetic 5/5 including known-seek, known read-only, unknown, clamp max/min. Passive PreviewFraction=null in all 5: no fabricated time preview. Cursor Hand only permitted duration/seek, Arrow otherwise. Actual seek action not triggered.
- Hippo PASS 3/3: idle rendered 274 nontransparent pixels/250 unique RGB; hidden playing compact; expanded 249 pixels/220 unique RGB. QA-only ShowHippo toggle hides both and restores default. Eye review confirms detailed original vector face visible with clock, no real media art in public demo. Animation and pet paused state not measured over long sessions.
- QA-only position PASS: real MoveBy delta, normalized X/Y prefs, save/clamp left/right, ResetPosition centered at top. InteractiveAncestor PASS: playback and timeline excluded from drag, free shell allowed. Physical pointer drag not simulated, production app not moved, QA prefs not persisted.
- Clock/battery state valid, focus visual adorners disabled 3/3 playback buttons, synthetic right-click settings opened. Lens synthetic QA ShaderAvailable=True, LiveBackdrop=False, edge pixels changed 17135/23216 mean RGB diff 99.0434; dark/light/mixed contrast 3/3. No private desktop capture or settings changed. Visual inspected screenshots, small optical slider label ellipsis remains.
- Public fictional previews include new pet and clock; demo uses actual WPF frames over generated artwork/backdrop, synthetic visual bars, no real track or audio. Private local QA screenshots separate. Previous releases untouched.
- Actual production PID15432 measured 31.442s / 15 samples, 8 logical CPUs, interactive state not controlled (workload changed near 25s). CPU weighted mean 1.2983%, sample max 6.8396%; RAM working set mean 129.82 MiB (124.91–148.68), private mean 57.36 MiB max 79.09. Per-process GPU max-engine mean 2.5967%, median .4178%, peak 12.7945%; dedicated GPU memory mean 6.33 MiB range 4.04–15.70; 15/15 valid. Raw tests/music-v1.2-perf.json. No strict idle/playback A/B, total adapter or Fortnite FPS claim.
- Final music1.2 package PASS, Setup embedded verifier exit0, unsigned and not installed, portable 482 entries and source ZIP CRC clean. Prior Music1.0/1.1 QA/perf and compiled-out old panels, private captures excluded. Silent H264 demo decoded 96 frames at 800×500/16fps/6 seconds. SHA256SUMS verifies final archives, demo and original fictional/pet previews.
