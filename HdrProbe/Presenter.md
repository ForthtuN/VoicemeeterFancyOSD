# Experimental Windows x64 opaque HDR-friendly mode

Enable Settings > OSD > HDR-friendly opaque OSD (x64 only), restart FancyOSD, keep Interactable disabled. The equivalent INI key in the OSD section is UseHdrFriendlyOpaqueRenderer = True (restart required). False (default) retains ordinary WPF behavior. The existing normal app settings, layout, strip labels, gain and mute logic are unchanged. The native helper is located in Presenter/FancyOsdPresenter.exe in its own directory, never beside the private fake DXGI.dll.

The native path renders a BGRA8 FLIP_DISCARD swapchain for a standard HWND using CreateSwapChainForHwnd (not DirectComposition), no layered/no-redirection styles. The ordinary WPF visual is captured while hidden and flattened to a dark opaque rectangle. In this mode opacity fade animations and background transparency/blur are not available; other visual content is retained. Cross-application click-through cannot be guaranteed in this opaque mode; the documented layered-window mechanism would change the tested HDR presentation path. Mouse-interactive mode and x86 builds use the old WPF path. If native graphics fail the app logs the error and falls back to WPF, which may interrupt RTX HDR.

The isolated HWND probe kept RTX HDR in one live test, but past transient successes mean this integrated candidate needs tests over multiple game/app sessions, including restart. Neither CI nor successful DXGI calls guarantee RTX HDR. Presenter/hdr-hwnd-presenter.log records actual native swapchain and present HRESULTs. The app closes the helper at exit.

Do not publish stable until verified. No game-specific modifications, hooks, or driver settings.
