using System.Threading;

namespace VoicemeeterOsdProgram.Helpers;

internal static class SingleInstanceGate
{
    internal static bool TryAcquire(Mutex mutex)
    {
        try { return mutex.WaitOne(0); }
        catch (AbandonedMutexException)
        {
            // This mutex only prevents duplicate instances; it protects no shared data.
            return true;
        }
    }
}
