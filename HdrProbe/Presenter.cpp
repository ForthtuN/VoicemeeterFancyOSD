// Standalone presenter: never loads the host's private DXGI bridge.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <d3d11.h>
#include <dxgi1_4.h>
#include <cstdio>
#include <algorithm>
#include <wrl/client.h>
#include <vector>
#include <thread>
#include <mutex>
#include <utility>
#include <cstdlib>
#include <cstdint>
using Microsoft::WRL::ComPtr;
struct Packet { int32_t w,h,x,y; };
static_assert(sizeof(Packet)==16);
struct Frame { Packet p; std::vector<unsigned char> data; };
constexpr UINT FrameMessage=WM_APP+1;
static bool selfCheck=false, protocolCheck=false, frameCheck=false;
static FILE* logFile=nullptr;
struct Renderer {
    ComPtr<ID3D11Device> dev;
    ComPtr<ID3D11DeviceContext> ctx;
    ComPtr<IDXGISwapChain1> chain;

    int w=0,h=0;
    static void Check(HRESULT hr) { if(FAILED(hr)) throw hr; }
    void Init(HWND hwnd,int width,int height) {
        HRESULT hr=D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,D3D11_CREATE_DEVICE_BGRA_SUPPORT,nullptr,0,D3D11_SDK_VERSION,&dev,nullptr,&ctx);
        if(FAILED(hr)&&(selfCheck||frameCheck)) hr=D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_WARP,nullptr,D3D11_CREATE_DEVICE_BGRA_SUPPORT,nullptr,0,D3D11_SDK_VERSION,&dev,nullptr,&ctx);
        Check(hr);
        ComPtr<IDXGIDevice> dx; Check(dev.As(&dx));
        ComPtr<IDXGIAdapter> adapter; Check(dx->GetAdapter(&adapter));
        ComPtr<IDXGIFactory2> factory; Check(adapter->GetParent(IID_PPV_ARGS(&factory)));
        DXGI_SWAP_CHAIN_DESC1 d{};
        d.Width=width; d.Height=height; d.Format=DXGI_FORMAT_B8G8R8A8_UNORM;
        d.SampleDesc.Count=1; d.BufferUsage=DXGI_USAGE_RENDER_TARGET_OUTPUT;
        d.BufferCount=2; d.Scaling=DXGI_SCALING_STRETCH;
        d.SwapEffect=DXGI_SWAP_EFFECT_FLIP_DISCARD; d.AlphaMode=DXGI_ALPHA_MODE_IGNORE;
        HRESULT hrSwap=factory->CreateSwapChainForHwnd(dev.Get(),hwnd,&d,nullptr,nullptr,&chain);
        if(logFile) {fprintf(logFile,"CreateSwapChainForHwnd BGRA8 FLIP_DISCARD alpha=IGNORE hr=0x%08lX\n",static_cast<unsigned long>(hrSwap));fflush(logFile);}
        Check(hrSwap);
        Check(factory->MakeWindowAssociation(hwnd,DXGI_MWA_NO_ALT_ENTER));
        ComPtr<IDXGISwapChain3> chain3;Check(chain.As(&chain3));
        UINT flags=0;Check(chain3->CheckColorSpaceSupport(DXGI_COLOR_SPACE_RGB_FULL_G22_NONE_P709,&flags));
        if(flags & DXGI_SWAP_CHAIN_COLOR_SPACE_SUPPORT_FLAG_PRESENT)
            Check(chain3->SetColorSpace1(DXGI_COLOR_SPACE_RGB_FULL_G22_NONE_P709));
        w=width; h=height;
    }
    void Draw(HWND hwnd,Frame& f) {
        auto p=f.p;
        if(!selfCheck && !frameCheck && !SetWindowPos(hwnd,HWND_TOPMOST,p.x,p.y,p.w,p.h,SWP_NOACTIVATE|SWP_SHOWWINDOW)) throw E_FAIL;
        if(!dev) Init(hwnd,p.w,p.h);
        if(w!=p.w||h!=p.h) {
            Check(chain->ResizeBuffers(2,p.w,p.h,DXGI_FORMAT_B8G8R8A8_UNORM,0)); w=p.w; h=p.h;
        }
        ComPtr<ID3D11Texture2D> back; Check(chain->GetBuffer(0,IID_PPV_ARGS(&back)));
        // WPF sends premultiplied BGRA. Blend against the same opaque dark base as the live probe.
        for(size_t i=0;i<f.data.size();i+=4) {
            unsigned inverse=255u-f.data[i+3];
            f.data[i]=static_cast<unsigned char>((std::min)(255u,f.data[i]+(20u*inverse+127u)/255u));
            f.data[i+1]=static_cast<unsigned char>((std::min)(255u,f.data[i+1]+(15u*inverse+127u)/255u));
            f.data[i+2]=static_cast<unsigned char>((std::min)(255u,f.data[i+2]+(15u*inverse+127u)/255u));
            f.data[i+3]=255;
        }
        ctx->UpdateSubresource(back.Get(),0,nullptr,f.data.data(),p.w*4,0); back.Reset();
        HRESULT presentHr=chain->Present(1,0);
        if(logFile && ftell(logFile)<524288) {fprintf(logFile,"present tick=%llu visible=%d hr=0x%08lX\n",GetTickCount64(),IsWindowVisible(hwnd),static_cast<unsigned long>(presentHr));fflush(logFile);}
        Check(presentHr);
    }
};
static Renderer renderer;
static std::mutex frameMutex;
static Frame pending;
static bool frameReady=false;
static LRESULT CALLBACK Proc(HWND hwnd,UINT m,WPARAM wp,LPARAM lp) {
    if(m==WM_ERASEBKGND) return 1;
    if(m==WM_PAINT) {PAINTSTRUCT ps{};BeginPaint(hwnd,&ps);EndPaint(hwnd,&ps);return 0;}
    if(m==WM_MOUSEACTIVATE) return MA_NOACTIVATE;
    if(m==WM_NCHITTEST) return HTTRANSPARENT;
    if(m==FrameMessage) {
        std::lock_guard<std::mutex> guard(frameMutex);
        if (!frameReady) return 0;
        frameReady=false;
        auto& f=pending;
        if(protocolCheck) return 1;
        if(f.p.w==0) {ShowWindow(hwnd,SW_HIDE); return 1;}
        try {renderer.Draw(hwnd,f);return 1;} catch(HRESULT hr) {if(logFile){fprintf(logFile,"render failure=0x%08lX\n",static_cast<unsigned long>(hr));fflush(logFile);}PostQuitMessage(2);return 0;} catch(...) {PostQuitMessage(2);return 0;}
    }
    return DefWindowProcW(hwnd,m,wp,lp);
}
static bool ReadAll(HANDLE in,void* dest,DWORD n,DWORD* total=nullptr) {
    auto p=static_cast<unsigned char*>(dest);
    if(total) *total=0;
    while(n) {DWORD got=0;if(!ReadFile(in,p,n,&got,nullptr)||!got) return false;p+=got;n-=got;if(total)*total+=got;} return true;
}
static void Receive(HWND hwnd,DWORD ui) noexcept {
    unsigned status=0;
    try {
        Frame f{}; auto in=GetStdHandle(STD_INPUT_HANDLE);
        DWORD headerBytes=0;
        while(true) {
            if(!ReadAll(in,&f.p,sizeof(f.p),&headerBytes)) {if(headerBytes!=0)status=3;break;}
            const auto p=f.p;
            if(p.w<0||p.h<0||p.w>4096||p.h>4096||p.w*p.h>4194304||(p.w==0)!=(p.h==0)) {status=3;break;}
            f.data.resize(static_cast<size_t>(p.w)*p.h*4);
            if(!ReadAll(in,f.data.data(),static_cast<DWORD>(f.data.size()))) {status=3;break;}
            {
                std::lock_guard<std::mutex> guard(frameMutex);
                std::swap(pending,f); frameReady=true;
            }
            if(!SendMessageW(hwnd,FrameMessage,0,0)) {status=2;break;}
        }
    } catch(...) {status=3;}
    PostThreadMessageW(ui,WM_QUIT,status,0);
}
int WINAPI wWinMain(HINSTANCE instance,HINSTANCE,PWSTR args,int) {
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    selfCheck=wcscmp(args,L"--self-check")==0;
    protocolCheck=wcscmp(args,L"--protocol-check")==0;
    frameCheck=wcscmp(args,L"--frame-check")==0;
    _wfopen_s(&logFile,L"hdr-hwnd-presenter.log",L"w");
    WNDCLASSW cls{};cls.lpfnWndProc=Proc;cls.hInstance=instance;cls.lpszClassName=L"FancyOsdNativePresenter";
    if(!RegisterClassW(&cls)) return 1;
    auto hwnd=CreateWindowExW(WS_EX_TOPMOST|WS_EX_NOACTIVATE|WS_EX_TOOLWINDOW|WS_EX_TRANSPARENT,cls.lpszClassName,L"FancyOSD",WS_POPUP,0,0,2,2,nullptr,nullptr,instance,nullptr);
    if(!hwnd) return 1;
    if(selfCheck) { try {Frame f{{2,2,0,0},std::vector<unsigned char>(16,0)};renderer.Draw(hwnd,f);return 0;} catch(...) {return 2;} }
    std::thread(Receive,hwnd,GetCurrentThreadId()).detach();
    MSG msg{};int rc;while((rc=GetMessageW(&msg,nullptr,0,0))>0){TranslateMessage(&msg);DispatchMessageW(&msg);}
    // No static teardown racing the input reader; OS closes process resources.
    ExitProcess(rc<0?2:static_cast<UINT>(msg.wParam));
}
