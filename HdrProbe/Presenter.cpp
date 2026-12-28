// Standalone presenter: never loads the host's private DXGI bridge.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <d3d11.h>
#include <dxgi1_2.h>
#include <dcomp.h>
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
static bool selfCheck=false, protocolCheck=false;
struct Renderer {
    ComPtr<ID3D11Device> dev;
    ComPtr<ID3D11DeviceContext> ctx;
    ComPtr<IDXGISwapChain1> chain;
    ComPtr<IDCompositionDevice> comp;
    ComPtr<IDCompositionTarget> target;
    ComPtr<IDCompositionVisual> visual;
    int w=0,h=0;
    static void Check(HRESULT hr) { if(FAILED(hr)) throw hr; }
    void Init(HWND hwnd,int width,int height) {
        HRESULT hr=D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,D3D11_CREATE_DEVICE_BGRA_SUPPORT,nullptr,0,D3D11_SDK_VERSION,&dev,nullptr,&ctx);
        if(FAILED(hr)&&selfCheck) hr=D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_WARP,nullptr,D3D11_CREATE_DEVICE_BGRA_SUPPORT,nullptr,0,D3D11_SDK_VERSION,&dev,nullptr,&ctx);
        Check(hr);
        ComPtr<IDXGIDevice> dx; Check(dev.As(&dx));
        ComPtr<IDXGIAdapter> adapter; Check(dx->GetAdapter(&adapter));
        ComPtr<IDXGIFactory2> factory; Check(adapter->GetParent(IID_PPV_ARGS(&factory)));
        DXGI_SWAP_CHAIN_DESC1 d{};
        d.Width=width; d.Height=height; d.Format=DXGI_FORMAT_B8G8R8A8_UNORM;
        d.SampleDesc.Count=1; d.BufferUsage=DXGI_USAGE_RENDER_TARGET_OUTPUT;
        d.BufferCount=2; d.Scaling=DXGI_SCALING_STRETCH;
        d.SwapEffect=DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL; d.AlphaMode=DXGI_ALPHA_MODE_PREMULTIPLIED;
        Check(factory->CreateSwapChainForComposition(dev.Get(),&d,nullptr,&chain));
        Check(DCompositionCreateDevice(dx.Get(),IID_PPV_ARGS(&comp)));
        Check(comp->CreateTargetForHwnd(hwnd,TRUE,&target)); Check(comp->CreateVisual(&visual));
        Check(visual->SetContent(chain.Get())); Check(target->SetRoot(visual.Get())); Check(comp->Commit());
        w=width; h=height;
    }
    void Draw(HWND hwnd,const Frame& f) {
        auto p=f.p;
        if(!dev) Init(hwnd,p.w,p.h);
        if(w!=p.w||h!=p.h) {
            Check(chain->ResizeBuffers(2,p.w,p.h,DXGI_FORMAT_B8G8R8A8_UNORM,0)); w=p.w; h=p.h;
        }
        ComPtr<ID3D11Texture2D> back; Check(chain->GetBuffer(0,IID_PPV_ARGS(&back)));
        ctx->UpdateSubresource(back.Get(),0,nullptr,f.data.data(),p.w*4,0); back.Reset();
        Check(chain->Present(1,0));
        if(!selfCheck && !SetWindowPos(hwnd,HWND_TOPMOST,p.x,p.y,w,h,SWP_NOACTIVATE|SWP_SHOWWINDOW)) throw E_FAIL;
    }
};
static Renderer renderer;
static std::mutex frameMutex;
static Frame pending;
static bool frameReady=false;
static LRESULT CALLBACK Proc(HWND hwnd,UINT m,WPARAM wp,LPARAM lp) {
    if(m==WM_MOUSEACTIVATE) return MA_NOACTIVATE;
    if(m==WM_NCHITTEST) return HTTRANSPARENT;
    if(m==FrameMessage) {
        std::lock_guard<std::mutex> guard(frameMutex);
        if (!frameReady) return 0;
        frameReady=false;
        auto& f=pending;
        if(protocolCheck) return 1;
        if(f.p.w==0) {ShowWindow(hwnd,SW_HIDE); return 1;}
        try {renderer.Draw(hwnd,f);return 1;} catch(...) {PostQuitMessage(2);return 0;}
    }
    return DefWindowProcW(hwnd,m,wp,lp);
}
static bool ReadAll(HANDLE in,void* dest,DWORD n) {
    auto p=static_cast<unsigned char*>(dest);
    while(n) {DWORD got=0;if(!ReadFile(in,p,n,&got,nullptr)||!got) return false;p+=got;n-=got;} return true;
}
static void Receive(HWND hwnd,DWORD ui) noexcept {
    unsigned status=0;
    try {
        Frame f{}; auto in=GetStdHandle(STD_INPUT_HANDLE);
        while(ReadAll(in,&f.p,sizeof(f.p))) {
            const auto p=f.p;
            if(p.w<0||p.h<0||p.w>4096||p.h>4096||p.w*p.h>4194304||(p.w==0)!=(p.h==0)) {status=3;break;}
            f.data.resize(static_cast<size_t>(p.w)*p.h*4);
            if(!ReadAll(in,f.data.data(),static_cast<DWORD>(f.data.size()))) {status=3;break;}
            {
                std::lock_guard<std::mutex> guard(frameMutex);
                std::swap(pending,f); frameReady=true;
            }
            if(!SendMessageW(hwnd,FrameMessage,0,0)) break;
        }
    } catch(...) {status=3;}
    PostThreadMessageW(ui,WM_QUIT,status,0);
}
int WINAPI wWinMain(HINSTANCE instance,HINSTANCE,PWSTR args,int) {
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    selfCheck=wcscmp(args,L"--self-check")==0;
    protocolCheck=wcscmp(args,L"--protocol-check")==0;
    WNDCLASSW cls{};cls.lpfnWndProc=Proc;cls.hInstance=instance;cls.lpszClassName=L"FancyOsdNativePresenter";
    if(!RegisterClassW(&cls)) return 1;
    auto hwnd=CreateWindowExW(WS_EX_TOPMOST|WS_EX_NOACTIVATE|WS_EX_TOOLWINDOW|WS_EX_TRANSPARENT|WS_EX_NOREDIRECTIONBITMAP,cls.lpszClassName,L"FancyOSD",WS_POPUP,0,0,0,0,nullptr,nullptr,instance,nullptr);
    if(!hwnd) return 1;
    if(selfCheck) { try {Frame f{{2,2,0,0},std::vector<unsigned char>(16,0)};renderer.Draw(hwnd,f);return 0;} catch(...) {return 2;} }
    std::thread(Receive,hwnd,GetCurrentThreadId()).detach();
    MSG msg{};int rc;while((rc=GetMessageW(&msg,nullptr,0,0))>0){TranslateMessage(&msg);DispatchMessageW(&msg);}
    // No static teardown racing the input reader; OS closes process resources.
    ExitProcess(rc<0?2:static_cast<UINT>(msg.wParam));
}
