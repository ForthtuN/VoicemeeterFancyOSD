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
    private DispatcherTimer pipeWatchdog;
    private readonly PresenterWriteDeadline writeDeadline = new();
    private bool nativeStartupInProgress;
    private RenderTargetBitmap snapshot;
    private byte[] frame;
    private byte[] lastSent;
    private Task send = Task.CompletedTask;
    private bool presenting;
    private bool rendererFailed;
    private bool busyBeforeHide;
    private bool resettingPresenter;
    private bool presenterShuttingDown;
    private string lastPresentationMode;

    private void TracePresentationMode(string mode)
    {
        if(lastPresentationMode == mode) return;
        lastPresentationMode = mode;
        RuntimeStateTrace.Write("OSD renderer path="+mode);
    }

    public bool UseHdrFriendlyOpaqueRenderer { get; set; }
    protected bool IsOpaquePresenting => presenting;
    protected virtual int GetNativeCornerRadiusPixels(int width, int height, double scale) => 0;
    protected virtual uint GetNativeOutlineColor() => 0;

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
        if (presenterShuttingDown || resettingPresenter || nativeStartupInProgress) return false;
        if (presenting) return true;
        nativeStartupInProgress = true;
        Process activePresenter = null;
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
            activePresenter = presenter;
            // Process.Start itself can pump a display/shutdown callback before
            // the new Process reference has been assigned.
            if (_isRenderSourceInvalidated || presenterShuttingDown || Visibility != Visibility.Visible)
            {
                ResetPresenter();
                return false;
            }
            if (activePresenter == null || activePresenter.HasExited) throw new IOException("Native presenter exited");
            presenting=true;
            ShowWindow(Handle, (int)ShowWindowCommands.Hide);
            if(!presenting || !ReferenceEquals(presenter, activePresenter)) return false;
            if(hwndSource!=null) ShowWindow(hwndSource.Handle, (int)ShowWindowCommands.Hide);
            if(!presenting || !ReferenceEquals(presenter, activePresenter)) return false;
            lastSent=null; // A hidden or newly started window must be shown even for unchanged content.
            snapshotTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(33),DispatcherPriority.Render,
                (_,_)=>CaptureNativeFrame(),Dispatcher);
            snapshotTimer.Start();
            if(!presenting || !ReferenceEquals(presenter, activePresenter)) return false;
            CaptureNativeFrame(initialCapture: true);
            if(presenting) TracePresentationMode("HDR opaque HWND presenter selected");
            return presenting;
        }
        catch (Exception e)
        {
            if (activePresenter == null || ReferenceEquals(presenter, activePresenter))
                PresenterFailed(e);
            else
                RuntimeStateTrace.Write("Retired presenter startup interrupted: "+e.Message);
            return false;
        }
        finally
        {
            nativeStartupInProgress = false;
            QueueDisplayRestore();
        }
    }

    private void TrackPresenterWrite(Task write, bool queuedBehindPending = false)
    {
        writeDeadline.Track(write, Stopwatch.GetTimestamp(), queuedBehindPending);
        send = write;
        // Independent of the render timer: a pending hide must still be watched after capture stops.
        pipeWatchdog ??= new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Normal,
            (_, _) => CheckPresenterWrite(), Dispatcher);
        if (!pipeWatchdog.IsEnabled) pipeWatchdog.Start();
    }

    private void CheckPresenterWrite()
    {
        var owner = presenter;
        var write = send;
        if (owner == null || !writeDeadline.Owns(write))
        {
            pipeWatchdog?.Stop();
            return;
        }
        Exception failure = null;
        if (write.IsCompleted)
        {
            pipeWatchdog?.Stop();
            writeDeadline.Reset();
            try { write.GetAwaiter().GetResult(); }
            catch (Exception e) { failure = e; }
        }
        else if (writeDeadline.IsExpired(write, Stopwatch.GetTimestamp()))
            failure = new TimeoutException("Native presenter pipe write exceeded the 2 second deadline");
        if (failure == null || !ReferenceEquals(owner, presenter) || !ReferenceEquals(write, send)) return;
        // Only a genuinely visible, active presentation should fall back. A queued hide must never reshow it.
        bool restore = presenting && Visibility == Visibility.Visible;
        PresenterFailed(failure);
        if (restore && !presenterShuttingDown && !_isRenderSourceInvalidated && Visibility == Visibility.Visible && !presenting)
            Show();
    }

    private void CaptureNativeFrame(bool initialCapture = false)
    {
        var activePresenter = presenter;
        if (!presenting || activePresenter == null || !send.IsCompleted) return;
        try
        {
            send.GetAwaiter().GetResult();
            if (activePresenter.HasExited) throw new IOException("Native presenter exited");
            UpdateLayout();
            // Layout and native HWND calls may pump a display-change message.
            if (!presenting || !ReferenceEquals(presenter, activePresenter)) return;
            int w=checked((int)Math.Ceiling(ActualWidth*dpiScale)), h=checked((int)Math.Ceiling(ActualHeight*dpiScale));
            if (w<=0 || h<=0) return; // Layout change may not have run on the first tick.
            if (w>4096 || h>4096 || (long)w*h>4194304) throw new IOException("Overlay exceeds presenter bounds");
            if(snapshot==null || snapshot.PixelWidth!=w || snapshot.PixelHeight!=h || Math.Abs(snapshot.DpiX-96*dpiScale)>.01)
            {
                var newSnapshot=new RenderTargetBitmap(w,h,96*dpiScale,96*dpiScale,PixelFormats.Pbgra32);
                var newFrame=new byte[checked(20+w*h*4)];
                if (!presenting || !ReferenceEquals(presenter, activePresenter)) return;
                snapshot=newSnapshot;
                frame=newFrame;
            }
            var bitmap = snapshot;
            var buffer = frame;
            bitmap.Clear();
            bitmap.Render(this);
            if (!presenting || !ReferenceEquals(presenter, activePresenter)) return;
            bitmap.CopyPixels(buffer,w*4,20);
            // Flag 0x4000 in the radius field announces one extra ARGB word.
            // Legacy headers and the 16-byte hide packet remain valid without it.
            int radius = Math.Clamp(GetNativeCornerRadiusPixels(w, h, dpiScale), 0, Math.Min(w, h) / 2);
            BitConverter.TryWriteBytes(buffer.AsSpan(0,4), w | ((radius | 0x4000) << 16));
            BitConverter.TryWriteBytes(buffer.AsSpan(4,4),h);
            BitConverter.TryWriteBytes(buffer.AsSpan(8,4),(int)Math.Round(ActualLeft));
            BitConverter.TryWriteBytes(buffer.AsSpan(12,4),(int)Math.Round(ActualTop));
            BitConverter.TryWriteBytes(buffer.AsSpan(16,4), radius > 0 ? GetNativeOutlineColor() : 0u);
            if(lastSent!=null && lastSent.AsSpan().SequenceEqual(buffer)) return;
            var pipe=activePresenter.StandardInput.BaseStream;
            if (!presenting || !ReferenceEquals(presenter, activePresenter)) return;
            frame=lastSent!=null && lastSent.Length==buffer.Length ? lastSent : new byte[buffer.Length];
            lastSent=buffer;
            // Keep at most one frame in transit, and never wait for the pipe on the UI thread.
            TrackPresenterWrite(Task.Run(()=>{ pipe.Write(buffer,0,buffer.Length); pipe.Flush(); }));
            busyBeforeHide=false;
        }
        catch(Exception e)
        {
            if (!ReferenceEquals(presenter, activePresenter))
            {
                RuntimeStateTrace.Write("Retired presenter frame interrupted: "+e.Message);
                return;
            }
            PresenterFailed(e);
            if (!initialCapture && Visibility==Visibility.Visible) Show();
        }
    }

    private void EndPresenting()
    {
        if(!presenting) return;
        presenting=false;
        var activePresenter = presenter;
        snapshotTimer?.Stop();
        if(activePresenter==null || !ReferenceEquals(presenter, activePresenter) || busyBeforeHide) return;
        try
        {
            var pipe=activePresenter.StandardInput.BaseStream;
            if (!ReferenceEquals(presenter, activePresenter)) return;
            busyBeforeHide=true;
            var previous = send;
            bool behindPending = !previous.IsCompleted;
            TrackPresenterWrite(previous.ContinueWith(completed=>{
                completed.GetAwaiter().GetResult();
                pipe.Write(new byte[16],0,16); pipe.Flush();
            },TaskScheduler.Default), queuedBehindPending: behindPending);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            if (ReferenceEquals(presenter, activePresenter)) PresenterFailed(e);
            else RuntimeStateTrace.Write("Retired presenter hide interrupted: "+e.Message);
        }
    }

    private void ResetPresenter()
    {
        if (resettingPresenter) return;
        resettingPresenter = true;
        // Transfer ownership before stopping timers or calling Process APIs,
        // which may reenter the WPF dispatcher through native window messages.
        var retiredPresenter = presenter;
        var retiredSend = send;
        presenter = null;
        send = Task.CompletedTask;
        writeDeadline.Reset();
        presenting = false;
        snapshot = null;
        frame = null;
        lastSent = null;
        busyBeforeHide = false;
        rendererFailed = false;
        try
        {
            snapshotTimer?.Stop();
            pipeWatchdog?.Stop();
            if (retiredPresenter != null)
            {
                try
                {
                    if (!retiredPresenter.HasExited) retiredPresenter.Kill();
                }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    RuntimeStateTrace.Write("Retired presenter stop: "+e.Message);
                }
                finally
                {
                    try { retiredPresenter.Dispose(); }
                    catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
                    {
                        RuntimeStateTrace.Write("Retired presenter disposal: "+e.Message);
                    }
                }
            }
        }
        finally
        {
            // An in-flight pipe write can fault when its child process closes.
            // Observe and diagnose that task; never wait for the pipe on the UI.
            if (!retiredSend.IsCompletedSuccessfully)
                _ = retiredSend.ContinueWith(
                    failed => RuntimeStateTrace.Write("Retired presenter pipe: "+failed.Exception.GetBaseException().Message),
                    System.Threading.CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            resettingPresenter = false;
            QueueDisplayRestore();
        }
    }

    private void PresenterFailed(Exception e)
    {
        RuntimeStateTrace.Write("Native presentation unavailable; falling back to WPF: "+e.Message);
        ResetPresenter(); rendererFailed=true;
        TracePresentationMode("WPF (native renderer failed)");
    }
}
