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
        Assert.Contains("displayChange && presenting && Visibility == Visibility.Visible", window);
        Assert.Contains("if (_isRenderSourceInvalidated && Visibility == Visibility.Visible && !presenting)", window);
        var workflow = File.ReadAllText(Path.Combine(root.FullName, ".github", "workflows", "test-build.yml"));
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
