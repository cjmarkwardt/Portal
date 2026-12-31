namespace Markwardt.Portal.Dev.Worker.Tests;

/// <summary>What of a computer counts against its limits now.</summary>
public sealed class UseMeterTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("use-meter-").FullName;

    public void Dispose()
        => Directory.Delete(folder, true);

    [Fact]
    public async Task EachSuiteIsListedOnceAtItsFullestTheFullestFirst()
    {
        Mock<IMemoryGauge> memory = new();
        memory.Setup(item => item.Read(It.IsAny<CancellationToken>())).ReturnsAsync(new MemoryUse(5, 10));
        Mock<ISandbox> sandbox = new();
        sandbox.Setup(item => item.DiskUsed(It.IsAny<SuiteRef>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SuiteRef suite, CancellationToken _) => long.Parse(Path.GetFileName(suite.Location), CultureInfo.InvariantCulture));
        static SuiteRef Kept(string id, long bytes)
            => new() { Id = id, Location = $"/suites/{bytes}" };

        LocalUse use = await new UseMeter(memory.Object, sandbox.Object, null).Read([Kept("small", 3), Kept("large", 2), Kept("large", 9), Kept("empty", 0)]);

        Assert.Equal(5, use.MemoryBytes);
        Assert.Equal([("large", 9L), ("small", 3L)], use.Disks.Select(disk => (disk.SuiteId, disk.Bytes)));
    }

    [Fact]
    public void ProcessorTimeIsCountedForWhatAProgramStartedAndWhatThatStarted()
    {
        Stat(10, 1, "worker", 100, 100);
        Stat(11, 10, "a (b) c", 5, 6);
        Stat(12, 11, "child", 1, 2);
        Stat(13, 1, "other", 50, 50);

        Dictionary<int, long> times = new UseMeter(Mock.Of<IMemoryGauge>(), Mock.Of<ISandbox>(), null).Times(folder, 10);

        Assert.Equal([(11, 11L), (12, 3L)], times.OrderBy(process => process.Key).Select(process => (process.Key, process.Value)));
    }

    private void Stat(int id, int parent, string name, long user, long system)
    {
        string process = Directory.CreateDirectory(Path.Combine(folder, $"{id}")).FullName;
        File.WriteAllText(Path.Combine(process, "stat"), $"{id} ({name}) S {parent} 1 1 0 -1 0 0 0 0 0 {user} {system} 0 0 20 0 1 0 1 1 1");
    }
}
