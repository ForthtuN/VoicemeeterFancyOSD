# RTX HDR diagnostics (experimental)
Do not install over your normal FancyOSD. Extract this Actions artifact to a separate directory. Keep Windows HDR, RTX HDR, game mode, screen, and NVIDIA settings identical for every run. Make sure only **one** overlay is active at a time; exit the original tray app first.

1. **Baseline:** Launch normal VoicemeeterFancyOsdHost.exe and change gain as usual. Observe the screen during and after the indicator.
2. **Opaque WPF A/B:** Exit the tray app. In PowerShell from the extracted directory:
   ```powershell
   $env:FANCYOSD_OPAQUE_PROBE='1'
   Start-Process .\VoicemeeterFancyOsdHost.exe
   Remove-Item Env:FANCYOSD_OPAQUE_PROBE
   ```
   The actual normal indicator is still used, but its window is fully opaque. Black corners are expected. This helps identify whether the WPF layered surface contributes to HDR interruptions. Exit it again.
3. **DirectComposition A/B:** With Voicemeeter running, open PowerShell in the HDRProbe subfolder:
   ```powershell
   .\HdrProbe.exe 'C:\Program Files (x86)\VB\Voicemeeter\VoicemeeterRemote64.dll' 'Bus[0].Gain'
   ```
   Change the selected gain. The native app reads the real gain (no audio writes) and displays it briefly in a separate click-through D3D11/DirectComposition swap-chain window. Change the parameter to the actual strip or bus you operate, for example Strip[0].Gain. DLL path must match your installation. Ctrl+Shift+F12 exits the probe. Do not copy the probe EXE alongside the project's fake DXGI.dll; keep its own subfolder and working directory.
   
The native prototype is intentionally a small gain-only indicator on the primary display. It does not duplicate full strip/mute/routing controls. It should work in borderless games; true exclusive fullscreen visibility is not guaranteed. Verify actual **RTX HDR during display and after dismissal**, not just whether Windows says HDR is enabled. If HDR still drops with DirectComposition, rewriting the whole UI is unlikely to be justified.

No guarantee of RTX HDR compatibility until measured on an RTX HDR-capable system; the GPU/driver's composition policy is outside the overlay's control. CI can build the native and WPF binaries and attempt a hidden DirectComposition self-check, but cannot verify NVIDIA RTX HDR.


## Final ordinary HWND experiment
This independent probe uses an opaque conventional Win32 topmost no-activate popup with a DXGI flip-discard swapchain created by CreateSwapChainForHwnd, not DirectComposition. It uses no layered / no-redirection style. The normal gain indicator is drawn with opaque BGRA8 color; transparency is intentionally unavailable. Use the same command-line arguments and primary-monitor placement as the other probes. hdr-hwnd-probe.log confirms actual HRESULTs for swapchain creation, drawing and presenting. The hidden CI self-check cannot certify visible HDR; comparison with live game presentation and visual HDR is required. No hooks or game-specific code, no settings changes.
