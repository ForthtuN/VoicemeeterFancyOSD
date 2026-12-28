// Read-only HDR A/B experiment. No injection, no fake DXGI.dll.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <shellapi.h>
#include <d3d11.h>
#include <dxgi1_6.h>
#include <dcomp.h>
#include <d2d1_1.h>
#include <dwrite.h>
#include <wrl/client.h>
#include <cmath>
#include <cstdio>
#include <cwchar>
#include <string>
#include <stdexcept>
using Microsoft::WRL::ComPtr;

constexpr UINT Width = 340, Height = 88;
constexpr UINT_PTR PollTimer = 1;
constexpr int ExitHotkey = 1;
HWND window = nullptr;
ComPtr<ID3D11Device> device;
ComPtr<IDXGISwapChain1> chain;
ComPtr<ID2D1Factory1> d2d;
ComPtr<ID2D1Device> d2dDevice;
FILE* logFile=nullptr;
DXGI_FORMAT Format() {return DXGI_FORMAT_B8G8R8A8_UNORM;}
D2D1_ALPHA_MODE Alpha() {return D2D1_ALPHA_MODE_IGNORE;}
D2D1_COLOR_F Color(float r,float g,float b,float a=1.f) {return D2D1::ColorF(r,g,b,a);}
ComPtr<IDWriteFactory> writeFactory;
ComPtr<IDWriteTextFormat> textFormat;
using LoginFn = long (__stdcall*)();
using DirtyFn = long (__stdcall*)();
using GainFn = long (__stdcall*)(char*, float*);
struct Remote {
    HMODULE module = nullptr;
    LoginFn logout = nullptr;
    DirtyFn dirty = nullptr;
    GainFn gain = nullptr;
    bool loggedIn = false;
    ~Remote() {
        if (loggedIn && logout) logout();
        if (module) FreeLibrary(module);
    }
} remote;
std::string parameter = "Bus[0].Gain";
bool staticProbe = false, haveGain = false;
float lastGain = 0;
ULONGLONG hideAt = 0;

void Check(HRESULT hr) {
    if (FAILED(hr)) {
        char message[64];
        sprintf_s(message, "Graphics operation failed (0x%08lX)", static_cast<unsigned long>(hr));
        throw std::runtime_error(message);
    }
}

void InitRenderer() {
    HRESULT hr = D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr,
        D3D11_CREATE_DEVICE_BGRA_SUPPORT, nullptr, 0, D3D11_SDK_VERSION,
        &device, nullptr, nullptr);
    if (FAILED(hr) && staticProbe) hr = D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_WARP, nullptr,
        D3D11_CREATE_DEVICE_BGRA_SUPPORT, nullptr, 0, D3D11_SDK_VERSION,
        &device, nullptr, nullptr);
    Check(hr);
    ComPtr<IDXGIDevice> dxgiDevice;
    Check(device.As(&dxgiDevice));
    ComPtr<IDXGIAdapter> adapter;
    Check(dxgiDevice->GetAdapter(&adapter));
    ComPtr<IDXGIFactory2> factory;
    Check(adapter->GetParent(IID_PPV_ARGS(&factory)));

    DXGI_SWAP_CHAIN_DESC1 desc{};
    desc.Width = Width; desc.Height = Height;
    desc.Format = Format();
    desc.SampleDesc.Count = 1;
    desc.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
    desc.BufferCount = 2;
    desc.Scaling = DXGI_SCALING_STRETCH;
    desc.SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD;
    desc.AlphaMode = DXGI_ALPHA_MODE_IGNORE;
    HRESULT swapHr=factory->CreateSwapChainForHwnd(device.Get(),window,&desc,nullptr,nullptr,&chain);
    if(logFile) {fprintf(logFile,"CreateSwapChainForHwnd BGRA8 FLIP_DISCARD alpha=IGNORE hr=0x%08lX\n",static_cast<unsigned long>(swapHr));fflush(logFile);}
    Check(swapHr);
    Check(factory->MakeWindowAssociation(window,DXGI_MWA_NO_ALT_ENTER));
    ComPtr<IDXGISwapChain3> chain3;
    Check(chain.As(&chain3));
    UINT spaceFlags=0;
    Check(chain3->CheckColorSpaceSupport(DXGI_COLOR_SPACE_RGB_FULL_G22_NONE_P709,&spaceFlags));
    if(logFile) fprintf(logFile,"SDR color space support=0x%x\n",spaceFlags);
    if(spaceFlags & DXGI_SWAP_CHAIN_COLOR_SPACE_SUPPORT_FLAG_PRESENT)
        Check(chain3->SetColorSpace1(DXGI_COLOR_SPACE_RGB_FULL_G22_NONE_P709));
    if(logFile) fflush(logFile);
    Check(D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, d2d.GetAddressOf()));
    Check(d2d->CreateDevice(dxgiDevice.Get(), &d2dDevice));
    Check(DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED, __uuidof(IDWriteFactory),
        reinterpret_cast<IUnknown**>(writeFactory.GetAddressOf())));
    Check(writeFactory->CreateTextFormat(L"Segoe UI", nullptr, DWRITE_FONT_WEIGHT_SEMI_BOLD,
        DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL, 22.0f, L"en-us", &textFormat));
}

