namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class SuiteDiskTests
{
    [Fact]
    public async Task WhatASuiteTakesIsCountedAtMostEveryTenMinutes()
    {
        await using WorkerFixture worker = await WorkerFixture.Start(false);
        Markwardt.Portal.Dev.Tests.ManualTime time = new();
        SuiteDisk disk = new(new HostMachine(new ProcessRunner()), time);
        string repositories = Path.Combine(worker.Suite.Location, "data", "repos");
        Directory.CreateDirectory(repositories);
        long before = (await disk.Measure(worker.Suite)).DiskBytes;
        await File.WriteAllBytesAsync(Path.Combine(repositories, "a"), RandomNumberGenerator.GetBytes(100_000));

        time.Pass(TimeSpan.FromMinutes(9));
        Assert.Equal(before, (await disk.Measure(worker.Suite)).DiskBytes);
        time.Pass(TimeSpan.FromMinutes(1));
        ResourceUse after = await disk.Measure(worker.Suite);

        Assert.InRange(after.DiskBytes, before + 100_000, before + 200_000);
        Assert.InRange(after.DiskParts.Single(part => part.Name.StartsWith("Repositories", StringComparison.Ordinal)).Bytes, 100_000, 200_000);
    }
}
