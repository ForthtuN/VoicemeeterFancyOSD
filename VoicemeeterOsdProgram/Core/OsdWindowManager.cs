using AtgDev.Voicemeeter.Types;
using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using VoicemeeterOsdProgram.Core.Types;
using VoicemeeterOsdProgram.Factories;
using VoicemeeterOsdProgram.Interop;
using VoicemeeterOsdProgram.Helpers;
using VoicemeeterOsdProgram.Options;
using VoicemeeterOsdProgram.UiControls.OSD;
using static TopmostApp.Interop.NativeMethods;

namespace VoicemeeterOsdProgram.Core;

public static partial class OsdWindowManager
{
    private const int WaitMsAfterVmStarted = 6000;
    private const int WaitMsAfetVmTypeChange = 11000;
    private const int GpuRecoveryDelayMs = 750;
    private const int GpuRecoveryRetryDelayMs = 1500;
    private const int GpuRecoveryMaxAttempts = 3;

    private static OsdControl m_wpfControl;
    private static OsdWindow m_window;

    private static DispatcherTimer m_displayDurationTimer = new(DispatcherPriority.Normal)
    {
        Interval = TimeSpan.FromMilliseconds(OptionsStorage.Osd.DurationMs)
    };
    private static DispatcherTimer m_WaitForVmStartedTimer = new(DispatcherPriority.Normal);
    private static DispatcherTimer m_WaitForVmTypeTimer = new(DispatcherPriority.Normal);
    private static DispatcherTimer m_gpuRecoveryTimer = new(DispatcherPriority.Background)
    {
        Interval = TimeSpan.FromMilliseconds(GpuRecoveryDelayMs)
    };

    private static bool m_changingOsdContent;
    private static bool m_isVmStarting;
    private static bool m_isVmTypeChanging;
    private static string m_lastSuppressionReason;
    private static long m_lastShowCallTick;
    private static long m_lastHideCallTick;
    private static int m_gpuRecoveryAttempt;
    private static VoicemeeterParameterBase[] m_vmParams = Array.Empty<VoicemeeterParameterBase>();

    public static bool IsMouseEntered { get; private set; }

