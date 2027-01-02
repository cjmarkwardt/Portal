namespace Markwardt.Portal.Dev.Tests;

public sealed class IsolationKeeperTests : IDisposable
{
    private readonly RunnerPaths paths = new(Directory.CreateTempSubdirectory("devk-").FullName);

    private readonly Mock<IIsolationState> isolation = new();

    private readonly Mock<ILocalWorker> worker = new();

    private readonly ManualTime time = new();

    private readonly ConfigStore configs;

    public IsolationKeeperTests()
    {
        configs = new(paths);
        Directory.CreateDirectory(paths.Worker);
        Directory.CreateDirectory(paths.Suites);
    }

    private IsolationKeeper Keeper => new(paths, configs, isolation.Object, worker.Object, time);

    public void Dispose()
        => Directory.Delete(paths.Root, true);

    [Fact]
    public async Task ItIsStoppedAtOnceAndRemovedTwoWeeksAfterTheLastEngine()
    {
        await configs.Change(_ => new() { Url = "https://dev.test" });
        IsolationKeeper keeper = Keeper;

        Assert.True(await keeper.Follow(true));
        Assert.False(await keeper.Follow(true));
        isolation.Verify(state => state.SetUp(It.IsAny<CancellationToken>()), Times.Once);

        await keeper.Follow(false);
        await keeper.Follow(false);
        Sent(isKept: true, 1);

        // The runner was started again in between.
        time.Pass(TimeSpan.FromDays(13));
        keeper = Keeper;
        await keeper.Follow(false);
        Sent(isKept: true, 1);
        Sent(isKept: false, 0);
        Assert.True(Directory.Exists(paths.Suites));

        time.Pass(TimeSpan.FromDays(2));
        await keeper.Follow(false);
        await keeper.Follow(false);
        Sent(isKept: false, 1);
        Assert.False(Directory.Exists(paths.Suites));
    }

    [Fact]
    public async Task AnEngineAddedAgainStartsTheTwoWeeksAnew()
    {
        await configs.Change(_ => new() { Url = "https://dev.test" });
        IsolationKeeper keeper = Keeper;
        await keeper.Follow(false);
        time.Pass(TimeSpan.FromDays(13));
        await keeper.Follow(true);
        await keeper.Follow(false);
        time.Pass(TimeSpan.FromDays(13));
        await keeper.Follow(false);

        Sent(isKept: true, 2);
        Sent(isKept: false, 0);
    }

    [Fact]
    public async Task WhatAnEarlierVersionKeptIsDroppedOnce()
    {
        await configs.Change(_ => new() { Url = "https://dev.test" });
        Directory.CreateDirectory(Path.Combine(paths.Root, "blobs"));
        LayoutUpgrade upgrade = new(paths, configs);

        await upgrade.SetAside();
        upgrade.Delete();
        Assert.Equal(["config.json", "worker"], Directory.GetFileSystemEntries(paths.Root).Select(Path.GetFileName).Order());

        Directory.CreateDirectory(paths.Suites);
        await upgrade.SetAside();
        Assert.True(Directory.Exists(paths.Suites));
    }

    private void Sent(bool isKept, int times)
        => worker.Verify(calls => calls.Send(new RemoveIsolation { IsKept = isKept }, It.IsAny<CancellationToken>()), Times.Exactly(times));
}
