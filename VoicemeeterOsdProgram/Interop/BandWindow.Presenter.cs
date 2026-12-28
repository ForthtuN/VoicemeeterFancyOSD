using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading.Tasks;
using VoicemeeterOsdProgram.Helpers;
using static TopmostApp.Interop.NativeMethods;

namespace TopmostApp.Interop;

public partial class BandWindow
{
    // Hidden WPF still supplies the ordinary templates, layout, data bindings and animations.
    // Only the child process owns the visible window. It runs in a directory without DXGI.dll.
    private Process presenter;
    private DispatcherTimer snapshotTimer;
    private RenderTargetBitmap snapshot;
    private byte[] frame;
    private byte[] lastSent;
    private Task send = Task.CompletedTask;
    private bool presenting;
    private bool rendererFailed;
    private bool busyBeforeHide;
    private string lastPresentationMode;

    private void TracePresentationMode(string mode)
    {
        if(lastPresentationMode == mode) return;
        lastPresentationMode = mode;
        RuntimeStateTrace.Write("OSD renderer path="+mode);
    }

    public bool UseHdrFriendlyOpaqueRenderer { get; set; }
    protected bool IsOpaquePresenting => presenting;

    private bool BeginPresenting()
    {
        if (!Environment.Is64BitProcess || !UseHdrFriendlyOpaqueRenderer || !IsClickThrough || rendererFailed ||
            Environment.GetEnvironmentVariable("FANCYOSD_WPF_RENDERER") == "1" ||
            Environment.GetEnvironmentVariable("FANCYOSD_OPAQUE_PROBE") == "1")
        {
            TracePresentationMode(!Environment.Is64BitProcess && UseHdrFriendlyOpaqueRenderer ? "WPF (HDR mode unavailable in x86)" :
                UseHdrFriendlyOpaqueRenderer ? "WPF (HDR mode inactive)" : "WPF (normal)");
            return false;
        }
        if (presenting) return true;
        try
        {
            if (presenter == null)
            {
                string dir = Path.Combine(AppContext.BaseDirectory, "Presenter");
                string exe = Path.Combine(dir, "FancyOsdPresenter.exe");
                if (!File.Exists(exe)) throw new IOException("HDR presenter binary missing");
                presenter = Process.Start(new ProcessStartInfo(exe) {
                    UseShellExecute=false, CreateNoWindow=true, RedirectStandardInput=true, WorkingDirectory=dir
                });
            }
            if (presenter == null || presenter.HasExited) throw new IOException("Native presenter exited");
            presenting=true;
            ShowWindow(Handle, (int)ShowWindowCommands.Hide);
            if(hwndSource!=null) ShowWindow(hwndSource.Handle, (int)ShowWindowCommands.Hide);
            lastSent=null; // A hidden or newly started window must be shown even for unchanged content.
            snapshotTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(33),DispatcherPriority.Render,
                (_,_)=>CaptureNativeFrame(),Dispatcher);
            snapshotTimer.Start();
            CaptureNativeFrame(initialCapture: true);
            if(presenting) TracePresentationMode("HDR opaque HWND presenter selected");
            return presenting;
        }
        catch (Exception e) { PresenterFailed(e); return false; }
    }

    private void CaptureNativeFrame(bool initialCapture = false)
    {
        if (!presenting || !send.IsCompleted) return;
        try
        {
            send.GetAwaiter().GetResult();
            if (presenter.HasExited) throw new IOException("Native presenter exited");
            UpdateLayout();
            int w=checked((int)Math.Ceiling(ActualWidth*dpiScale)), h=checked((int)Math.Ceiling(ActualHeight*dpiScale));
            if (w<=0 || h<=0) return; // Layout change may not have run on the first tick.
            if (w>4096 || h>4096 || (long)w*h>4194304) throw new IOException("Overlay exceeds presenter bounds");
            if(snapshot==null || snapshot.PixelWidth!=w || snapshot.PixelHeight!=h || Math.Abs(snapshot.DpiX-96*dpiScale)>.01)
            {
                snapshot=new RenderTargetBitmap(w,h,96*dpiScale,96*dpiScale,PixelFormats.Pbgra32);
                frame=new byte[checked(16+w*h*4)];
            }
            snapshot.Clear();
            snapshot.Render(this);
            snapshot.CopyPixels(frame,w*4,16);
            BitConverter.TryWriteBytes(frame.AsSpan(0,4),w);
            BitConverter.TryWriteBytes(frame.AsSpan(4,4),h);
            BitConverter.TryWriteBytes(frame.AsSpan(8,4),(int)Math.Round(ActualLeft));
            BitConverter.TryWriteBytes(frame.AsSpan(12,4),(int)Math.Round(ActualTop));
            if(lastSent!=null && lastSent.AsSpan().SequenceEqual(frame)) return;
            var buffer=frame; var pipe=presenter.StandardInput.BaseStream;
            frame=lastSent!=null && lastSent.Length==buffer.Length ? lastSent : new byte[buffer.Length];
            lastSent=buffer;
            // Keep at most one frame in transit, and never wait for the pipe on the UI thread.
            send=Task.Run(()=>{ pipe.Write(buffer,0,buffer.Length); pipe.Flush(); });
            busyBeforeHide=false;
        }
        catch(Exception e)
        {
            PresenterFailed(e);
            if (!initialCapture && Visibility==Visibility.Visible) Show();
        }
    }

    private void EndPresenting()
    {
        if(!presenting) return;
        presenting=false;
        snapshotTimer?.Stop();
        if(presenter==null || busyBeforeHide) return;
        busyBeforeHide=true;
        var pipe=presenter.StandardInput.BaseStream;
        send=send.ContinueWith(previous=>{
            previous.GetAwaiter().GetResult();
            pipe.Write(new byte[16],0,16); pipe.Flush();
        },TaskScheduler.Default);
    }

    private void ResetPresenter()
    {
        presenting=false; snapshotTimer?.Stop(); snapshot=null; frame=null; lastSent=null;
        if(presenter!=null)
        {
            try { if(!presenter.HasExited) presenter.Kill(); } catch(System.ComponentModel.Win32Exception) {} catch(InvalidOperationException) {}
            presenter.Dispose(); presenter=null;
        }
        send=Task.CompletedTask; busyBeforeHide=false; rendererFailed=false;
    }

    private void PresenterFailed(Exception e)
    {
        RuntimeStateTrace.Write("Native presentation unavailable; falling back to WPF: "+e.Message);
        ResetPresenter(); rendererFailed=true;
        TracePresentationMode("WPF (native renderer failed)");
    }
}
