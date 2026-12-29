using AtgDev.Utils;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using TopmostApp.Interop;
using VoicemeeterOsdProgram.Options;
using VoicemeeterOsdProgram.UiControls.Helpers;
using WpfScreenHelper;

namespace VoicemeeterOsdProgram.UiControls.Settings;

/// <summary>
/// Interaction logic for SettingsWindow.xaml
/// </summary>
public partial class SettingsWindow : Window
{
    private PeriodicTimerExt m_movedTimer = new(TimeSpan.FromSeconds(2));
    private WindowPersistence m_pers;

    public SettingsWindow()
    {
        m_pers = new(this, Path.Combine(OptionsStorage.ConfigFolder, "SettingsWindow"))
        {
            logger = Globals.Logger
        };
        InitializeComponent();
        SizeChanged += OnSizeChanged;
    }

    public void SelectUpdater()
    {
        UpdaterTab.IsSelected = true;
    }

    private async void OnInitialized(object sender, EventArgs e)
    {
        await m_pers.TryReadWindowSettingsAsync();
        MoveToWorkingArea();
    }

    private void MoveToWorkingArea()
    {
        if (!IsLoaded)
        {
            RoutedEventHandler onLoaded = null;
            onLoaded = (_, _) =>
            {
                Loaded -= onLoaded;
                MoveToWorkingArea();
            };
            Loaded += onLoaded;
            return;
        }

        if (WindowState != WindowState.Normal) return;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || !NativeMethods.GetWindowRect(hwnd, out var rect)) return;

        // Work in physical screen coordinates from Win32 so mixed DPI cannot
        // make a restored logical position accidentally appear on-screen.
        var leftTop = new Point(rect.Left, rect.Top);
        var rightTop = new Point(rect.Right - 1, rect.Top);
        var allScreens = Screen.AllScreens.ToArray();
        if (allScreens.Any(s => s.WorkingArea.Contains(leftTop)) &&
            allScreens.Any(s => s.WorkingArea.Contains(rightTop))) return;

        var corners = new[]
        {
            leftTop,
            rightTop,
            new Point(rect.Right - 1, rect.Bottom - 1),
            new Point(rect.Left, rect.Bottom - 1)
        };
        var chosen = corners.Select(Screen.FromPoint).GroupBy(s => s)
            .OrderByDescending(g => g.Count()).First().Key;
        var area = chosen.WorkingArea;
        // The helper always returns a Screen, but native monitor info can vanish during hotplug.
        if (area.IsEmpty || area.Width <= 0 || area.Height <= 0) return;
        NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, (int)area.Left, (int)area.Top,
            0, 0, SWP.NOSIZE | SWP.NOZORDER | SWP.NOACTIVATE);
    }

    private async void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!IsLoaded) return;

        m_movedTimer.Start();
        if (await m_movedTimer.WaitForNextTickAsync())
        {
            _ = await m_pers.TrySaveWindowSettingsAsync();
        }

    }

    private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = true;
        m_movedTimer.Stop();
        // need to hide Window instead of closing becase TabControl keeps Window in memory (internal memory leak?)
        Hide();

        OptionsStorage.TrySave();
        m_pers.TrySaveWindowSettings();
    }

    private void OpenConfigFileClick(object sender, RoutedEventArgs e)
    {
        OpenInOs.TryOpen(OptionsStorage.ConfigFilePath);
    }

    private void OpenConfigFolderClick(object sender, RoutedEventArgs e)
    {
        OpenInOs.TryOpen(OptionsStorage.ConfigFolder);
    }

    private void OnClosed(object sender, EventArgs e)
    {
        m_pers.Dispose();
    }

    private async void OnLocationChange(object sender, EventArgs e)
    {
        if (!IsLoaded) return;

        m_movedTimer.Start();
        if (await m_movedTimer.WaitForNextTickAsync())
        {
            await m_pers.TrySaveWindowSettingsAsync();
        }
    }
}
