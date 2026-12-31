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
struct Frame { Packet p; int radius=0; uint32_t outline=0; std::vector<unsigned char> data; };
constexpr UINT FrameMessage=WM_APP+1;
static bool selfCheck=false, protocolCheck=false, frameCheck=false;
static FILE* logFile=nullptr;
struct Renderer {
    ComPtr<ID3D11Device> dev;
    ComPtr<ID3D11DeviceContext> ctx;
    ComPtr<IDXGISwapChain1> chain;

    int w=0,h=0;
    int regionW=-1, regionH=-1, regionRadius=-1;
    bool regionActive=false, regionDisabled=false;
    std::vector<size_t> outlinePixels;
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
    // The flip-discard swapchain stays opaque. Restrict its HWND geometry rather
    // than changing alpha/composition. Cache by requested pixel shape; never
    // allocate regions for unchanged frames, and square mode has no region.
    void ClearRegion(HWND hwnd) noexcept {
        outlinePixels.clear();
        if(!regionActive) return;
        if(SetWindowRgn(hwnd,nullptr,IsWindowVisible(hwnd))) {
            regionActive=false;
            if(logFile) {fprintf(logFile,"window region cleared\n");fflush(logFile);}
        } else if(logFile) {
            fprintf(logFile,"window region clear failed; native presenter retained\n");fflush(logFile);
        }
    }
    // Cache the one-pixel, four-connected perimeter of the actual GDI region.
    // The rounded region is convex: each row is one continuous horizontal span.
    void CacheOutlinePixels(HRGN clip, int width, int height) noexcept {
        outlinePixels.clear();
        try {
            std::vector<std::pair<int,int>> rows(height);
            for(int y=0;y<height;++y) {
                int lo=0, hi=width/2;
                while(lo<hi) {
                    int mid=(lo+hi)/2;
                    if(PtInRegion(clip,mid,y)) hi=mid; else lo=mid+1;
                }
                int left=lo;
                lo=width/2; hi=width-1;
                while(lo<hi) {
                    int mid=(lo+hi+1)/2;
                    if(PtInRegion(clip,mid,y)) lo=mid; else hi=mid-1;
                }
                rows[y]={left,lo};
            }
            for(int y=0;y<height;++y) {
                const auto [left,right]=rows[y];
                int innerLeft=left+1, innerRight=right-1;
                if(y==0 || y==height-1) innerLeft=right+1;
                else {
                    innerLeft=(std::max)({innerLeft,rows[y-1].first,rows[y+1].first});
                    innerRight=(std::min)({innerRight,rows[y-1].second,rows[y+1].second});
                }
                for(int x=left;x<=right && x<innerLeft;++x)
                    outlinePixels.push_back((static_cast<size_t>(y)*width+x)*4);
                for(int x=(std::max)(innerLeft,innerRight+1);x<=right;++x)
                    outlinePixels.push_back((static_cast<size_t>(y)*width+x)*4);
            }
        } catch(...) {
            outlinePixels.clear(); // Keep the native renderer if edge caching fails.
        }
    }

    static void FlattenPixel(unsigned char* pixel, uint32_t rgb) {
        unsigned inverse=255u-pixel[3];
        for(unsigned c=0;c<3;++c) {
            unsigned base=(rgb>>(8*c))&255u;
            pixel[c]=static_cast<unsigned char>((std::min)(255u,pixel[c]+(base*inverse+127u)/255u));
        }
        pixel[3]=255;
    }

    void ApplyRegion(HWND hwnd, int width, int height, int radius) noexcept {
        if(regionW==width && regionH==height && regionRadius==radius) return;
        regionW=width; regionH=height; regionRadius=radius;
        if(radius==0 || regionDisabled) {
            ClearRegion(hwnd);
            return;
        }
        // GDI excludes the lower/right coordinates from the rounded region bounds.
        HRGN clip=CreateRoundRectRgn(0,0,width+1,height+1,2*radius,2*radius);
        if(clip) CacheOutlinePixels(clip,width,height);
        if(clip && SetWindowRgn(hwnd,clip,IsWindowVisible(hwnd))) {
            // On success the system owns clip; do not delete it.
            regionActive=true;
            if(logFile) {fprintf(logFile,"window region applied %dx%d radius=%d\n",width,height,radius);fflush(logFile);}
        } else {
            if(clip) DeleteObject(clip); // Ownership did not transfer.
            regionDisabled=true;
            if(logFile) {fprintf(logFile,"window region failed; keeping native rectangular presentation\n");fflush(logFile);}
            ClearRegion(hwnd);
        }
    }

    // Only the hidden runner path verifies the actual window region after each
    // serialized frame; never allocate/query a diagnostic HRGN in normal use.
    void VerifyRegion(HWND hwnd, const Packet& p, int radius) {
        RECT window{};
        if(!GetWindowRect(hwnd,&window) || window.left!=p.x || window.top!=p.y ||
           window.right-window.left!=p.w || window.bottom-window.top!=p.h) {
            if(logFile) {fprintf(logFile,"region self-check window=%ld,%ld..%ld,%ld expected=%d,%d %dx%d\n",
                window.left,window.top,window.right,window.bottom,p.x,p.y,p.w,p.h);fflush(logFile);}
            throw E_FAIL;
        }
        HRGN check=CreateRectRgn(0,0,0,0);
        if(!check) throw E_FAIL;
        int kind=GetWindowRgn(hwnd,check);
        bool valid=false;
        if(radius==0) valid=kind==ERROR && !regionActive;
        else {
            RECT bounds{};
            valid=!regionDisabled && regionActive && kind!=ERROR && GetRgnBox(check,&bounds)!=ERROR &&
                bounds.left==0 && bounds.top==0 && bounds.right==p.w && bounds.bottom==p.h &&
                PtInRegion(check,p.w/2,p.h/2) && PtInRegion(check,0,p.h/2) &&
                PtInRegion(check,p.w-1,p.h/2) && PtInRegion(check,p.w/2,0) &&
                PtInRegion(check,p.w/2,p.h-1);
            if(radius>=3) valid=valid && !PtInRegion(check,0,0) && !PtInRegion(check,p.w-1,0) &&
                !PtInRegion(check,0,p.h-1) && !PtInRegion(check,p.w-1,p.h-1);
        }
        if(!valid && logFile) {
            RECT actual{};
            GetRgnBox(check,&actual);
            fprintf(logFile,"region self-check mismatch kind=%d bounds=%ld,%ld..%ld,%ld expected=%dx%d radius=%d\n",
                kind,actual.left,actual.top,actual.right,actual.bottom,p.w,p.h,radius);fflush(logFile);
        }
        DeleteObject(check);
        if(!valid) throw E_FAIL;
    }

