using VoicemeeterOsdProgram.Core;
using Xunit;

namespace VoicemeeterFancyOsd.RegressionTests;

public sealed class VoicemeeterRecoveryPolicyTests
{
    [Fact]
    public void HealthCheck_RequiresThreeConsecutiveFailuresBeforeUnavailable()
    {
        VoicemeeterRecoveryPolicy policy = new();

        Assert.Equal(HealthCheckDecision.FirstFailure, policy.ReportHealthCheck(false));
        Assert.Equal(HealthCheckDecision.TransientFailure, policy.ReportHealthCheck(false));
        Assert.Equal(HealthCheckDecision.MarkUnavailable, policy.ReportHealthCheck(false));
        Assert.Equal(HealthCheckDecision.Unavailable, policy.ReportHealthCheck(false));

        Assert.Equal(HealthCheckDecision.Recovered, policy.ReportHealthCheck(true));
        Assert.Equal(4, policy.LastRecoveredHealthFailureCount);
        Assert.Equal(0, policy.ConsecutiveHealthFailures);
    }

    [Fact]
    public void HealthCheck_SingleTransientFailureRecoversWithoutUnavailableState()
    {
        VoicemeeterRecoveryPolicy policy = new();

        Assert.Equal(HealthCheckDecision.FirstFailure, policy.ReportHealthCheck(false));
        Assert.Equal(HealthCheckDecision.Recovered, policy.ReportHealthCheck(true));
        Assert.Equal(1, policy.LastRecoveredHealthFailureCount);
    }

    [Fact]
    public void DirtyCheck_WaitsBeforeRecoveryAndThenAppliesCooldown()
    {
        VoicemeeterRecoveryPolicy policy = new();
        const long start = 10_000;

        Assert.Equal(DirtyCheckDecision.Error, policy.ReportDirtyCheck(-2, start));
        Assert.Equal(DirtyCheckDecision.Error, policy.ReportDirtyCheck(-2, start + 999));
        Assert.Equal(DirtyCheckDecision.AttemptRecovery, policy.ReportDirtyCheck(-2, start + 1000));
        Assert.Equal(DirtyCheckDecision.Error, policy.ReportDirtyCheck(-2, start + 5999));
        Assert.Equal(DirtyCheckDecision.AttemptRecovery, policy.ReportDirtyCheck(-2, start + 6000));
    }

    [Fact]
    public void DirtyCheck_SuccessClearsErrorState()
    {
        VoicemeeterRecoveryPolicy policy = new();
        const long start = 20_000;

        Assert.Equal(DirtyCheckDecision.Error, policy.ReportDirtyCheck(-1, start));
        Assert.Equal(DirtyCheckDecision.Recovered, policy.ReportDirtyCheck(0, start + 100));
        Assert.Equal(1, policy.LastRecoveredDirtyErrorCount);
        Assert.Equal(0, policy.DirtyErrorCount);
        Assert.Equal(DirtyCheckDecision.Healthy, policy.ReportDirtyCheck(0, start + 200));
    }
}
