using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using VoicemeeterOsdProgram.Helpers;
using static TopmostApp.Interop.NativeMethods;

namespace TopmostApp.Interop;

public enum ZBandID : int
{
    Default = 0x0,
    Desktop = 0x1,
    UIAccess = 0x2,
    ImmersiveIHM = 0x3,
    ImmersiveNotification = 0x4,
    ImmersiveAppChrome = 0x5,
    ImmersiveMogo = 0x6,
    ImmersiveEdgy = 0x7,
    ImmersiveInActiveMOBODY = 0x8,
    ImmersiveInActiveDock = 0x9,
    ImmersiveActiveMOBODY = 0xA,
    ImmersiveActiveDock = 0xB,
    ImmersiveBackground = 0xC,
    ImmersiveSearch = 0xD,
    GenuineWindows = 0xE,
    ImmersiveRestricted = 0xF,
    SystemTools = 0x10,
    Lock = 0x11,
    AboveLockUX = 0x12,
};

public delegate IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

public partial class BandWindow : ContentControl, IWndProcObject
{

    private readonly WndProc delegWndProc;

    private HwndSource hwndSource;
    private double dpiScale = 1.0;
    private WndProcHookManager hookManager;
    private bool _isSizeChanging;
    private bool _isVisibilityChanging;
    private bool _isRenderSourceInvalidated;
    private string _renderSourceInvalidationReason;

    #region Properties

    protected double DpiScale => dpiScale;

    protected HwndSource HwndSource => hwndSource;

    #region Activatable

    public static readonly DependencyProperty ActivatableProperty =
        DependencyProperty.Register(
            nameof(Activatable),
            typeof(bool),
            typeof(BandWindow),
            new PropertyMetadata(false, OnActivatablePropertyChanged));

    public bool Activatable
    {
        get => (bool)GetValue(ActivatableProperty);
        set => SetValue(ActivatableProperty, value);
    }

