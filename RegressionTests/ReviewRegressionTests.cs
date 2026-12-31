global using System.IO;
using System.Threading;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using VoicemeeterOsdProgram.Options;
using VoicemeeterOsdProgram.UiControls.Converters;
using VoicemeeterOsdProgram.UiControls.Helpers;
using Xunit;

namespace RegressionTests;

public class ReviewRegressionTests
{
    [Fact]
    public void ApplicationAppliesSavedRendererAfterConfigLoadBeforeVoicemeeterInit()
    {
        // This is a startup wiring guard over the actual entry point, rather than a second
        // serialization test or a parallel mock implementation of the manager.
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "VoicemeeterOsdProgram", "App.xaml.cs")))
            root = root.Parent;
        Assert.NotNull(root);
        var source = Path.Combine(root.FullName, "VoicemeeterOsdProgram");
        var app = File.ReadAllText(Path.Combine(source, "App.xaml.cs"));
        int load = app.IndexOf("await optionsTask;", StringComparison.Ordinal);
        int apply = app.IndexOf("OsdWindowManager.ApplyLoadedRendererOption();", StringComparison.Ordinal);
        int connect = app.IndexOf("VoicemeeterApiClient.InitAsync(", StringComparison.Ordinal);
        Assert.True(load >= 0 && apply > load && connect > apply);
        var manager = File.ReadAllText(Path.Combine(source, "Core", "OsdWindowManager.cs"));
        Assert.Contains("m_window.UseHdrFriendlyOpaqueRenderer = OptionsStorage.Osd.UseHdrFriendlyOpaqueRenderer;", manager);
        Assert.DoesNotContain("UseHdrFriendlyOpaqueRenderer = options.UseHdrFriendlyOpaqueRenderer,", manager);
    }

    [Fact]
    public void NativeRendererFallbackAndDisplayChangeWiringStayScoped()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "VoicemeeterOsdProgram", "App.xaml.cs")))
            root = root.Parent;
        Assert.NotNull(root);
        var source = Path.Combine(root.FullName, "VoicemeeterOsdProgram", "Interop");
        var presenter = File.ReadAllText(Path.Combine(source, "BandWindow.Presenter.cs"));
        Assert.Contains("!Environment.Is64BitProcess || !UseHdrFriendlyOpaqueRenderer", presenter);
        Assert.Contains("CaptureNativeFrame(initialCapture: true);", presenter);
        Assert.Contains("if (!initialCapture && Visibility==Visibility.Visible) Show();", presenter);
        var window = File.ReadAllText(Path.Combine(source, "BandWindow.cs"));
        Assert.Contains("if (!displayChange) restoreAfterDisplayChange = false;", window);
        Assert.Contains("PresenterRecoveryPolicy.ShouldRestoreDisplay(displayChange, presenting, nativeStartupInProgress, Visibility == Visibility.Visible)", window);
        Assert.Contains("nativeStartupInProgress = false;\n            QueueDisplayRestore();", presenter.Replace("\r\n", "\n"));
        Assert.Contains("writeDeadline.Reset();", presenter);
        Assert.Contains("pipeWatchdog?.Stop();", presenter);
        Assert.Contains("queuedBehindPending: behindPending", presenter);
        Assert.Contains("if (_isRenderSourceInvalidated && Visibility == Visibility.Visible && !presenting)", window);
        var workflow = File.ReadAllText(Path.Combine(root.FullName, ".github", "workflows", "test-build.yml"));
        var updater = File.ReadAllText(Path.Combine(root.FullName, "VoicemeeterOsdProgram", "Updater", "UpdateManager.cs"));
        Assert.Contains("ReleaseClient.GetLatestStableAsync(m_httpClient, token)", updater);
        Assert.Contains("TryCheckForUpdatesAsync(token)", updater);
        int build = workflow.IndexOf("Build isolated Windows x64 presentation backend", StringComparison.Ordinal);
        int verify = workflow.IndexOf("Verify the native presenter's input", StringComparison.Ordinal);
        int package = workflow.IndexOf("Package and verify Windows archives", StringComparison.Ordinal);
        Assert.True(build >= 0 && verify > build && package > verify);
    }

    [Fact]
    public void HdrOpaqueRendererIsOptInAndRoundTripsConfig()
    {
        var o = new OsdOptions();
        Assert.False(o.UseHdrFriendlyOpaqueRenderer);
        Assert.True(o.TryParseFrom(nameof(o.UseHdrFriendlyOpaqueRenderer), "True"));
        Assert.True(o.UseHdrFriendlyOpaqueRenderer);
        Assert.True(o.TryParseTo(nameof(o.UseHdrFriendlyOpaqueRenderer), out var value));
        var reloaded = new OsdOptions();
        Assert.True(reloaded.TryParseFrom(nameof(o.UseHdrFriendlyOpaqueRenderer), value));
        Assert.True(reloaded.UseHdrFriendlyOpaqueRenderer);
    }

    [Fact]
    public void NanConfigValuesKeepExistingFiniteOptions()
    {
        var o = new OsdOptions();
        o.Scale = 1.5;
        o.BackgroundOpacity = 0.6;
        o.BorderThickness = 2;
        Assert.True(o.TryParseFrom(nameof(o.Scale), "NaN"));
        Assert.True(o.TryParseFrom(nameof(o.BackgroundOpacity), "NaN"));
        Assert.True(o.TryParseFrom(nameof(o.BorderThickness), "NaN"));
        Assert.Equal(1.5, o.Scale);
        Assert.Equal(0.6, o.BackgroundOpacity);
        Assert.Equal(2, o.BorderThickness);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("4294967296")]
    [InlineData("1 2")]
    public void InvalidUintInputDoesNotReplaceCurrentLimit(string value)
    {
        var converter = new UintToStringConverter();
        Assert.Same(Binding.DoNothing, converter.ConvertBack(value, typeof(uint), null, CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("0", 0u)]
    [InlineData("42", 42u)]
    public void ValidUintInputStillWorks(string value, uint expected)
    {
        var converter = new UintToStringConverter();
        Assert.Equal(expected, Assert.IsType<uint>(converter.ConvertBack(value, typeof(uint), null, CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void ReplacingModelSelectionWithEmptyClearsView()
    {
        OnSta(() =>
        {
            var list = new ListBox { SelectionMode = SelectionMode.Multiple };
            list.ItemsSource = new[] { new KeyValuePair<int, string>(1, "One"), new KeyValuePair<int, string>(2, "Two") };
            ListBoxSelectedKeysAttachedProperty.SetSelectedKeys(list, new object[] { 1, 2 });
            Assert.Equal(2, list.SelectedItems.Count);
            var empty = Array.Empty<object>();
            ListBoxSelectedKeysAttachedProperty.SetSelectedKeys(list, empty);
            Assert.Empty(list.SelectedItems);
            Assert.Same(empty, ListBoxSelectedKeysAttachedProperty.GetSelectedKeys(list));
        });
    }

    [Fact]
    public void SuccessiveWindowSavesAndReadsReleasePersistenceState()
    {
        OnSta(() =>
        {
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            try
            {
                var window = new Window { Left = 25, Top = 30, Width = 320, Height = 200 };
                using var persist = new WindowPersistence(window, path);
                Assert.True(persist.TrySaveWindowSettingsAsync().GetAwaiter().GetResult());
                window.Left = 55;
                Assert.True(persist.TrySaveWindowSettings());
                Assert.True(persist.TryReadWindowSettingsAsync().GetAwaiter().GetResult());
                Assert.Equal(55, window.Left);
                window.Left = 66;
                Assert.True(persist.TrySaveWindowSettingsAsync().GetAwaiter().GetResult());
                Assert.Equal("66", File.ReadAllLines(path)[1]);
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        });
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void MaximizedWindowPersistenceAcceptsLegacyAndCurrentState(int state)
    {
        OnSta(() =>
        {
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            try
            {
                File.WriteAllText(path, $"{state}\n25\n30");
                var window = new Window { Width = 320, Height = 200 };
                using var persist = new WindowPersistence(window, path);
                Assert.True(persist.TryReadWindowSettings());
                Assert.Equal(WindowState.Maximized, window.WindowState);
                Assert.True(persist.TrySaveWindowSettings());
                Assert.Equal("2", File.ReadAllLines(path)[0]);
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        });
    }

    private static string ProductSource(string path)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "VoicemeeterOsdProgram", "App.xaml.cs")))
            root = root.Parent;
        Assert.NotNull(root);
        return File.ReadAllText(Path.Combine(root.FullName, "VoicemeeterOsdProgram", path));
    }

    [Fact]
    public void UpdateCancellationUsesOneTokenAndChecksBeforeInstalling()
    {
        var source = ProductSource("Updater/UpdateManager.cs");
        Assert.Contains("token = m_cts.Token;", source);
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(source, @"m_cts\.Token").Count);
        Assert.Contains("TryDownloadAsync(m_latestAsset.BrowserDownloadUrl, m_latestAsset.Name, token, downloadProgress)", source);
        Assert.Contains("TryUnzipAsync(path, token, extractionProgress)", source);
        int check = source.IndexOf("if (token.IsCancellationRequested) result = UpdaterResult.Canceled;", StringComparison.Ordinal);
        int install = source.IndexOf("result = TryCopyAndRestart(updateFolder, copyProgress)", StringComparison.Ordinal);
        Assert.True(check >= 0 && install > check);
        int cancel = source.IndexOf("public static void CancelUpdate()", StringComparison.Ordinal);
        int copy = source.IndexOf("private static bool TryCopyAndRestart", StringComparison.Ordinal);
        Assert.True(cancel >= 0 && copy > cancel);
        var cancelMethod = source[cancel..copy];
        Assert.Contains("m_cts?.Cancel();", cancelMethod);
        Assert.DoesNotContain("Dispose()", cancelMethod);
        Assert.DoesNotContain("new CancellationTokenSource", cancelMethod);
    }

    [Fact]
    public void PipeIdleListeningIsSeparateFromConnectedClientDeadline()
    {
        var source = ProductSource("AppLifeManager.cs");
        Assert.Contains("PipeOptions.Asynchronous", source);
        int accept = source.IndexOf("await server.WaitForConnectionAsync(ct);", StringComparison.Ordinal);
        int deadline = source.IndexOf("timeout.CancelAfter(", StringComparison.Ordinal);
        int read = source.IndexOf("ReadLineAsync(timeout.Token)", StringComparison.Ordinal);
        Assert.True(accept >= 0 && deadline > accept && read > deadline);
        Assert.Contains("using StreamReader reader = new(server, leaveOpen: true);", source);
        Assert.Contains("finally { server.Disconnect(); }", source);
    }

    [Fact]
    public void FullscreenListDisposesNewFileBeforeReading()
    {
        var source = ProductSource("Helpers/ListInFile.cs");
        Assert.Contains("using var file = File.Create(FilePath);", source);
        int create = source.IndexOf("File.Create(FilePath);", StringComparison.Ordinal);
        int read = source.IndexOf("return await TryReadAsync();", StringComparison.Ordinal);
        Assert.True(create >= 0 && read > create);
    }

    [Theory]
    [InlineData("Program.cs", "{ex.GetType}", "{ex.GetType()}")]
    [InlineData("Options/OptionsBase.cs", "{e.GetType}", "{e.GetType()}")]
    [InlineData("Options/OptionsStorage.cs", "{e.GetType}", "{e.GetType()}")]
    public void ExceptionDiagnosticsInvokeGetType(string file, string wrong, string correct)
    {
        var source = ProductSource(file);
        Assert.DoesNotContain(wrong, source);
        Assert.Contains(correct, source);
    }

    [Fact]
    public void PresenterTeardownDetachesStateBeforeReentrantNativeOperations()
    {
        var source = ProductSource("Interop/BandWindow.Presenter.cs");
        int start = source.IndexOf("private void ResetPresenter()", StringComparison.Ordinal);
        int end = source.IndexOf("private void PresenterFailed", StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start);
        var reset = source[start..end];
        int guard = reset.IndexOf("if (resettingPresenter) return;", StringComparison.Ordinal);
        int capture = reset.IndexOf("var retiredPresenter = presenter;", StringComparison.Ordinal);
        int detach = reset.IndexOf("presenter = null;", StringComparison.Ordinal);
        int timer = reset.IndexOf("snapshotTimer?.Stop();", StringComparison.Ordinal);
        int kill = reset.IndexOf("retiredPresenter.Kill();", StringComparison.Ordinal);
        int dispose = reset.IndexOf("retiredPresenter.Dispose();", StringComparison.Ordinal);
        Assert.True(guard >= 0 && capture > guard && detach > capture && timer > detach && kill > timer && dispose > kill);
        Assert.DoesNotContain("presenter.Dispose()", reset);
        Assert.DoesNotContain("presenter.Kill()", reset);
        Assert.Contains("var retiredSend = send;", reset);
        Assert.Contains("failed.Exception.GetBaseException()", reset);
        Assert.Contains("TaskContinuationOptions.OnlyOnFaulted", reset);
    }

    [Fact]
    public void DisplayInvalidationPublishesFlagBeforeTeardownAndPreservesGpuCancellation()
    {
        var source = ProductSource("Interop/BandWindow.cs");
        int begin = source.IndexOf("public void InvalidateRenderSource(string reason)", StringComparison.Ordinal);
        int end = source.IndexOf("public void RecreateRenderSource", StringComparison.Ordinal);
        Assert.True(begin >= 0 && end > begin);
        var invalidate = source[begin..end];
        int cancel = invalidate.IndexOf("if (!displayChange) restoreAfterDisplayChange = false;", StringComparison.Ordinal);
        int duplicate = invalidate.IndexOf("if (_isRenderSourceInvalidated)", StringComparison.Ordinal);
        int publish = invalidate.IndexOf("_isRenderSourceInvalidated = true;", StringComparison.Ordinal);
        int arm = invalidate.IndexOf("restoreAfterDisplayChange = restore;", StringComparison.Ordinal);
        int reset = invalidate.IndexOf("ResetPresenter();", StringComparison.Ordinal);
        Assert.True(cancel >= 0 && duplicate > cancel && publish > duplicate && arm > publish && reset > arm);
        Assert.Contains("QueueDisplayRestore();", invalidate[reset..]);
        int queueStart = source.IndexOf("private void QueueDisplayRestore()", StringComparison.Ordinal);
        Assert.True(queueStart >= 0 && queueStart < begin);
        var queue = source[queueStart..begin];
        Assert.Contains("if (!restoreAfterDisplayChange || displayRestoreQueued", queue);
        Assert.Contains("!PresenterRecoveryPolicy.CanRunRestore(nativeStartupInProgress, resettingPresenter, presenterShuttingDown)", queue);
        Assert.Contains("restoreAfterDisplayChange = false;", queue);
        Assert.DoesNotContain("restoreAfterDisplayChange = true;", invalidate[reset..]);
        var exit = ProductSource("Interop/BandWindow.Ext.cs");
        int shutdown = exit.IndexOf("presenterShuttingDown = true;", StringComparison.Ordinal);
        Assert.True(shutdown >= 0 && exit.IndexOf("ResetPresenter();", shutdown, StringComparison.Ordinal) > shutdown);
    }

    [Fact]
    public void RetiredPresenterCannotSendFrameOrRevealStaleWpfSurface()
    {
        var presenter = ProductSource("Interop/BandWindow.Presenter.cs");
        Assert.Contains("var activePresenter = presenter;", presenter);
        Assert.Contains("var pipe=activePresenter.StandardInput.BaseStream;", presenter);
        int layout = presenter.IndexOf("UpdateLayout();", StringComparison.Ordinal);
        int afterLayout = presenter.IndexOf("!ReferenceEquals(presenter, activePresenter)", layout, StringComparison.Ordinal);
        int render = presenter.IndexOf("bitmap.Render(this);", afterLayout, StringComparison.Ordinal);
        int afterRender = presenter.IndexOf("!ReferenceEquals(presenter, activePresenter)", render, StringComparison.Ordinal);
        int send = presenter.IndexOf("TrackPresenterWrite(Task.Run(", afterRender, StringComparison.Ordinal);
        Assert.True(layout >= 0 && afterLayout > layout && render > afterLayout && afterRender > render && send > afterRender);
        var window = ProductSource("Interop/BandWindow.cs");
        int begin = window.IndexOf("if (BeginPresenting())", StringComparison.Ordinal);
        int blocked = window.IndexOf("if (_isRenderSourceInvalidated || presenterShuttingDown || Visibility != Visibility.Visible) return;", begin, StringComparison.Ordinal);
        int show = window.IndexOf("if (TopMost)", blocked, StringComparison.Ordinal);
        Assert.True(begin >= 0 && blocked > begin && show > blocked);
    }

    [Fact]
    public void SingleInstanceOwnershipRunsOnStaAndReleasesAfterWpf()
    {
        var program = ProductSource("Program.cs");
        int worker = program.IndexOf("Thread thread = new(", StringComparison.Ordinal);
        int start = program.IndexOf("AppLifeManager.Start(args,", StringComparison.Ordinal);
        Assert.True(worker >= 0 && start > worker);
        Assert.DoesNotContain("AppLifeManager.IsAlreadyRunning", program);
        var life = ProductSource("AppLifeManager.cs");
        Assert.Contains("new Mutex(false, Program.UniqueName)", life);
        Assert.Contains("if (!Helpers.SingleInstanceGate.TryAcquire(mutex))", life);
        Assert.Contains("if (args.Length == 0) args = [ArgsHandler.Args.OpenSettings];", life);
        int run = life.IndexOf("action();", StringComparison.Ordinal);
        int release = life.IndexOf("mutex.ReleaseMutex();", StringComparison.Ordinal);
        Assert.True(run >= 0 && release > run);
    }

    [Fact]
    public void FileWatcherWaitsForInitializationAndIgnoresShutdownCancellation()
    {
        var source = ProductSource("Helpers/ListInFile.cs");
        Assert.Contains("m_initTask = Init();", source);
        int init = source.IndexOf("await m_initTask;", StringComparison.Ordinal);
        int disable = source.IndexOf("watcher.EnableRaisingEvents = false;", StringComparison.Ordinal);
        Assert.True(init >= 0 && disable > init);
        Assert.Contains("m_disp.InvokeAsync(new Func<Task>", source);
        Assert.Contains(".Task.Unwrap()", source);
        Assert.Contains("catch (OperationCanceledException) when (m_disp.HasShutdownStarted || m_disp.HasShutdownFinished)", source);
    }

    [Fact]
    public void UserPreferencesAndDisplayChangesMarshalBeforeWpfAccess()
    {
        var source = ProductSource("UiControls/OSD/OsdWindow.cs");
        foreach (var method in new[] { "OnDispSettChanged", "OnUserPrefChanged" })
        {
            int begin = source.IndexOf("private void " + method + "(", StringComparison.Ordinal);
            int shutdown = source.IndexOf("Dispatcher.HasShutdownStarted", begin, StringComparison.Ordinal);
            int access = source.IndexOf("Dispatcher.CheckAccess()", begin, StringComparison.Ordinal);
            int update = source.IndexOf("UpdatePos();", begin, StringComparison.Ordinal);
            Assert.True(begin >= 0 && shutdown > begin && access > shutdown && update > access);
            Assert.Contains("Dispatcher.BeginInvoke(new Action(() => " + method, source[begin..update]);
        }
    }

    [Fact]
    public void ClickThroughChecksRenderSourceBeforeNativeStyleAccess()
    {
        var source = ProductSource("Interop/BandWindow.Ext.cs");
        int begin = source.IndexOf("private void ToggleClickThrough(", StringComparison.Ordinal);
        int state = source.IndexOf("if (presenterShuttingDown || !HasSourceCreated) return;", begin, StringComparison.Ordinal);
        int handle = source.IndexOf("hwndSource?.Handle ?? IntPtr.Zero", begin, StringComparison.Ordinal);
        int style = source.IndexOf("GetWindowLongPtrChecked(hWndSrc", begin, StringComparison.Ordinal);
        Assert.True(begin >= 0 && state > begin && handle > state && style > handle);
        Assert.Contains("!IsWindow(hWndSrc)", source[handle..style]);
    }

    [Fact]
    public void RenderSourceCreationAndNativeStyleUpdatesRejectRetiredHandles()
    {
        var source = ProductSource("Interop/BandWindow.cs");
        Assert.Contains("if (!HasSourceCreated || owner == IntPtr.Zero || !IsWindow(owner)) return false;", source);
        Assert.Contains("if (presenterShuttingDown || Handle != ownerHwnd || !IsWindow(ownerHwnd)) return;", source);
        Assert.Contains("if (!EnsureRenderSource()) return;", source);
        Assert.Contains("bandWindow.HasSourceCreated && !bandWindow.presenterShuttingDown && IsWindow(bandWindow.Handle)", source);
        Assert.Contains("catch (Win32Exception ex) when (ex.NativeErrorCode == 1400)", ProductSource("Interop/NativeMethods.cs"));
        Assert.Contains("catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1400)", ProductSource("Interop/BandWindow.Ext.cs"));
    }

    [Fact]
    public void TransientMonitorLossKeepsLastValidWindowGeometry()
    {
        var provider = ProductSource("Core/ScrWorkingAreaProvider.cs");
        Assert.Contains("if (scr is null) return Rect.Empty;", provider);
        Assert.Contains("wArea.Width <= marginH * 2 || wArea.Height <= marginV * 2", provider);
        var osd = ProductSource("UiControls/OSD/OsdWindow.cs");
        int guard = osd.IndexOf("if (workingArea.IsEmpty) return;", StringComparison.Ordinal);
        int assignment = osd.IndexOf("m_workingArea = workingArea;", StringComparison.Ordinal);
        Assert.True(guard >= 0 && assignment > guard);
        Assert.Contains("if (area.IsEmpty || area.Width <= 0 || area.Height <= 0) return;", ProductSource("UiControls/Settings/SettingsWindow.xaml.cs"));
    }

    [Fact]
    public void ShutdownCallbacksDoNotDispatchSynchronouslyToRetiredUi()
    {
        var program = ProductSource("Program.cs");
        Assert.Contains("app is null || app.Dispatcher.HasShutdownStarted || app.Dispatcher.HasShutdownFinished", program);
        Assert.DoesNotContain("wpf_app?.Dispatcher.Invoke", program);
        var tray = ProductSource("UiControls/Tray/TrayIcon.xaml.cs");
        Assert.Contains("dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished", tray);
        Assert.Contains("dispatcher.BeginInvoke(new Action(() => NotifyIcon?.Dispose()))", tray);
        Assert.DoesNotContain("App.Current.Dispatcher.Invoke", tray);
    }

    private static void OnSta(Action action)
    {
        ExceptionDispatchInfo failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }
}
