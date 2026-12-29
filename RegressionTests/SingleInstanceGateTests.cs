using System.Threading;
using VoicemeeterOsdProgram.Helpers;
using Xunit;

namespace RegressionTests;

public class SingleInstanceGateTests
{
    [Fact]
    public void AbandonedGateCanBeAcquiredAndReleased()
    {
        using var mutex = new Mutex();
        var owner = new Thread(() => mutex.WaitOne());
        owner.Start();
        Assert.True(owner.Join(TimeSpan.FromSeconds(5)));
        Assert.True(SingleInstanceGate.TryAcquire(mutex));
        mutex.ReleaseMutex();
    }

    [Fact]
    public void LiveOwnerPreventsDuplicateUntilRelease()
    {
        using var mutex = new Mutex();
        using var taken = new ManualResetEventSlim();
        using var finish = new ManualResetEventSlim();
        var owner = new Thread(() =>
        {
            mutex.WaitOne();
            taken.Set();
            try { finish.Wait(); }
            finally { mutex.ReleaseMutex(); }
        }) { IsBackground = true };
        owner.Start();
        try
        {
            Assert.True(taken.Wait(TimeSpan.FromSeconds(5)));
            Assert.False(SingleInstanceGate.TryAcquire(mutex));
        }
        finally
        {
            finish.Set();
            Assert.True(owner.Join(TimeSpan.FromSeconds(5)));
        }
        Assert.True(SingleInstanceGate.TryAcquire(mutex));
        mutex.ReleaseMutex();
    }
}