    // Independently check every pixel against the actual OS region in hidden CI.
    void VerifyOutlinePixels(HWND hwnd, const Frame& f, const std::vector<unsigned char>& before) {
        HRGN r=CreateRectRgn(0,0,0,0);
        if(!r) throw E_FAIL;
        bool hasRegion=GetWindowRgn(hwnd,r)!=ERROR;
        bool valid=true;
        for(int y=0;y<f.p.h && valid;++y) for(int x=0;x<f.p.w && valid;++x) {
            bool edge=hasRegion && f.outline && PtInRegion(r,x,y) &&
                (!PtInRegion(r,x-1,y)||!PtInRegion(r,x+1,y)||!PtInRegion(r,x,y-1)||!PtInRegion(r,x,y+1));
            uint32_t underlay=edge?f.outline:0x000F0F14u;
            size_t i=(static_cast<size_t>(y)*f.p.w+x)*4;
            unsigned inverse=255u-before[i+3];
            for(unsigned c=0;c<3;++c) {
                unsigned expected=(std::min)(255u,before[i+c]+(((underlay>>(8*c))&255u)*inverse+127u)/255u);
                if(f.data[i+c]!=expected) valid=false;
            }
            if(f.data[i+3]!=255) valid=false;
        }
        DeleteObject(r);
        if(!valid) {
            if(logFile) {fprintf(logFile,"outline coverage self-check mismatch\n");fflush(logFile);}
            throw E_FAIL;
        }
    }

    void Draw(HWND hwnd,Frame& f) {
        auto p=f.p;
        if(!selfCheck && !frameCheck && !SetWindowPos(hwnd,HWND_TOPMOST,p.x,p.y,p.w,p.h,SWP_NOACTIVATE|SWP_SHOWWINDOW)) throw E_FAIL;
        if(frameCheck && !SetWindowPos(hwnd,nullptr,p.x,p.y,p.w,p.h,SWP_NOACTIVATE|SWP_NOZORDER)) throw E_FAIL;
        if(!dev) Init(hwnd,p.w,p.h);
        if(w!=p.w||h!=p.h) {
            Check(chain->ResizeBuffers(2,p.w,p.h,DXGI_FORMAT_B8G8R8A8_UNORM,0)); w=p.w; h=p.h;
        }
        // Keep swapchain initialization/resizing on the existing path. The
        // region changes only window clipping after those operations succeed.
        ApplyRegion(hwnd,p.w,p.h,f.radius);
        if(frameCheck) VerifyRegion(hwnd,p,f.radius);
        ComPtr<ID3D11Texture2D> back; Check(chain->GetBuffer(0,IID_PPV_ARGS(&back)));
        // The clipped HWND has binary coverage. Fill only missing coverage at
        // its true outer perimeter with the current opaque outline color, not black.
        // Premultiplied stroke/background contributions and interior opacity survive.
        std::vector<unsigned char> original;
        if(frameCheck) original=f.data;
        if(regionActive && f.outline)
            for(size_t i:outlinePixels) FlattenPixel(f.data.data()+i,f.outline);
        for(size_t i=0;i<f.data.size();i+=4) FlattenPixel(f.data.data()+i,0x000F0F14u);
        if(frameCheck) VerifyOutlinePixels(hwnd,f,original);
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
            // Legacy 16-byte packets remain valid (radius zero). The high bits
            // of the formerly width-only field encode the radius in device pixels.
            if(f.p.w<0) {status=3;break;}
            const auto packed=static_cast<uint32_t>(f.p.w);
            const auto shape=packed>>16;
            const bool hasOutline=(shape&0x4000u)!=0;
            f.radius=static_cast<int>(shape&~0x4000u);
            f.outline=0;
            f.p.w=static_cast<int32_t>(packed&0xFFFFu);
            const auto p=f.p;
            if(p.h<0||p.w>4096||p.h>4096||p.w*p.h>4194304||(p.w==0)!=(p.h==0)||
               f.radius>(std::min)(p.w,p.h)/2) {status=3;break;}
            if(hasOutline && (!ReadAll(in,&f.outline,sizeof(f.outline)) ||
                (f.outline!=0 && (f.outline>>24)!=255u))) {status=3;break;}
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
    if(selfCheck) { try {Frame f{{2,2,0,0},0,0,std::vector<unsigned char>(16,0)};renderer.Draw(hwnd,f);return 0;} catch(...) {return 2;} }
    std::thread(Receive,hwnd,GetCurrentThreadId()).detach();
    MSG msg{};int rc;while((rc=GetMessageW(&msg,nullptr,0,0))>0){TranslateMessage(&msg);DispatchMessageW(&msg);}
    // No static teardown racing the input reader; OS closes process resources.
    ExitProcess(rc<0?2:static_cast<UINT>(msg.wParam));
}