    private static void OnActivatablePropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is BandWindow bandWindow)
        {
            if (bandWindow.HasSourceCreated && !bandWindow.presenterShuttingDown && IsWindow(bandWindow.Handle))
            {
                if ((bool)e.NewValue)
                {
                    ApplyWindowStyles(bandWindow.Handle, wsEXToRemove: ExtendedWindowStyles.WS_EX_NOACTIVATE);
                }
                else
                {
                    ApplyWindowStyles(bandWindow.Handle, wsEXToAdd: ExtendedWindowStyles.WS_EX_NOACTIVATE);
                }
            }
        }
    }

    #endregion

    #region ActualLeft

    private static readonly DependencyPropertyKey ActualLeftPropertyKey =
        DependencyProperty.RegisterReadOnly(
            nameof(ActualLeft),
            typeof(double),
            typeof(BandWindow),
            new PropertyMetadata(0.0));

    public static readonly DependencyProperty ActualLeftProperty = ActualLeftPropertyKey.DependencyProperty;

    public double ActualLeft
    {
        get => (double)GetValue(ActualLeftProperty);
        private set => SetValue(ActualLeftPropertyKey, value);
    }

    #endregion

    private static readonly DependencyPropertyKey ActualTopPropertyKey =
        DependencyProperty.RegisterReadOnly(
            nameof(ActualTop),
            typeof(double),
            typeof(BandWindow),
            new PropertyMetadata(0.0));

    public static readonly DependencyProperty ActualTopProperty = ActualTopPropertyKey.DependencyProperty;
    public double ActualTop
    {
        get => (double)GetValue(ActualTopProperty);
        private set => SetValue(ActualTopPropertyKey, value);
    }

    private static readonly DependencyPropertyKey HandlePropertyKey =
        DependencyProperty.RegisterReadOnly(
            nameof(Handle),
            typeof(IntPtr),
            typeof(BandWindow),
            new PropertyMetadata(IntPtr.Zero));

    public static readonly DependencyProperty HandleProperty = HandlePropertyKey.DependencyProperty;
    public IntPtr Handle
    {
        get => (IntPtr)GetValue(HandleProperty);
        private set => SetValue(HandlePropertyKey, value);
    }

    #endregion

    #region IsActive

    private static readonly DependencyPropertyKey IsActivePropertyKey =
        DependencyProperty.RegisterReadOnly(
            nameof(IsActive),
            typeof(bool),
            typeof(BandWindow),
            new PropertyMetadata(false));

    public static readonly DependencyProperty IsActiveProperty = IsActivePropertyKey.DependencyProperty;

    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        private set => SetValue(IsActivePropertyKey, value);
    }

    #endregion

    #region IsDragMoving

    private static readonly DependencyPropertyKey IsDragMovingPropertyKey =
        DependencyProperty.RegisterReadOnly(
            nameof(IsDragMoving),
            typeof(bool),
            typeof(BandWindow),
            new PropertyMetadata(false));

    public static readonly DependencyProperty IsDragMovingProperty = IsDragMovingPropertyKey.DependencyProperty;

    public bool IsDragMoving
    {
        get => (bool)GetValue(IsDragMovingProperty);
        private set => SetValue(IsDragMovingPropertyKey, value);
    }

    #endregion

    #region HasSourceCreated

    private static readonly DependencyPropertyKey HasSourceCreatedPropertyKey =
        DependencyProperty.RegisterReadOnly(
            nameof(HasSourceCreated),
            typeof(bool),
            typeof(BandWindow),
            new PropertyMetadata(false));

    public static readonly DependencyProperty HasSourceCreatedProperty = HasSourceCreatedPropertyKey.DependencyProperty;

    public bool HasSourceCreated
    {
        get => (bool)GetValue(HasSourceCreatedProperty);
        private set => SetValue(HasSourceCreatedPropertyKey, value);
    }

    #endregion

    #region TopMost

    public static readonly DependencyProperty TopMostProperty =
        DependencyProperty.Register(
            nameof(TopMost),
            typeof(bool),
            typeof(BandWindow),
            new PropertyMetadata(true, OnTopMostPropertyChanged));

    public bool TopMost
    {
        get => (bool)GetValue(TopMostProperty);
        set => SetValue(TopMostProperty, value);
    }

    private static void OnTopMostPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is BandWindow bandWindow)
        {
            if (bandWindow.HasSourceCreated && !bandWindow.presenterShuttingDown && IsWindow(bandWindow.Handle))
            {
                if ((bool)e.NewValue)
                {
                    ApplyWindowStyles(bandWindow.Handle, wsEXToAdd: ExtendedWindowStyles.WS_EX_TOPMOST);
                    if (!bandWindow.presenting && bandWindow.Visibility == Visibility.Visible)
                        ShowWindow(bandWindow.Handle, (int)ShowWindowCommands.ShowNoActivate);
                }
                else
                {
                    ApplyWindowStyles(bandWindow.Handle, wsEXToRemove: ExtendedWindowStyles.WS_EX_TOPMOST);
                }
            }
        }
    }

    #endregion

    #region ZBandID

    public static readonly DependencyProperty ZBandIDProperty =
        DependencyProperty.Register(
            nameof(ZBandID),
            typeof(ZBandID),
            typeof(BandWindow),
            new PropertyMetadata(ZBandID.Default, OnZBandIDPropertyChanged));

    public ZBandID ZBandID
    {
        get => (ZBandID)GetValue(ZBandIDProperty);
        set => SetValue(ZBandIDProperty, value);
    }

    private static void OnZBandIDPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is BandWindow bandWindow && bandWindow.HasSourceCreated)
            throw new AccessViolationException("ZBandID should not be changed after the window creation");
    }

    #endregion


    static BandWindow()
    {
        VisibilityProperty.OverrideMetadata(typeof(BandWindow), new FrameworkPropertyMetadata(Visibility.Hidden, OnVisibilityPropertyChanged));
    }

    private static void OnVisibilityPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is BandWindow bandWindow)
        {
            if (e.NewValue is Visibility visibility)
            {
                if (visibility == Visibility.Visible)
                {
                    bandWindow.Show();
                }
                else
                {
                    bandWindow.Hide();
                }
            }
        }
    }

    public BandWindow()
    {
        delegWndProc = myWndProc;
        SizeChanged += BandWindow_SizeChanged;
        hookManager = WndProcHookManager.RegisterForIWndProcObject(this);
        BandWindowExt();
    }

    private void BandWindow_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateSize();
    }

    #region Actual window handling

    public void CreateWindow()
    {
        if (HasSourceCreated)  return;

        WNDCLASSEX wind_class = new()
        {
            cbSize = Marshal.SizeOf(typeof(WNDCLASSEX)),
            hbrBackground = (IntPtr)1 + 1,
            cbClsExtra = 0,
            cbWndExtra = 0,
            hInstance = Marshal.GetHINSTANCE(typeof(BandWindow).Module),
            hIcon = IntPtr.Zero,
            lpszMenuName = string.Empty,
            lpszClassName = "BandWindow_" + Guid.NewGuid(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(delegWndProc),
            hIconSm = IntPtr.Zero
        };
        ushort regResult = RegisterClassEx(ref wind_class);
        if (regResult == 0)
            throw new Win32Exception(Marshal.GetLastWin32Error());

        // The outer BandWindow has no visual content of its own; the WPF
        // HwndSource below owns the per-pixel-transparent render surface.
        // Do not combine WS_EX_LAYERED with WS_EX_NOREDIRECTIONBITMAP here:
        // the latter explicitly opts this host HWND out of a DWM redirection
        // surface, while layered composition belongs to the render HWND.
        var extStyles = (int)(ExtendedWindowStyles.WS_EX_NOREDIRECTIONBITMAP |
            ExtendedWindowStyles.WS_EX_TRANSPARENT |
            ExtendedWindowStyles.WS_EX_NOACTIVATE);
        var styles = (uint)WindowStyles.WS_POPUP & ~(uint)WindowStyles.WS_SYSMENU;

        IntPtr hWnd;
        if (IsBandWindowSupported())
        {
            hWnd = CreateWindowInBand(
                extStyles,
                regResult,
                string.Empty,
                styles,
                (int)Math.Round(Left),
                (int)Math.Round(Top),
                0,
                0,
                IntPtr.Zero,
                IntPtr.Zero,
                wind_class.hInstance,
                IntPtr.Zero,
                (int)ZBandID);

            if (hWnd == IntPtr.Zero)
            {
                hWnd = CreateWindowEx(
                    extStyles,
                    regResult,
                    string.Empty,
                    styles,
                    (int)Math.Round(Left),
                    (int)Math.Round(Top),
                    0,
                    0,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    wind_class.hInstance,
                    IntPtr.Zero);
            }
        }
        else
        {
            hWnd = CreateWindowEx(
                extStyles,
                regResult,
                string.Empty,
                styles,
                (int)Math.Round(Left),
                (int)Math.Round(Top),
                0,
                0,
                IntPtr.Zero,
                IntPtr.Zero,
                wind_class.hInstance,
                IntPtr.Zero);
        }
        if (hWnd == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());

        WndProcHookManager.EnsureRegisteredForIWndProcObject(this, hookManager);
        Handle = hWnd;
        OnSourceCreated();

        hookManager.OnHwndCreated(hWnd);
        CreateRenderSource(hWnd);
        HasSourceCreated = Handle == hWnd && IsWindow(hWnd);
    }

    private void CreateRenderSource(IntPtr ownerHwnd)
    {
        if (hwndSource != null)
        {
            hwndSource.ContentRendered -= HwndSource_ContentRendered;
            try
            {
                hwndSource.Dispose();
            }
            catch
            {
                // The native render HWND may already have been destroyed.
            }
            hwndSource = null;
        }

        // Disposing the old render source can pump native messages. Recheck
        // the owner before constructing a new source against it.
        if (presenterShuttingDown || Handle != ownerHwnd || !IsWindow(ownerHwnd)) return;

        // Diagnostic opt-in: keep the actual WPF OSD, but remove the layered render surface.
        bool opaqueProbe = Environment.GetEnvironmentVariable("FANCYOSD_OPAQUE_PROBE") == "1";
        HwndSourceParameters param = new()
        {
            // Keep the render HWND genuinely hidden until BandWindow.Show().
            // Show() explicitly reveals it after the host window is visible.
            WindowStyle = unchecked((int)WindowStyles.WS_POPUP),
            // !!! may need to update hwndSource's styles on property change and only hwndSource
            ExtendedWindowStyle = (int)((Activatable ? 0 : ExtendedWindowStyles.WS_EX_NOACTIVATE) |
                (TopMost ? ExtendedWindowStyles.WS_EX_TOPMOST : 0) |
                (IsClickThrough ? ExtendedWindowStyles.WS_EX_TRANSPARENT : 0)),
            ParentWindow = ownerHwnd,
            UsesPerPixelTransparency = !opaqueProbe
        };
        hwndSource = new(param)
        {
            SizeToContent = SizeToContent.WidthAndHeight,
            RootVisual = this
        };
        hwndSource.CompositionTarget.BackgroundColor = opaqueProbe ? Colors.Black : Colors.Transparent;
        hwndSource.ContentRendered += HwndSource_ContentRendered;
        UpdateWindow(ownerHwnd);
        // Force update because it may not be triggered on ContentRendered event.
        UpdateDpiScale(GetDpiForWindow(ownerHwnd) / 96.0);
    }

    private bool EnsureRenderSource()
    {
        IntPtr owner = Handle;
        if (!HasSourceCreated || owner == IntPtr.Zero || !IsWindow(owner)) return false;
        IntPtr renderHwnd = hwndSource?.Handle ?? IntPtr.Zero;
        if (!_isRenderSourceInvalidated && renderHwnd != IntPtr.Zero && IsWindow(renderHwnd))
        {
            return true;
        }

        string reason = _isRenderSourceInvalidated
            ? _renderSourceInvalidationReason ?? "render-source-invalidated"
            : "native-render-hwnd-invalid";
        IntPtr oldHandle = renderHwnd;
        CreateRenderSource(owner);
        if (presenterShuttingDown || owner != Handle || !IsWindow(owner) ||
            hwndSource is null || !IsWindow(hwndSource.Handle)) return false;
        _isRenderSourceInvalidated = false;
        _renderSourceInvalidationReason = null;
        OnRenderSourceRecreated(oldHandle, hwndSource?.Handle ?? IntPtr.Zero, reason);
        return true;
    }

    private bool restoreAfterDisplayChange;
    private bool displayRestoreQueued;

    private void QueueDisplayRestore()
    {
        if (!restoreAfterDisplayChange || displayRestoreQueued ||
            !PresenterRecoveryPolicy.CanRunRestore(nativeStartupInProgress, resettingPresenter, presenterShuttingDown) ||
            Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
        displayRestoreQueued = true;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            displayRestoreQueued = false;
            if (!restoreAfterDisplayChange || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished ||
                !PresenterRecoveryPolicy.CanRunRestore(nativeStartupInProgress, resettingPresenter, presenterShuttingDown)) return;
            restoreAfterDisplayChange = false;
            if (_isRenderSourceInvalidated && Visibility == Visibility.Visible && !presenting)
                Show();
        }), System.Windows.Threading.DispatcherPriority.Background);
    }

    public void InvalidateRenderSource(string reason)
    {
        if (presenterShuttingDown || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => InvalidateRenderSource(reason)));
            return;
        }
        bool displayChange = reason == "WM_DISPLAYCHANGE" || reason == "WM_DWMCOMPOSITIONCHANGED" ||
            reason == "SystemEvents.DisplaySettingsChanged";
        // An explicit GPU loss/recovery invalidation must never restore a window automatically.
        if (!displayChange) restoreAfterDisplayChange = false;
        if (_isRenderSourceInvalidated)
        {
            return;
        }

        bool restore = PresenterRecoveryPolicy.ShouldRestoreDisplay(displayChange, presenting, nativeStartupInProgress, Visibility == Visibility.Visible);
        // Publish invalidation before teardown can pump a nested WndProc.
        _isRenderSourceInvalidated = true;
        _renderSourceInvalidationReason = string.IsNullOrWhiteSpace(reason) ? "unspecified" : reason;
        restoreAfterDisplayChange = restore;
        ResetPresenter();
        OnRenderSourceInvalidated(_renderSourceInvalidationReason);
        QueueDisplayRestore();
    }

    public void RecreateRenderSource(string reason)
    {
        InvalidateRenderSource(reason);
        if (!HasSourceCreated || Handle == IntPtr.Zero || !IsWindow(Handle))
        {
            return;
        }

        EnsureRenderSource();
    }

    private void HwndSource_ContentRendered(object sender, EventArgs e)
    {
        UpdateDpiScale(GetDpiForWindow(Handle) / 96.0);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        UpdateDpiScale(newDpi.DpiScaleX);
    }

    private IntPtr myWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        var message = (WindowMessage)msg;
        switch (message)
        {
            case WindowMessage.WM_ACTIVATE:
                HandleWindowActivation(wParam);
                break;

            case WindowMessage.WM_EXITSIZEMOVE:
                HandleDragMoved();
                break;

            case WindowMessage.WM_DPICHANGED:
                HandleDpiChange(wParam, lParam);
                break;

            case WindowMessage.WM_MOVE:
                RepositionHwndSource();
                break;

            case WindowMessage.WM_DISPLAYCHANGE:
            case WindowMessage.WM_DWMCOMPOSITIONCHANGED:
                InvalidateRenderSource(message.ToString());
                break;

            default:
                break;
        }
        var result = hookManager.TryHandleWindowMessage(hWnd, msg, wParam, lParam, out bool handled);
        if (handled)
        {
            if (message == WindowMessage.WM_NCDESTROY)
            {
                FinalizeNativeDestroy();
            }
            return result;
        }
        result = DefWindowProc(hWnd, msg, wParam, lParam);
        if (message == WindowMessage.WM_NCDESTROY)
        {
            FinalizeNativeDestroy();
        }
        return result;
    }

    private void FinalizeNativeDestroy()
    {
        hookManager.OnHwndDestroyed();
        WndProcHookManager.UnregisterForIWndProcObject(this);
        Handle = IntPtr.Zero;
        HasSourceCreated = false;
    }

    private void RepositionHwndSource()
    {
        if (hwndSource == null) return;
        SetWindowPos(hwndSource.Handle, IntPtr.Zero, (int)Left, (int)Top, 0, 0, SWP.NOSIZE | SWP.NOZORDER | SWP.NOACTIVATE);
    }

    private void HandleDpiChange(IntPtr wParam, IntPtr lParam)
    {
        if (!HasSourceCreated || hwndSource is null)
            return;
        // Send WM_DPICHANGED message manually to the HwndSource.
        // Because, it doesn't seem to work when the ZBandID is not ZBID_DESKTOP or ZBID_DEFAULT.
        SendMessage(hwndSource.Handle, WindowMessage.WM_DPICHANGED, wParam, lParam);
        // A DPI notification must not reveal a hidden OSD or activate it.
        if (Visibility == Visibility.Visible && IsWindowVisible(Handle))
            ShowWindow(hwndSource.Handle, (int)ShowWindowCommands.ShowNoActivate);
    }

    private void HandleWindowActivation(IntPtr wParam)
    {
        bool isActive = wParam.ToInt32() != 0;
        IsActive = isActive;
        if (isActive)
        {
            OnActivated();
        }
        else
        {
            OnDeactivated();
        }
    }

    private void HandleDragMoved()
    {
        IsDragMoving = false;
        GetWindowRect(Handle, out var rect);
        ActualLeft = rect.Left;
        ActualTop = rect.Top;
        OnDragMoved();
    }

    private void UpdateDpiScale(double newDpiScale)
    {
        dpiScale = newDpiScale;
        OnDpiChanged();
        UpdateSize(true);
    }

    private void UpdateSize(bool sizeToContent = false)
    {
        if (_isSizeChanging) return;
        _isSizeChanging = true;
        try
        {
            double actualWidth = 0.0;
            double actualHeight = 0.0;
            if (sizeToContent)
            {
                if (Content is UIElement content)
                {
                    actualWidth = content.RenderSize.Width;
                    actualHeight = content.RenderSize.Height;
                }
            }
            else
            {
                actualWidth = ActualWidth;
                actualHeight = ActualHeight;
            }
            var width = (int)Math.Round(actualWidth * dpiScale);
            var height = (int)Math.Round(actualHeight * dpiScale);
            SetWindowPos(Handle, IntPtr.Zero, 0, 0,
                width,
                height,
                SWP.NOZORDER | SWP.NOMOVE | SWP.NOACTIVATE);
            UpdateWindow(Handle);
        }
        finally
        {
            _isSizeChanging = false;
        }
    }

    #endregion

    #region Protected Methods

    protected void SetPosition(double x, double y)
    {
        if (!HasSourceCreated) return;

        SetWindowPos(Handle, IntPtr.Zero,
            (int)Math.Round(x),
            (int)Math.Round(y),
            0, 0, SWP.NOZORDER | SWP.NOSIZE | SWP.NOACTIVATE);
        RepositionHwndSource();
        UpdateWindow(Handle);
        ActualLeft = x;
        ActualTop = y;
    }

    protected virtual void OnActivated()
    {
        Activated?.Invoke(this, EventArgs.Empty);
    }

    protected virtual void OnDeactivated()
    {
        Deactivated?.Invoke(this, EventArgs.Empty);
    }

    protected virtual void OnDpiChanged()
    {
        DpiChanged?.Invoke(this, EventArgs.Empty);
    }

    protected virtual void OnDragMoved()
    {
        DragMoved?.Invoke(this, EventArgs.Empty);
    }

    protected virtual void OnShown()
    {
        Shown?.Invoke(this, EventArgs.Empty);
    }

    protected virtual void OnSourceCreated()
    {
        SourceCreated?.Invoke(this, EventArgs.Empty);
    }

    protected virtual void OnRenderSourceInvalidated(string reason)
    {
    }

    protected virtual void OnRenderSourceRecreated(IntPtr oldHandle, IntPtr newHandle, string reason)
    {
    }

    #endregion

    #region Public Methods

    public void DragMove()
    {
        if (!HasSourceCreated) return;
        IsDragMoving = true;
        SendMessage(Handle, WindowMessage.WM_SYSCOMMAND, SC_MOUSEMOVE, IntPtr.Zero);
        SendMessage(Handle, WindowMessage.WM_LBUTTONUP, IntPtr.Zero, IntPtr.Zero);
    }

    public void Activate()
    {
        if (!HasSourceCreated)return;
        SetForegroundWindow(Handle);
    }

    public void Show()
    {
        if (presenterShuttingDown || resettingPresenter || nativeStartupInProgress || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
        if (!HasSourceCreated) CreateWindow();
        if (!EnsureRenderSource()) return;
        if (_isVisibilityChanging) return;
        _isVisibilityChanging = true;
        try
        {
            Visibility = Visibility.Visible;
        }
        finally
        {
            _isVisibilityChanging = false;
        }
        if (BeginPresenting())
        {
            // Do not show the owner or its layered WPF popup, even briefly.
            OnShown();
            return;
        }
        // A display/GPU invalidation during native startup must not expose
        // the retired WPF surface; the existing display-only restore handles it.
        if (_isRenderSourceInvalidated || presenterShuttingDown || Visibility != Visibility.Visible) return;
        if (TopMost)
        {
            SetWindowPos(Handle, new IntPtr(-1),
                0, 0, 0, 0,
                (Activatable ? 0 : SWP.NOACTIVATE) | SWP.NOMOVE | SWP.NOSIZE | SWP.NOOWNERZORDER | SWP.SHOWWINDOW);
        }
        else
        {
            /*ShowWindowAsync(Handle, Activatable ?
                ShowWindowCommands.Show : ShowWindowCommands.ShowNoActivate);*/
            ShowWindow(Handle, (int)(Activatable ?
                ShowWindowCommands.Show : ShowWindowCommands.ShowNoActivate));
        }
        if (Activatable) SetForegroundWindow(Handle);
        RepositionHwndSource();
        SetWindowPos(hwndSource.Handle, new IntPtr(-1),
            0, 0, 0, 0,
            SWP.NOACTIVATE | SWP.NOMOVE | SWP.NOSIZE | SWP.NOOWNERZORDER | SWP.SHOWWINDOW);
        ShowWindow(hwndSource.Handle, (int)ShowWindowCommands.ShowNoActivate);
        OnShown();
    }

    public void Hide()
    {
        restoreAfterDisplayChange = false;
        if (!HasSourceCreated || _isVisibilityChanging)
            return;
        EndPresenting();
        if (hwndSource != null)
        {
            ShowWindow(hwndSource.Handle, (int)ShowWindowCommands.Hide);
        }
        //ShowWindowAsync(Handle, ShowWindowCommands.Hide);
        ShowWindow(Handle, (int)ShowWindowCommands.Hide);
        _isVisibilityChanging = true;
        try
        {
            Visibility = Visibility.Hidden;
        }
        finally
        {
            _isVisibilityChanging = false;
        }
    }

    #endregion

    public event EventHandler Activated;

    public event EventHandler Deactivated;

    public event EventHandler DpiChanged;

    public event EventHandler DragMoved;

    public event EventHandler Shown;

    public event EventHandler SourceCreated;
}
