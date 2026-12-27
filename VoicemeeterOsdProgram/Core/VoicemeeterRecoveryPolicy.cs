namespace VoicemeeterOsdProgram.Core;

internal enum HealthCheckDecision
{
    Healthy,
    FirstFailure,
    TransientFailure,
    MarkUnavailable,
    Unavailable,
    Recovered
}

internal enum DirtyCheckDecision
{
    Healthy,
    Error,
    AttemptRecovery,
    Recovered
}

internal sealed class VoicemeeterRecoveryPolicy
{
    internal const int HealthCheckFailureThreshold = 3;
    internal const int DirtyErrorRecoveryDelayMs = 1000;
    internal const int DirtyErrorRecoveryCooldownMs = 5000;

    private long dirtyErrorStartedTickCount;
    private long nextDirtyRecoveryTickCount;

    public int ConsecutiveHealthFailures { get; private set; }
    public int LastRecoveredHealthFailureCount { get; private set; }
    public int DirtyErrorCount { get; private set; }
    public int LastRecoveredDirtyErrorCount { get; private set; }

    public HealthCheckDecision ReportHealthCheck(bool success)
    {
        if (success)
        {
            if (ConsecutiveHealthFailures == 0)
            {
                return HealthCheckDecision.Healthy;
            }

            LastRecoveredHealthFailureCount = ConsecutiveHealthFailures;
            ConsecutiveHealthFailures = 0;
            return HealthCheckDecision.Recovered;
        }

        ConsecutiveHealthFailures++;
        return ConsecutiveHealthFailures switch
        {
            1 => HealthCheckDecision.FirstFailure,
            < HealthCheckFailureThreshold => HealthCheckDecision.TransientFailure,
            HealthCheckFailureThreshold => HealthCheckDecision.MarkUnavailable,
            _ => HealthCheckDecision.Unavailable
        };
    }

    public DirtyCheckDecision ReportDirtyCheck(int result, long now)
    {
        if (result >= 0)
        {
            if (DirtyErrorCount == 0)
            {
                return DirtyCheckDecision.Healthy;
            }

            LastRecoveredDirtyErrorCount = DirtyErrorCount;
            ResetDirtyErrors();
            return DirtyCheckDecision.Recovered;
        }

        if (DirtyErrorCount == 0)
        {
            dirtyErrorStartedTickCount = now;
        }
        DirtyErrorCount++;

        if (now - dirtyErrorStartedTickCount < DirtyErrorRecoveryDelayMs ||
            now < nextDirtyRecoveryTickCount)
        {
            return DirtyCheckDecision.Error;
        }

        nextDirtyRecoveryTickCount = now + DirtyErrorRecoveryCooldownMs;
        return DirtyCheckDecision.AttemptRecovery;
    }

    public void ResetDirtyErrors()
    {
        DirtyErrorCount = 0;
        dirtyErrorStartedTickCount = 0;
        nextDirtyRecoveryTickCount = 0;
    }
}
