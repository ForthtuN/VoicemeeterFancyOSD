# Candidate: native presentation for the normal FancyOSD (Windows x64)
Keep Presenter/FancyOsdPresenter.exe in its own subfolder beside the normal installation. Do not copy the host's DXGI.dll into this subfolder. Stop the diagnostic HdrProbe before testing: the new helper is driven by the normal app and is **not** another Voicemeeter client.

With the normal default, Interactable off, the existing WPF layout and bindings produce premultiplied BGRA frames for an isolated D3D11/DirectComposition flip-sequential swap chain. Only that native no-redirection popup appears; the hidden WPF surface supplies the colors, labels, mute/routing indicators and animation. Position comes from normal display settings. Each active sample is bounded, stale video frames are not queued, and capture stops on hide. Acrylic/desktop backdrop blur on the old host is not captured.

Interactable on deliberately uses the existing mouse-enabled WPF UI; turning it on is **not** an HDR-safe mode. Setting the process environment variable FANCYOSD_WPF_RENDERER=1 also selects the previous backend. Missing/unavailable native presenter falls back to WPF (a runtime error is logged); device reset recreates the backend. The parent exit closes the input stream and dismisses the helper.

The standalone gain-only probe passed a live check, but **this integrated candidate has to be tested separately** for HDR during ordinary volume and mute changes, after an application/game restart, and after dismissing the indicator. Ordinary Windows CI cannot certify NVIDIA RTX HDR.
