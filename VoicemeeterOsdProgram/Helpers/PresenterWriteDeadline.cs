using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace VoicemeeterOsdProgram.Helpers;

// One deadline for the oldest outstanding write in the presenter's current queue.
// A hide queued behind a blocked frame must not extend that frame's deadline.
internal sealed class PresenterWriteDeadline
{
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);
    private Task pending;
    private long started;

    internal void Track(Task write, long now, bool queuedBehindPending)
    {
        if (!queuedBehindPending || pending is null || pending.IsCompleted)
            started = now;
        pending = write;
    }

    internal bool Owns(Task write) => ReferenceEquals(pending, write);

    internal bool IsExpired(Task write, long now) =>
        Owns(write) && !write.IsCompleted && Stopwatch.GetElapsedTime(started, now) >= Timeout;

    internal void Reset()
    {
        pending = null;
        started = 0;
    }
}

internal static class PresenterRecoveryPolicy
{
    internal static bool ShouldRestoreDisplay(bool displayChange, bool presenting, bool starting, bool visible) =>
        displayChange && (presenting || starting) && visible;

    internal static bool CanRunRestore(bool starting, bool resetting, bool shuttingDown) =>
        !starting && !resetting && !shuttingDown;
}
