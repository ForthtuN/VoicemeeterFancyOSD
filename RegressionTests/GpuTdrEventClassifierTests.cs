using VoicemeeterOsdProgram.Helpers;
using Xunit;

namespace VoicemeeterFancyOsd.RegressionTests;

public sealed class GpuTdrEventClassifierTests
{
    [Theory]
    [InlineData(13, true)]
    [InlineData(14, true)]
    [InlineData(153, true)]
    [InlineData(4101, false)]
    public void RelevantEventIds_AreRestrictedToNvlddmkmDiagnostics(int eventId, bool expected)
    {
        Assert.Equal(expected, GpuTdrEventClassifier.IsRelevantEvent(eventId));
    }

    [Theory]
    [InlineData(153, "Restarting TDR occurred on GPUID:100", true)]
    [InlineData(153, "restarting tdr occurred on gpuid:100", true)]
    [InlineData(153, "Reset TDR occurred on GPUID:100", false)]
    [InlineData(153, "GpuRcReset TDR occurred on GPUID:100", false)]
    [InlineData(14, "Restarting TDR occurred on GPUID:100", false)]
    public void RecoveryComplete_OnlyMatchesFinalRestartSignal(int eventId, string data, bool expected)
    {
        Assert.Equal(expected, GpuTdrEventClassifier.IsRecoveryCompleted(eventId, data));
    }
}
