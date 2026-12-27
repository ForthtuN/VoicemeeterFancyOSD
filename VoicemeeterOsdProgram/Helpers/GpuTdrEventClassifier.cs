using System;

namespace VoicemeeterOsdProgram.Helpers;

internal static class GpuTdrEventClassifier
{
    public static bool IsRelevantEvent(int eventId) => eventId is 13 or 14 or 153;

    public static bool IsRecoveryCompleted(int eventId, string data)
    {
        return eventId == 153 &&
            data?.IndexOf("Restarting TDR occurred", StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
