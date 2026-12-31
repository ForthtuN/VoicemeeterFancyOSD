using System.Diagnostics;
using System.Net;
using System.Net.Http;
using VoicemeeterOsdProgram.Helpers;
using VoicemeeterOsdProgram.Updater;
using Xunit;

namespace RegressionTests;

public class PresenterRecoveryTests
{
    [Fact]
    public void QueuedHideInheritsTheBlockedFrameDeadline()
    {
        var deadline = new PresenterWriteDeadline();
        var frame = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hide = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        long second = Stopwatch.Frequency;
        deadline.Track(frame.Task, 0, queuedBehindPending: false);
        Assert.False(deadline.IsExpired(frame.Task, second));
        deadline.Track(hide.Task, second, queuedBehindPending: true);
        Assert.False(deadline.Owns(frame.Task));
        Assert.False(deadline.IsExpired(hide.Task, second));
        Assert.True(deadline.IsExpired(hide.Task, 2 * second));
    }

    [Fact]
    public void CompletedWriteAndRetiredOwnerCannotExpireNewWrite()
    {
        var deadline = new PresenterWriteDeadline();
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var next = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        long second = Stopwatch.Frequency;
        deadline.Track(first.Task, 0, false);
        first.SetResult();
        Assert.False(deadline.IsExpired(first.Task, 10 * second));
        deadline.Track(next.Task, 10 * second, true);
        Assert.False(deadline.IsExpired(first.Task, 20 * second));
        Assert.False(deadline.IsExpired(next.Task, 11 * second));
        Assert.True(deadline.IsExpired(next.Task, 12 * second));
        deadline.Reset();
        Assert.False(deadline.IsExpired(next.Task, 20 * second));
    }

    [Fact]
    public void StartupDisplayInvalidationDefersUntilStartupAndResetFinish()
    {
        Assert.True(PresenterRecoveryPolicy.ShouldRestoreDisplay(true, false, true, true));
        Assert.True(PresenterRecoveryPolicy.ShouldRestoreDisplay(true, true, false, true));
        Assert.False(PresenterRecoveryPolicy.ShouldRestoreDisplay(true, false, true, false));
        Assert.False(PresenterRecoveryPolicy.ShouldRestoreDisplay(false, true, true, true));
        Assert.False(PresenterRecoveryPolicy.CanRunRestore(true, false, false));
        Assert.False(PresenterRecoveryPolicy.CanRunRestore(false, true, false));
        Assert.False(PresenterRecoveryPolicy.CanRunRestore(false, false, true));
        Assert.True(PresenterRecoveryPolicy.CanRunRestore(false, false, false));
    }
}

public class ReleaseClientTests
{
    private sealed class BlockingHandler : HttpMessageHandler
    {
        internal TaskCompletionSource<Uri> Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Entered.TrySetResult(request.RequestUri);
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            throw new InvalidOperationException("Request should have been canceled");
        }
    }

    [Fact]
    public async Task PendingReleaseRequestObservesAttemptCancellationAndTargetsOnlyOurStableEndpoint()
    {
        var handler = new BlockingHandler();
        using var client = new HttpClient(handler);
        using var cancel = new CancellationTokenSource();
        var request = ReleaseClient.GetLatestStableAsync(client, cancel.Token);
        var uri = await handler.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("https://api.github.com/repos/ForthtuN/VoicemeeterFancyOSD/releases/latest", uri.AbsoluteUri);
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    private sealed class ReleaseHandler(bool prerelease) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.Equal(ReleaseClient.LatestStableUrl, request.RequestUri.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"tag_name\":\"v1.2.2.6\",\"prerelease\":" + (prerelease ? "true" : "false") + ",\"assets\":[]}", System.Text.Encoding.UTF8, "application/json")
            });
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StableReleasesAreAcceptedAndPrereleasesAreRejected(bool prerelease)
    {
        using var client = new HttpClient(new ReleaseHandler(prerelease));
        var release = await ReleaseClient.GetLatestStableAsync(client, CancellationToken.None);
        if (prerelease) Assert.Null(release);
        else Assert.Equal("v1.2.2.6", release.TagName);
    }
}
