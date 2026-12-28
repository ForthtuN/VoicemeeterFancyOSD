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

## HDR format experiment (candidate branch): four controlled modes

Same gain source, screen position and timing. Run from a separate HDRProbe directory with the normal OSD stopped. In PowerShell, remove both environment flags before each run:
`Remove-Item Env:FANCYOSD_PROBE_FP16,Env:FANCYOSD_PROBE_OPAQUE -ErrorAction SilentlyContinue`.
For FP16/scRGB set `$env:FANCYOSD_PROBE_FP16='1'`. For opaque set `$env:FANCYOSD_PROBE_OPAQUE='1'`. Both flags can be set for FP16 opaque. Start HdrProbe.exe with the ordinary DLL and gain arguments. Exit with Ctrl+Shift+F12. No settings are persisted. Compare baseline BGRA-alpha, FP16-alpha, FP16-opaque and BGRA-opaque; preserve game/driver/HDR settings and record actual PresentMon game modes plus visible HDR. Copy hdr-format-probe.log after each run (overwritten on restart).

The FP16 branch uses linear scRGB (Rec.709 primaries, gamma 1.0, nominal 80-nit white), the standard floating-point Advanced Color format that supports alpha. The opaque branch checks whether alpha blending itself is limiting MPO. CheckOverlaySupport and CheckOverlayColorSpaceSupport are scanout capability indicators only; they do not prove DWM will assign the surface a hardware plane. Neither format nor window style can compel DWM to keep another process in independent flip. See Microsoft Learn's "Use DirectX with Advanced Color on high/standard dynamic range displays" and "For best performance, use DXGI flip model". HDR10 RGB10/PQ is not used because the normal overlay needs transparency and HDR metadata for a full-screen PQ application is not the appropriate model for this desktop overlay.
