namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class BoundedCacheTests
{
    private readonly BoundedCache<string> cache = new(5, value => value.Length);

    private int made;

    [Fact]
    public async Task WhatWasUsedLongestAgoGoesFirst()
    {
        await Get("a", "12");
        await Get("b", "12");
        await Get("a", "12");
        Assert.Equal(2, made);

        await Get("c", "12");
        await Get("a", "12");
        Assert.Equal(3, made);
        await Get("b", "12");
        Assert.Equal(4, made);
    }

    [Fact]
    public async Task OneLargerThanTheRoomIsKeptUntilTheNext()
    {
        await Get("a", "1234567");
        await Get("a", "1234567");
        Assert.Equal(1, made);
        await Get("b", "1");
        await Get("a", "1234567");
        Assert.Equal(3, made);
    }

    [Fact]
    public async Task ThoseWhoAskAtOnceWaitForOneAndAFailureIsNotKept()
    {
        TaskCompletionSource<string> slow = new();
        Task<string> first = cache.Get("a", () => slow.Task);
        Task<string> second = Get("a", "own");
        slow.SetException(new InvalidOperationException());

        await Assert.ThrowsAsync<InvalidOperationException>(() => first);
        Assert.Equal("own", await second);

        slow = new();
        first = cache.Get("b", () => slow.Task);
        second = Get("b", "own");
        slow.SetResult("one");
        Assert.Equal(("one", "one"), (await first, await second));
        Assert.Equal(1, made);
    }

    private Task<string> Get(string key, string value)
        => cache.Get(key, () =>
        {
            made++;
            return Task.FromResult(value);
        });
}
