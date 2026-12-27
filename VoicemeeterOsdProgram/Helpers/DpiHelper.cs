using System;
using System.Runtime.InteropServices;
using System.Windows;
using static TopmostApp.Interop.NativeMethods;

namespace VoicemeeterOsdProgram.Helpers;

public static class DpiHelper
{
    [DllImport("Shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);

    public static void Init() { }

    // The application is per-monitor DPI aware. Query the effective DPI of the
    // target monitor in physical coordinates, without showing a dummy window.
    public static DpiScale GetDpiFromPoint(Point p)
    {
        var monitor = MonitorFromPoint(new POINTSTRUCT((int)p.X, (int)p.Y), MONITOR.DEFAULTTONEAREST);
        if (monitor != IntPtr.Zero && GetDpiForMonitor(monitor, 0, out var x, out var y) == 0 && x > 0 && y > 0)
            return new DpiScale(x / 96.0, y / 96.0);
        return new DpiScale(1, 1);
    }
}