void Draw(float gain) {
    // The WPF DLL is deliberately not loaded in this process.
    // Reacquire the current back buffer and release it before presenting.
    ComPtr<IDXGISurface> surface;
    Check(chain->GetBuffer(0, IID_PPV_ARGS(&surface)));
    ComPtr<ID2D1DeviceContext> rt;
    Check(d2dDevice->CreateDeviceContext(D2D1_DEVICE_CONTEXT_OPTIONS_NONE, &rt));
    ComPtr<ID2D1Bitmap1> bitmap;
    auto props = D2D1::BitmapProperties1(D2D1_BITMAP_OPTIONS_TARGET | D2D1_BITMAP_OPTIONS_CANNOT_DRAW,
        D2D1::PixelFormat(Format(),Alpha()),96.f,96.f);
    Check(rt->CreateBitmapFromDxgiSurface(surface.Get(),&props,&bitmap));
    rt->SetTarget(bitmap.Get());
    ComPtr<ID2D1SolidColorBrush> background, text, dim, bar;
    Check(rt->CreateSolidColorBrush(Color(0.06f, 0.06f, 0.08f, 0.90f), &background));
    Check(rt->CreateSolidColorBrush(Color(0.95f, 0.96f, 1.0f), &text));
    Check(rt->CreateSolidColorBrush(Color(0.24f, 0.27f, 0.33f), &dim));
    Check(rt->CreateSolidColorBrush(Color(0.27f, 0.72f, 1.0f), &bar));
    wchar_t label[96];
    swprintf_s(label, L"Voicemeeter  %+.1f dB", gain);
    float progress = (gain + 60.0f) / 72.0f;
    if (progress < 0.f) progress = 0.f;
    if (progress > 1.f) progress = 1.f;
    rt->BeginDraw();
    rt->Clear(Color(.06f,.06f,.08f));
    rt->FillRoundedRectangle(D2D1::RoundedRect(D2D1::RectF(0, 0, Width, Height), 12, 12), background.Get());
    rt->SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);
    rt->DrawText(label, static_cast<UINT32>(wcslen(label)), textFormat.Get(),
        D2D1::RectF(16, 11, Width - 12, 48), text.Get());
    rt->FillRectangle(D2D1::RectF(16, 58, Width - 16, 67), dim.Get());
    rt->FillRectangle(D2D1::RectF(16, 58, 16 + (Width - 32) * progress, 67), bar.Get());
    HRESULT drawHr=rt->EndDraw();
    if(logFile) fprintf(logFile,"draw hr=0x%08lX\n",static_cast<unsigned long>(drawHr));
    Check(drawHr);
    rt->SetTarget(nullptr); bitmap.Reset();
    bar.Reset(); dim.Reset(); text.Reset(); background.Reset(); rt.Reset(); surface.Reset();
    HRESULT presentHr=chain->Present(1,0);
    if(logFile) {fprintf(logFile,"present tick=%llu visible=%d hr=0x%08lX\n",GetTickCount64(),IsWindowVisible(window),static_cast<unsigned long>(presentHr));fflush(logFile);}
    Check(presentHr);
}

void Reveal(float gain) {
    POINT origin{0,0};
    MONITORINFO mi{sizeof(mi)};
    if (!GetMonitorInfoW(MonitorFromPoint(origin, MONITOR_DEFAULTTOPRIMARY), &mi))
        throw std::runtime_error("Monitor query failed");
    if (!SetWindowPos(window, HWND_TOPMOST, mi.rcMonitor.right - Width - 20,
        mi.rcMonitor.top + 20, Width, Height, SWP_NOACTIVATE | SWP_SHOWWINDOW))
        throw std::runtime_error("Show failed");
    Draw(gain);
    hideAt = GetTickCount64() + 2000;
}

void Poll() {
    auto now = GetTickCount64();
    if (remote.loggedIn && remote.dirty() >= 0) {
        float gain;
        if (remote.gain(parameter.data(), &gain) == 0 && std::isfinite(gain)) {
            if (haveGain && std::fabs(gain - lastGain) >= 0.025f) Reveal(gain);
            lastGain = gain;
            haveGain = true;
        }
    }
    if (hideAt && now >= hideAt) {
        ShowWindow(window, SW_HIDE);
        hideAt = 0;
    }
}

