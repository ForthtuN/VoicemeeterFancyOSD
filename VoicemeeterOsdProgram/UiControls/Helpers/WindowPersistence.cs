using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows;

namespace VoicemeeterOsdProgram.UiControls.Helpers;

public class WindowPersistence : IDisposable
{
    private readonly Window m_window;
    private readonly string m_winSettingPath;

    private bool m_disposed = false;

    public AtgDev.Utils.Logger logger;

    public WindowPersistence(Window w, string filePathSaveTo)
    {
        m_window = w;
        m_winSettingPath = filePathSaveTo;
    }

    public int MaxFileSize => 512;

    public bool TryReadWindowSettings()
    {
        if (m_disposed) return false;
        try
        {
            ReadWindowSettings();
            return true;
        }
        catch (Exception e)
        {
            logger?.LogError($"Error reading '{m_window.Title}' Window size {e}");
            return false;
        }
    }

    public bool TrySaveWindowSettings()
    {
        if (m_disposed) return false;
        try
        {
            WriteWindowSettings();
            return true;
        }
        catch (Exception e)
        {
            logger?.LogError($"Error saving '{m_window.Title}' Window size {e}");
            return false;
        }
    }

    // These operations are called on the window's dispatcher. The settings file
    // is at most 512 bytes; keeping them synchronous avoids shared streams and
    // a reentrant monitor held across awaits (including the close-time save).
    public Task<bool> TryReadWindowSettingsAsync() => Task.FromResult(TryReadWindowSettings());
    public Task<bool> TrySaveWindowSettingsAsync() => Task.FromResult(TrySaveWindowSettings());

    private bool IsValidSettingsFile()
    {
        if (!File.Exists(m_winSettingPath)) return false;
        if ((new FileInfo(m_winSettingPath).Length) > MaxFileSize) throw new ArgumentException($"{m_winSettingPath} file is too big");

        return true;
    }

    private void ReadWindowSettings()
    {
        if (!IsValidSettingsFile()) return;

        using StreamReader sr = new(m_winSettingPath);
        using StringReader strR = new(sr.ReadToEnd());
        ReadData(strR);
    }

    private void WriteWindowSettings() => File.WriteAllText(m_winSettingPath, GetData());

    private void ReadData(StringReader data)
    {
        var c = CultureInfo.InvariantCulture;
        // WindowState
        // Left
        // Top
        // Width
        // Height
        var state = (WindowState)int.Parse(data.ReadLine(), c);
        m_window.Left = double.Parse(data.ReadLine(), c);
        m_window.Top = double.Parse(data.ReadLine(), c);
        // Older versions wrote 1 for maximized (the WPF enum uses 2).
        // They never persisted the minimized state.
        if (state is WindowState.Maximized or WindowState.Minimized)
        {
            m_window.WindowState = WindowState.Maximized;
            return;
        }
        m_window.Width = double.Parse(data.ReadLine(), c);
        m_window.Height = double.Parse(data.ReadLine(), c);
    }

    private string GetData()
    {
        // WindowState
        // Left
        // Top
        // Width
        // Height
        var state = m_window.WindowState == WindowState.Maximized
            ? (int)WindowState.Maximized
            : (int)WindowState.Normal;
        string data = FormattableString.Invariant($"{state}\n{m_window.Left}\n{m_window.Top}");
        if (m_window.WindowState != WindowState.Maximized)
        {
            data += FormattableString.Invariant($"\n{m_window.ActualWidth}\n{m_window.ActualHeight}");
        }
        return data;
    }

    public void Dispose()
    {
        if (m_disposed) return;

        m_disposed = true;
    }
}