    static OsdWindowManager()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, _) => Exit();
        Application.Current.Exit += (_, _) => Exit();

        var options = OptionsStorage.Osd;
        OsdControl osd = new();
        m_wpfControl = osd;
        ApplyVisibilityToOsdElements(Visibility.Collapsed);

        var win = new OsdWindow()
        {
            Content = osd,
            Activatable = false,
            TopMost = true,
            IsClickThrough = true,
            ZBandID = GetTopMostZBandID()
        };
        win.CreateWindow();
        m_window = win;

        SetupWaitTimers(options.WaitForVoicemeeterInitialization);
        m_displayDurationTimer.Tick += TimerTick;
        m_WaitForVmStartedTimer.Tick += WaitForVmTimerTick;
        m_WaitForVmTypeTimer.Tick += WaitForVmTypeTimerTick;
        m_gpuRecoveryTimer.Tick += GpuRecoveryTimerTick;
        
        IsInteractable = options.IsInteractable;
        IsEnabled = !OptionsStorage.Other.Paused;
        RuntimeStateTrace.Write($"OSD manager initialized paused={OptionsStorage.Other.Paused} handling={IsEnabled}");
        osd.Scale = options.Scale;

        options.IsInteractableChanged += (_, val) => IsInteractable = val;
        options.ScaleChanged += (_, val) => osd.Scale = val;
        options.DurationMsChanged += (_, val) => DurationMs = val;
        options.WaitForVoicemeeterInitializationChanged += (_, val) => SetupWaitTimers(val);
        OptionsStorage.Other.PausedChanged += (_, val) => IsEnabled = !val;

        osd.CloseBtn.Click += OnCloseButtonClick;
        osd.MouseEnter += OnMouseEnter;
        osd.MouseLeave += OnMouseLeave;
        
        VoicemeeterApiClient.Loaded += OnVoicemeeterLoad;
    }

    public static void Init() { }

    // The configuration file is loaded asynchronously after this manager is constructed.
    // Apply the restart-only setting once that load is complete, before connecting to Voicemeeter.
    internal static void ApplyLoadedRendererOption()
    {
        m_window.UseHdrFriendlyOpaqueRenderer = OptionsStorage.Osd.UseHdrFriendlyOpaqueRenderer;
        RuntimeStateTrace.Write($"OSD renderer startup: hdrOpaqueRequested={m_window.UseHdrFriendlyOpaqueRenderer} interactable={OptionsStorage.Osd.IsInteractable}");
    }


    public static void Show()
    {
        m_lastShowCallTick = Environment.TickCount64;
        bool wasShown = IsShown;
        if (!IsMouseEntered)
        {
            ResetShowTimer();
        }
        IsShown = true;
        if (!wasShown)
        {
            RuntimeStateTrace.Write("OSD Show requested");
        }
        m_window.Show();
    }

    public static void ShowFull()
    {
        ApplyVisibilityToOsdElements(Visibility.Visible);
        Show();
    }

    public static void Hide()
    {
        m_lastHideCallTick = Environment.TickCount64;
        IsShown = false;
        IsMouseEntered = false;
        RuntimeStateTrace.Write("OSD Hide requested");
        m_window.HideAnimated();
    }

    public static void Hide(uint fadeOutDuration)
    {
        m_lastHideCallTick = Environment.TickCount64;
        IsShown = false;
        IsMouseEntered = false;
        RuntimeStateTrace.Write($"OSD Hide requested duration={fadeOutDuration}");
        m_window.HideAnimated(fadeOutDuration);
    }

    internal static void OnGpuDriverEvent(int eventId, string data, bool recoveryCompleted)
    {
        long now = Environment.TickCount64;
        long showAgeMs = m_lastShowCallTick == 0 ? -1 : Math.Max(0, now - m_lastShowCallTick);
        long hideAgeMs = m_lastHideCallTick == 0 ? -1 : Math.Max(0, now - m_lastHideCallTick);
        IntPtr outer = m_window.Handle;
        IntPtr render = m_window.RenderHandle;
        RuntimeStateTrace.Write(
            $"GPU event nvlddmkm id={eventId} recoveryCompleted={recoveryCompleted} " +
            $"osdShown={IsShown} lastShowCallAgeMs={showAgeMs} lastHideCallAgeMs={hideAgeMs} " +
            $"outerValid={IsWindow(outer)} outerVisible={IsWindowVisible(outer)} " +
            $"renderValid={IsWindow(render)} renderVisible={IsWindowVisible(render)} " +
            $"fadeOut={m_window.IsFadeOutRunning} opacity={m_window.Opacity:0.###} " +
            $"renderMode={OptionsStorage.Program.RenderMode} data={data}");
        m_window.InvalidateRenderSource($"nvlddmkm id={eventId}");

        if (!recoveryCompleted)
        {
            return;
        }

        m_gpuRecoveryTimer.Stop();
        m_gpuRecoveryAttempt = 0;
        m_gpuRecoveryTimer.Interval = TimeSpan.FromMilliseconds(GpuRecoveryDelayMs);
        m_gpuRecoveryTimer.Start();
    }

    private static void GpuRecoveryTimerTick(object sender, EventArgs e)
    {
        m_gpuRecoveryTimer.Stop();
        bool wasShown = IsShown;
        IsShown = false;
        IsMouseEntered = false;
        m_displayDurationTimer.Stop();
        m_gpuRecoveryAttempt++;
        RuntimeStateTrace.Write($"OSD GPU recovery refresh attempt={m_gpuRecoveryAttempt} wasShown={wasShown} restoreVisibility=False");
        try
        {
            m_window.RecoverRenderSurfaceAfterGpuReset(false);
            m_gpuRecoveryAttempt = 0;
            m_gpuRecoveryTimer.Interval = TimeSpan.FromMilliseconds(GpuRecoveryDelayMs);
        }
        catch (Exception ex)
        {
            RuntimeStateTrace.Write($"OSD GPU recovery refresh failed attempt={m_gpuRecoveryAttempt}: {ex.GetType().Name}: {ex.Message}");
            m_window.InvalidateRenderSource("GPU recovery retry pending");
            if (m_gpuRecoveryAttempt < GpuRecoveryMaxAttempts)
            {
                m_gpuRecoveryTimer.Interval = TimeSpan.FromMilliseconds(GpuRecoveryRetryDelayMs);
                m_gpuRecoveryTimer.Start();
            }
        }
    }

    public static void Clear()
    {
        foreach (var p in m_vmParams)
        {
            p.IsEnabled = false;
            p.ClearEvents();
        }
        m_vmParams = Array.Empty<VoicemeeterParameterBase>();
        m_wpfControl.MainContent.Children.Clear();
        m_wpfControl.UpdateLayout();
    }

    private static void SetupWaitTimers(bool isWait)
    {
        var waitMsStarted = 0;
        var waitMsTypeChange = 0;
        if (isWait)
        {
            waitMsStarted = WaitMsAfterVmStarted;
            waitMsTypeChange = WaitMsAfetVmTypeChange;
        }
        m_WaitForVmStartedTimer.Interval = TimeSpan.FromMilliseconds(waitMsStarted);
        m_WaitForVmTypeTimer.Interval = TimeSpan.FromMilliseconds(waitMsTypeChange);
    }

    private static void TimerTick(object sender, EventArgs e)
    {
        m_displayDurationTimer.Stop();
        Hide();
    }

    private static void UpdateOsd()
    {
        if (m_changingOsdContent)
        {
            TraceSuppression("changing-content");
            return;
        }
        if (m_isVmTypeChanging)
        {
            TraceSuppression("voicemeeter-type-change");
            return;
        }

        if (m_isVmStarting)
        {
            TraceSuppression("voicemeeter-start-grace");
            UpdateVmParams(false);
            return;
        }

        bool mouseSuppressed = IsMouseEntered;
        bool voicemeeterWindowSuppressed = !mouseSuppressed &&
            OptionsStorage.Osd.DontShowIfVoicemeeterVisible && IsVoicemeeterWindowForeground();
        bool isNotifyChanges = !mouseSuppressed && !voicemeeterWindowSuppressed;
        if (!IsShown)
        {
            ApplyVisibilityToOsdElements(Visibility.Collapsed);
        }
        UpdateVmParams(isNotifyChanges);
        if (!isNotifyChanges)
        {
            TraceSuppression(mouseSuppressed ? "mouse-entered" : "voicemeeter-window-visible");
            return;
        }

        if (UpdateOsdElementsVis())
        {
            TraceSuppression(null);
            Show();
        }
        else
        {
            TraceSuppression("no-visible-osd-change");
        }
    }

    private static void TraceSuppression(string reason)
    {
        if (m_lastSuppressionReason == reason) return;
        m_lastSuppressionReason = reason;
        RuntimeStateTrace.Write(reason is null ? "OSD updates unsuppressed" : $"OSD updates suppressed: {reason}");
    }

    private static void UpdateVmParams(bool isNotifyChanges)
    {
        var len = m_vmParams.Length;
        for (int i = 0; i < len; i++)
        {
            m_vmParams[i].ReadIsNotifyChanges(isNotifyChanges);
        }
    }

    private static void RefillOsd(VoicemeeterType type)
    {
        if (type == VoicemeeterType.None) return;

        m_changingOsdContent = true;
        try
        {
            ApplyVisibilityToOsdElements(Visibility.Collapsed);

            Clear();
            OsdContentFactory.FillOsdWindow(ref m_wpfControl, ref m_vmParams, type);

            ApplyVisibilityToOsdElements(Visibility.Collapsed);
        }
        finally
        {
            m_changingOsdContent = false;
        }
    }

    private static void ResetShowTimer()
    {
        if (DurationMs != 0)
        {
            m_displayDurationTimer.Stop();
            m_displayDurationTimer.Start();
        }
    }

    private static bool IsVoicemeeterWindowForeground()
    {
        const string WindowClass = "VBCABLE0Voicemeeter0MainWindow0";

        IntPtr hWnd = FindWindowEx(IntPtr.Zero, IntPtr.Zero, WindowClass, null);
        var foregroundHandle = GetForegroundWindow();
        if (foregroundHandle == IntPtr.Zero) return false;

        bool isFocused = foregroundHandle == hWnd;
        return isFocused || !WindowObstructedHelper.IsObstructed(hWnd);
    }

    private static void Exit()
    {
        m_displayDurationTimer?.Stop();
        m_WaitForVmStartedTimer?.Stop();
        m_gpuRecoveryTimer?.Stop();
    }
}