LRESULT CALLBACK WndProc(HWND hwnd, UINT msg, WPARAM w, LPARAM l) {
    switch (msg) {
    case WM_ERASEBKGND: return 1;
    case WM_PAINT: { PAINTSTRUCT ps{}; BeginPaint(hwnd,&ps); EndPaint(hwnd,&ps); return 0; }
    case WM_MOUSEACTIVATE: return MA_NOACTIVATE;
    case WM_NCHITTEST: return HTTRANSPARENT;
    case WM_HOTKEY:
        if (w == ExitHotkey) DestroyWindow(hwnd);
        return 0;
    case WM_TIMER:
        if (w == PollTimer) {
            try { Poll(); }
            catch (const std::exception& e) {if(logFile){fprintf(logFile,"runtime error: %s\n",e.what());fflush(logFile);}DestroyWindow(hwnd);}
        }
        return 0;
    case WM_DESTROY:
        KillTimer(hwnd, PollTimer);
        UnregisterHotKey(hwnd, ExitHotkey);
        PostQuitMessage(0);
        return 0;
    }
    return DefWindowProcW(hwnd, msg, w, l);
}

void InitRemote(const wchar_t* dllPath) {
    // The documented default installation path is used only if none is supplied.
    // Require an explicit absolute path, and use the system dependency search path.
    if (wcslen(dllPath) < 3 || dllPath[1] != L':' || dllPath[2] != L'\\')
        throw std::runtime_error("Supply an absolute path to VoicemeeterRemote64.dll");
    remote.module = LoadLibraryExW(dllPath, nullptr,
        LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (!remote.module) throw std::runtime_error("VoicemeeterRemote64.dll not found");
    auto login = reinterpret_cast<LoginFn>(GetProcAddress(remote.module, "VBVMR_Login"));
    remote.logout = reinterpret_cast<LoginFn>(GetProcAddress(remote.module, "VBVMR_Logout"));
    remote.dirty = reinterpret_cast<DirtyFn>(GetProcAddress(remote.module, "VBVMR_IsParametersDirty"));
    remote.gain = reinterpret_cast<GainFn>(GetProcAddress(remote.module, "VBVMR_GetParameterFloat"));
    if (!login || !remote.logout || !remote.dirty || !remote.gain)
        throw std::runtime_error("Required Voicemeeter API not available");
    auto result = login();
    if (result >= 0) remote.loggedIn = true;
    if (result != 0) throw std::runtime_error("Start Voicemeeter before the probe");
}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE, PWSTR, int) {
    // Probe and normal FancyOSD must NOT both show overlays simultaneously.
    int argc = 0;
    LPWSTR* argv = CommandLineToArgvW(GetCommandLineW(), &argc);
    if (!argv) return 1;
    int result = 0;
    try {
        _wfopen_s(&logFile,L"hdr-hwnd-probe.log",L"w");
        staticProbe = argc > 1 && wcscmp(argv[1], L"--self-check") == 0;
        if (!staticProbe) {
            if (argc > 2) {
                parameter.clear();
                for (const wchar_t* p = argv[2]; *p; ++p) {
                    if (*p > 127) throw std::runtime_error("Use an ASCII Voicemeeter gain parameter");
                    parameter.push_back(static_cast<char>(*p));
                }
            }
            InitRemote(argc > 1 ? argv[1] : L"C:\\Program Files (x86)\\VB\\Voicemeeter\\VoicemeeterRemote64.dll");
        }

        WNDCLASSW cls{};
        cls.lpfnWndProc = WndProc; cls.hInstance = instance;
        cls.lpszClassName = L"FancyOsdDCompProbe";
        if (!RegisterClassW(&cls)) throw std::runtime_error("Window class registration failed");
        window = CreateWindowExW(WS_EX_TOPMOST | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW |
            WS_EX_TRANSPARENT, cls.lpszClassName,
            L"Fancy OSD HDR probe", WS_POPUP, 0, 0, Width, Height,
            nullptr, nullptr, instance, nullptr);
        if (!window) throw std::runtime_error("Window creation failed");
        InitRenderer();
        if (staticProbe) {
            // Hidden self-check: graphics init, draw and present; CI cannot verify RTX HDR.
            Draw(-20.f);
            DestroyWindow(window);
        } else {
            if (!RegisterHotKey(window, ExitHotkey, MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, VK_F12))
                throw std::runtime_error("Cannot register probe exit shortcut Ctrl+Shift+F12");
            if (!SetTimer(window, PollTimer, 33, nullptr))
                throw std::runtime_error("Cannot start probe polling");
            Poll();
            MSG message{};
            int rc;
            while ((rc = GetMessageW(&message, nullptr, 0, 0)) > 0) {
                TranslateMessage(&message);
                DispatchMessageW(&message);
            }
            if (rc < 0) result = 1;
        }
    } catch (const std::exception& e) {
        if(logFile) fprintf(logFile,"error: %s\n",e.what());
        if (!staticProbe) MessageBoxA(nullptr, e.what(), "Fancy OSD HDR probe", MB_OK | MB_ICONERROR);
        if (window && IsWindow(window)) DestroyWindow(window);
        result = 1;
    }
    if(logFile) fclose(logFile);
    LocalFree(argv);
    return result;
}
