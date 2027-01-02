namespace Markwardt.Portal.Dev.Tests;

public sealed class VersionsTests
{
    private readonly Versions versions = new(TimeProvider.System);

    [Fact]
    public async Task OnlyTheGroupsWithATopicRaisedHaveChanged()
    {
        long before = versions.Current;

        versions.Raise(["b", "d"]);

        (long version, IReadOnlyList<int> changed) = await versions.Wait(before, [["a"], ["b"], ["c", "d"]], TimeSpan.Zero);
        Assert.Equal([1, 2], changed);
        Assert.Equal(before + 1, version);
        Assert.Empty((await versions.Wait(version, [["a"], ["b"], ["c", "d"]], TimeSpan.Zero)).Changed);
    }

    [Fact]
    public async Task WhatDoesNotConcernAPageDoesNotWakeIt()
    {
        long before = versions.Current;
        Task<(long Version, IReadOnlyList<int> Changed)> waiting = versions.Wait(before, [["mine"]], TimeSpan.FromMinutes(1));

        versions.Raise(["other"]);
        Assert.NotSame(waiting, await Task.WhenAny(waiting, Task.Delay(100)));

        versions.Raise(["mine"]);
        (long version, IReadOnlyList<int> changed) = await waiting;
        Assert.Equal((before + 2, 0), (version, Assert.Single(changed)));
    }

    [Fact]
    public async Task EverythingHasChangedForWhoeverSawNothingYetOrWhenAllIsReadAgain()
    {
        Assert.Equal([0, 1], (await versions.Wait(0, [["a"], []], TimeSpan.Zero)).Changed);
        long before = versions.Current;

        versions.Raise();

        Assert.Equal([0, 1], (await versions.Wait(before, [["a"], ["b"]], TimeSpan.Zero)).Changed);
    }
}
