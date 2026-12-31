# Changelog

## 1.2.2.6 — Enhanced preview

### Fixed

- Retire a stalled native HDR presenter after a bounded pipe-write deadline, including when a hide is queued; restore normal WPF only if the popup is still active and visible.
- Defer display-change recovery until native presenter startup and teardown complete; retain hide, shutdown and GPU recovery cancellation guards.
- Cancel pending GitHub release requests when an update attempt is canceled so retry is not held by the outstanding request.

### Compatibility and distribution

- New release builds and verification run on Windows x64 only. Previous x86 releases remain available.
- Keep the updater on the maintained ForthtuN/VoicemeeterFancyOSD latest stable release endpoint and reject prerelease responses. The experimental release remains an opt-in preview.
- No changes to popup themes, color picker, gain behavior or HDR renderer visual output.

## 1.2.2.5 — Enhanced preview

### Added

- Three whole-popup themes (Original, Black and White), independent outer-corner selection and a safe preview.
- Independently configurable outline and normal fader colors, with per-color theme reset.
- A dark WPF color picker with palette, HEX/RGB input, current/selected swatches, and Apply/Cancel.
- Opt-in experimental x64 HDR-friendly opaque HWND presenter for passive OSD.

### Improved

- Hardened startup ownership and shutdown, display re-entrancy, update cancellation, pipe deadlines, file handle handling and release packaging.
- Original appearance and previous INI values are preserved when new appearance settings are not selected.
- Added appearance regression coverage and an isolated WPF UI smoke check.

### Compatibility

- Existing executable names, repository update endpoint and archive layout are unchanged.
- True translucent rounded outer corners and opacity fades are unavailable when the experimental opaque presenter is selected.
- RTX HDR and fullscreen behavior remain dependent on the actual game, GPU, driver and Windows environment. This is a development preview.


## 1.2.2.4

### Improved

- The normal OSD preserved NVIDIA RTX HDR while changing volume on a tested Windows/NVIDIA configuration.
- Avoid showing a temporary WPF window when querying monitor DPI; correct mixed-DPI positioning and screen fallback.
- Restore invalidated render surfaces after display changes and NVIDIA GPU recovery, and retry persistent Voicemeeter API errors with a bounded recovery policy.
- Keep the low-frequency polling interval while paused, avoiding unnecessary timer changes and log writes.
- Restore window settings safely, retain configured scaling, and keep settings accessible in narrower windows.

### Fixed

- Preserve existing configuration when reading fails, and apply the saved render mode reliably at startup.
- Avoid sending update-close signals to unrelated executables or other installations.
- Validate numeric settings, keep strip selections synchronized, and refresh the Info tab when reopened.
- Correct SEL button changes and animation handling, and hide unsupported Standard-edition controls.
- Correct exclusive screen boundaries, 32-bit Win32 style conversion, and the x86 build output mapping.
- Prevent a hidden OSD from becoming visible during a DPI notification.

### Compatibility

- Windows x64 and x86 portable packages include the normal executable and optional fullscreen host.
- RTX HDR behavior can still depend on the game, driver and presentation mode; the separate fullscreen host has not been verified to preserve it in every case.
- The standalone DirectComposition probe remains experimental and is not included in the stable downloads.

## 1.2.2.3

### Improved

- Smoother gain movement in the OSD.
- Better visual feedback while volume is changing continuously.
- Improved fade and control animations.
- Lower overhead when using the Very Fast polling option.
- More reliable configuration reloads and shutdown handling.
- Safer self-updates and rollback behavior.
- Better fullscreen overlay cleanup when the OSD hides.

### Fixed

- Fixed an issue where the OSD could occasionally stop appearing until the application was restarted.
- Fixed Very Fast polling not actually running at 140 Hz.
- Fixed several window lifecycle issues that could leave stale overlay state behind.
- Fixed configuration watcher edge cases when files are replaced or renamed.
- Fixed updater problems with nested folders, failed installs and unsafe archive paths.

### Known issue

- NVIDIA RTX HDR may still temporarily drop in some games while the OSD is visible.

## 1.2.2.2

Base version from the original Voicemeeter Fancy OSD project.

