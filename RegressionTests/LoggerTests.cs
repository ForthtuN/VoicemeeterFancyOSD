using AtgDev.Utils;
using Xunit;

namespace VoicemeeterFancyOsd.RegressionTests;

public sealed class LoggerTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), $"vmfosd-logger-tests-{Guid.NewGuid():N}");

    [Fact]
    public async Task Logger_DrainsConcurrentWritersBeforeDisposeCompletes()
    {
        Directory.CreateDirectory(root);
        Logger logger = new(root) { IsEnabled = true };

        const int writers = 8;
        const int messagesPerWriter = 100;
        Task[] tasks = Enumerable.Range(0, writers)
            .Select(writer => Task.Run(() =>
            {
                for (int i = 0; i < messagesPerWriter; i++)
                {
                    logger.Log($"writer={writer} message={i}");
                }
            }))
            .ToArray();

        await Task.WhenAll(tasks);
        await logger.DisposeAsync();

        string[] logFiles = Directory.GetFiles(root, "*.log", SearchOption.TopDirectoryOnly);
        Assert.Single(logFiles);
        Assert.Equal(writers * messagesPerWriter, File.ReadLines(logFiles[0]).Count());
    }

    [Fact]
    public void RetentionDoesNotThrowWhenLogDirectoryDisappears()
    {
        Directory.CreateDirectory(root);
        using Logger logger = new(root);
        Directory.Delete(root);
        logger.MaxLogFiles = 2;
        Assert.Equal(2u, logger.MaxLogFiles);
    }

    [Fact]
    public void RetentionStillRemovesOldestFiles()
    {
        Directory.CreateDirectory(root);
        string oldest = Path.Combine(root, "old.log");
        string newest = Path.Combine(root, "new.log");
        File.WriteAllText(oldest, "old");
        File.WriteAllText(newest, "new");
        File.SetLastWriteTimeUtc(oldest, DateTime.UtcNow.AddDays(-1));
        using Logger logger = new(root) { MaxLogFiles = 1 };
        Assert.False(File.Exists(oldest));
        Assert.True(File.Exists(newest));
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }
}
