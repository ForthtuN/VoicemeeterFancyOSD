using System;
using System.IO;

namespace VoicemeeterOsdProgram.Helpers;

internal static class RuntimeStateTrace
{
    private const long MaxBytes = 512 * 1024;
    private static readonly object Sync = new();
    private static readonly string TraceDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "diagnostics");
    private static readonly string TracePath = Path.Combine(TraceDir, "runtime-state.log");
    private static readonly string PreviousTracePath = Path.Combine(TraceDir, "runtime-state.previous.log");

    public static void Write(string message)
    {
        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(TraceDir);

                if (File.Exists(TracePath) && new FileInfo(TracePath).Length >= MaxBytes)
                {
                    File.Delete(PreviousTracePath);
                    File.Move(TracePath, PreviousTracePath);
                }

                File.AppendAllText(
                    TracePath,
                    $"{DateTimeOffset.Now:O} | {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // Diagnostics must never affect the OSD runtime.
        }
    }
}
