# WECH ISLAND Music-only smoke harness

Windows desktop test. Harness sets WECH_ISLAND_QA=1 for synthetic backdrop: do not capture the actual private desktop. Run only once the old WECH app is closed or under an explicit isolated QA session; avoid competing tray/hotkey instances. It does not issue playback, seek, next/previous, mute or volume commands, and does not change settings. It reads the real current Windows SMTC session, records booleans only (no track title in the log), tests deterministic geometry via the internal layout method, and verifies settings window opening through synthetic right-click where supported. Geometry forcing is a UI-only fixture, never evidence music was actually played. External player may still change state independently.

```
dotnet run --project tests/Music-Smoke/Music.csproj -c Release
```

Private screenshots under `bin/.../screens` may show existing song metadata/artwork. Do not include in a public archive or advert. For a public promotional demo use a synthetic player fixture and original/cleared visual assets only. No music is embedded in captures.

Expected DIPs: 80x24 idle, 150x32 playing, 290x128 expanded. Real monitor pixel counts depend on DPI. Settings window must be visible; direct method fallback does not count as physical right-click proof. Review alpha, text clipping, focus and legibility at different scales separately. CPU/GPU/RAM are independent process measurement; no Fortnite/FPS claim.

## Spectrum test without desktop or live audio

`dotnet run --project tests/Music-Smoke/Music.csproj -c Release -- --spectrum-only`

Feeds in-memory PCM16 tones at 80, 180, 350, 700, 1500, 3000 and 6000 Hz into the real seven-band analyzer and one silence fixture. Checks the dominant frequency band, normalization and silence. Never plays or records audio, never requests the microphone and never interacts with the current media session. This test does not prove real WASAPI capture availability.

Lens A/B: harness generates a high-contrast checkerboard PNG and compares the same OpticalLayer rendered with strength 0 and 1. `ShaderAvailable` must be true and edge-region RGB must change; live backdrop must remain disabled in QA mode. A pass verifies synthetic optical shader output only, not private desktop capture or arbitrary wallpaper behavior.

v1.1 harness additionally compares actual SMTC duration/CanSeek to UI state and tests known-seek/known-read-only/unknown/high/low synthetic progress without clicking. It checks visible playback buttons have no default focus adorner (does not steal keyboard focus) and validates optional local clock/battery status against system read-only values. Old v1.0 screenshots/metrics are separate, not proof of v1.1.

v1.2: separately verifies actual visible vector hippo pixels/visibility, and moves only its own test-window anchor within and beyond monitor bounds then calls reset. QA preference writes are disabled. This is not a physical drag test and never changes the user production window.
