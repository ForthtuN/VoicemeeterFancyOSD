<div align="center">

<img src="docs/images/fancyosd-enhanced-hero.png" alt="FancyOSD Enhanced: Original, Black and White themes, shown using the real application popup" width="100%" />

# FancyOSD Enhanced

### Your volume overlay. Your style.

See Voicemeeter gain, mute and routing changes without leaving your game or opening its mixer. A maintained, open-source enhancement of the original **Voicemeeter Fancy OSD** by A-tG.

<p>
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011-426A88?style=for-the-badge" alt="Windows 10/11" />
  <img src="https://img.shields.io/badge/.NET-10%20Desktop-5C4D91?style=for-the-badge" alt=".NET 10 Desktop Runtime" />
  <img src="https://img.shields.io/badge/OSD-Customizable-70C399?style=for-the-badge&logoColor=white" alt="Customizable OSD" />
  <img src="https://img.shields.io/badge/License-MIT-334653?style=for-the-badge" alt="MIT License" />
</p>

[**Download Enhanced**](#get-started) · [**Explore themes**](#make-the-overlay-yours) · [**HDR and fullscreen**](#hdr-and-fullscreen) · [**Report an issue**](https://github.com/ForthtuN/VoicemeeterFancyOSD/issues)

</div>

---

## Keep your mixer out of the way

Adjust volume while gaming, streaming or working. FancyOSD reacts to changes made in Voicemeeter, including changes triggered by Macro Buttons, and shows the controls that changed.

- **Gain, mute and routing feedback** in a compact on-screen display.
- **Smooth movement and visual feedback** while adjusting volume.
- **Three built-in themes** with independent outline, fader and corner choices.
- **A local preview** of your appearance, without changing your actual mixer volume.
- **Portable Windows builds**; no installer required.

## Make the overlay yours

Choose Original, Black or White. Each theme styles the entire popup, including its surface, fader, text and buttons.

<img src="docs/images/popup-theme-matrix.png" alt="Nine real FancyOSD popups comparing Original, Black and White with original, square and rounded outer corners" width="100%" />

**The choice is yours.** Keep the classic look, select a square black overlay or use soft corners on white. Corner shape is independent of the selected theme. Use the existing Scale, Background opacity and Border thickness controls to fit the overlay to your screen.

### Fine-tune the colors

<div align="center">
<img src="docs/images/dark-color-picker.png" alt="The dark FancyOSD color picker with current and selected swatches, hexadecimal input, palette, RGB sliders and Apply/Cancel buttons" width="372" />
</div>

Choose the popup outline and normal fader accent **independently**. The built-in picker offers 16 preset colors, editable HEX values and RGB controls, with a live swatch. Reset either color to its theme default at any time.

The Black theme starts with a white outline and blue fader. Original retains the classic palette and geometry. Red remains the indicator for values above 0 dB.

Open **Settings & Info → Options → OSD → Volume popup appearance** and use **Preview popup** to inspect your choices without changing your audio. The screenshots above are rendered from the actual WPF controls with sample strip names and values.

---

## HDR and fullscreen

FancyOSD uses a normal WPF overlay and includes an optional fullscreen host. Begin with the normal executable.

Enhanced also includes an **experimental HDR-friendly opaque presenter** for passive OSD on x64. It is an opt-in alternative; the normal overlay remains available. Enable it from the OSD options and restart the program if you want to test it.

- The opaque presenter is intended to improve compatibility with HDR-sensitive presentation paths.
- Its swapchain remains opaque. Original and Rounded corners use experimental HWND region clipping, while Square uses the full rectangle. The clipped exterior reveals the desktop, but per-pixel transparency and opacity fades are not available in this mode. If region creation fails, the native presenter keeps its rectangular fallback.
- HDR and fullscreen behavior depends on your game, Windows, GPU, driver and presentation mode. RTX HDR compatibility is not guaranteed. The normal executable preserved RTX HDR on a previously tested configuration; neither the experimental presenter nor every game/driver combination is certified.
- If the OSD cannot appear above a fullscreen app, try the optional fullscreen host after exiting the normal executable. Do not run both at once.

## What else has improved

This release builds on the previous fork's reliability, performance and fullscreen work.

- More consistent display and DPI recovery, startup ownership and window cleanup.
- The experimental native HDR presenter now has a bounded pipe-write deadline, including queued hides, and display-change recovery can defer until native startup finishes.
- Safer update handling and configuration saving, including cancellation of an in-progress release request and rollback edge cases.
- Bounded recovery when the Voicemeeter API fails or a GPU recovery is detected.
- Reduced work at high polling rates and while paused; the Very Fast option runs at 140 Hz.
- Improved gain motion, fades and control animations.

See the [changelog](CHANGELOG.md) for detailed release history.

---

## Get started

**FancyOSD Enhanced 1.2.2.6** is available as a development preview. The previous stable release remains available and is not automatically replaced by this prerelease.

| Platform | Download |
| --- | --- |
| Windows x64 (includes experimental HDR presenter) | [Download x64 ZIP](https://github.com/ForthtuN/VoicemeeterFancyOSD/releases/download/v1.2.2.6/VoicemeeterFancyOSD-1.2.2.6-win-x64.zip) |

New Enhanced releases are x64-only. Previous x86 releases remain available, including [1.2.2.5](https://github.com/ForthtuN/VoicemeeterFancyOSD/releases/tag/v1.2.2.5).

[**Release notes and checksums →**](https://github.com/ForthtuN/VoicemeeterFancyOSD/releases/tag/v1.2.2.6) · [Previous stable release](https://github.com/ForthtuN/VoicemeeterFancyOSD/releases/latest)

**Requirements:** Voicemeeter, a compatible 64-bit Windows 10/11 system and the x64 .NET 10 Desktop Runtime.

1. Install the [Microsoft .NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) if it is not already present.
2. Extract the entire `VoicemeeterFancyOSD` folder somewhere writable, outside Program Files.
3. Start Voicemeeter, then run `VoicemeeterFancyOsd.exe`. The app lives in the system tray.
4. Adjust a gain or mute control to see the OSD, then open its settings from the tray to customize its appearance.

If upgrading an existing portable copy, exit FancyOSD and keep a copy of the old folder or its `config` directory before replacing application files. The existing repo, executable names, INI format and updater-compatible archive layout are retained. The updater checks this fork's latest stable release at `ForthtuN/VoicemeeterFancyOSD` on GitHub, not the upstream project. Prereleases remain opt-in manual downloads.

### Troubleshooting

If the overlay cannot appear above a fullscreen app, the environment may not permit it. Some OpenGL applications may not display it correctly. The optional `VoicemeeterFancyOsdHost.exe`, `hostfxr.dll` and `DXGI.dll` are included in the x64 package. Try the normal executable first; the optional host is not guaranteed to preserve HDR.

If the experimental presenter causes trouble, turn it off and restart FancyOSD. It is only available on x64 and passive OSD, not interactivity.

For a reproducible issue, please include the release version, Windows version, GPU/driver, render mode and steps to reproduce. Remove personal information from screenshots and logs before attaching anything.

## Build and contribute

The application is a .NET 10 WPF project. The repository's [Windows GitHub Actions workflow](.github/workflows/test-build.yml) builds the x64 target, checks the release archive layout, runs regression and recovery checks and exercises the native presenter on the hosted runner.

The source is available under the [MIT license](LICENSE). Contributions and [bug reports](https://github.com/ForthtuN/VoicemeeterFancyOSD/issues) are welcome.

## Credits

**Original project:** [A-tG/VoicemeeterFancyOSD](https://github.com/A-tG/VoicemeeterFancyOSD), Copyright (c) 2021 A-tG. This is an independent maintained fork, not an official Voicemeeter/VB-Audio product.

The project also uses:

- [ini-parser](https://github.com/rickyah/ini-parser)
- [A-tG/voicemeeter-remote-api-extended](https://github.com/A-tG/voicemeeter-remote-api-extended)
- [WpfScreenHelper](https://github.com/micdenny/WpfScreenHelper)
- [Hardcodet NotifyIcon for WPF](https://github.com/hardcodet/wpf-notifyicon)
- Code derived in part from [ModernFlyouts](https://github.com/ModernFlyouts-Community/ModernFlyouts)

[Support the original developer](https://taplink.cc/atgdev) if you find the project useful.

---

<div align="center">

**See the change. Keep playing.**

[Download FancyOSD Enhanced →](https://github.com/ForthtuN/VoicemeeterFancyOSD/releases/tag/v1.2.2.6)

</div>
