using AtgDev.Voicemeeter.Types;
using System;
using System.Windows;
using VoicemeeterOsdProgram.Helpers;

namespace VoicemeeterOsdProgram.Core;

partial class OsdWindowManager
{
    private static void OnVoicemeeterTypeChange(object sender, VoicemeeterType t)
    {
        if (t == VoicemeeterType.None) return;

        m_isVmTypeChanging = true;
        try
        {
            m_WaitForVmTypeTimer.Stop();
            m_WaitForVmTypeTimer.Start();
        }
        catch
        {
            m_isVmTypeChanging = false;
            throw;
        }
    }

    private static void OnVoicemeeterLoad(object sender, EventArgs e)
    {
        var dis = Application.Current.Dispatcher;
        VoicemeeterApiClient.ProgramTypeChange += (_, type) => dis.Invoke(() => OnVoicemeeterTypeChange(null, type));
        VoicemeeterApiClient.NewParameters += (_, _) => dis.Invoke(UpdateOsd);
        VoicemeeterApiClient.SessionRecovered += (_, type) => dis.Invoke(() => OnApiSessionRecovered(type));
        VoicemeeterApiClient.VoicemeeterTurnedOff += (_, _) => dis.Invoke(OnVoicemeeterTurnedOff);
        VoicemeeterApiClient.VoicemeeterTurnedOn += (_, _) => dis.Invoke(OnVoicemeeterTurnedOn);

        var type = VoicemeeterApiClient.ProgramType;
        if (type == VoicemeeterType.None)
        {
            VoicemeeterApiClient.VoicemeeterTurnedOn += OnLateVmStart;
            return;
        }

        RefillOsd(type);
    }

    private static void OnApiSessionRecovered(VoicemeeterType type)
    {
        RuntimeStateTrace.Write($"OSD rebuilding parameter bindings after API session recovery type={type}");
        RefillOsd(type);
    }

    private static void WaitForVmTypeTimerTick(object sender, EventArgs e)
    {
        m_WaitForVmTypeTimer.Stop();
        try
        {
            RefillOsd(VoicemeeterApiClient.ProgramType);
        }
        finally
        {
            m_isVmTypeChanging = false;
        }
    }

    private static void WaitForVmTimerTick(object sender, EventArgs e)
    {
        m_WaitForVmStartedTimer.Stop();
        m_isVmStarting = false;
    }

    private static void OnVoicemeeterTurnedOn()
    {
        // workaround to prevent showing bugged parameters after Voicemeeter launch
        m_isVmStarting = true;
        try
        {
            m_WaitForVmStartedTimer.Stop();
            m_WaitForVmStartedTimer.Start();
        }
        catch
        {
            m_isVmStarting = false;
            throw;
        }
    }

    private static void OnVoicemeeterTurnedOff()
    {
        // workaround to prevent showing bugged parameters after Voicemeeter shut down
        m_changingOsdContent = true;
        try
        {
            Hide(0);
        }
        finally
        {
            m_changingOsdContent = false;
        }
    }

    private static void OnLateVmStart(object sender, EventArgs e)
    {
        VoicemeeterApiClient.VoicemeeterTurnedOn -= OnLateVmStart;
        var type = VoicemeeterApiClient.ProgramType;
        Application.Current.Dispatcher.Invoke(() => RefillOsd(type));
    }

    private static void OnMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        IsMouseEntered = true;
        RuntimeStateTrace.Write("OSD mouse-entered=true");
        m_displayDurationTimer.Stop();
    }

    private static void OnMouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        IsMouseEntered = false;
        RuntimeStateTrace.Write("OSD mouse-entered=false");
        if (IsShown)
        {
            ResetShowTimer();
        }
    }

    private static void OnCloseButtonClick(object sender, RoutedEventArgs e)
    {
        if (!IsShown) return;

        Hide(75);
    }
}
