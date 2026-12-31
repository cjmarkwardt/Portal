namespace Markwardt.Portal.Tests.Unit;

public sealed class CodeLimitsTests
{
    private readonly FakeTime time = new();
    private readonly CodeLimits limits;

    public CodeLimitsTests()
    {
        Mock<IPortalAddresses> addresses = new();
        addresses.Setup(a => a.Hash(It.IsAny<IPAddress>())).Returns((IPAddress address) => address.ToString());
        limits = new(addresses.Object, time);
    }

    [Fact]
    public void NewCodesAreLimitedByAccountAndAddressTogetherThenEachAlone()
    {
        Assert.Equal(5, Enumerable.Range(0, 8).Count(_ => limits.TakeNew("kim", "10.0.0.1")));

        // Another address may still ask for the same account, until the account has had all of its day.
        Assert.Equal(15, Enumerable.Range(2, 8).Sum(n => Enumerable.Range(0, 5).Count(_ => limits.TakeNew("kim", $"10.0.0.{n}"))));

        // One address asking for many accounts stops too.
        Assert.Equal(20, Enumerable.Range(0, 30).Count(n => limits.TakeNew($"account{n}", "10.0.1.1")));
    }

    [Fact]
    public void WhatWasAskedIsForgottenWithTime()
    {
        for (int asked = 0; asked < 5; asked++)
        {
            Assert.True(limits.TakeNew("kim", "10.0.0.1"));
        }

        time.Advance(TimeSpan.FromMinutes(59));
        Assert.False(limits.TakeNew("kim", "10.0.0.1"));
        time.Advance(TimeSpan.FromMinutes(1));
        Assert.True(limits.TakeNew("kim", "10.0.0.1"));
    }

    [Fact]
    public void TriesAreLimitedByAddressAndByAccountAcrossAddresses()
    {
        Assert.Equal(30, Enumerable.Range(0, 40).Count(n => limits.TakeTry($"account{n}", "10.0.0.1")));
        Assert.Equal(50, Enumerable.Range(0, 80).Count(n => limits.TakeTry("kim", $"10.0.2.{n}")));
        time.Advance(TimeSpan.FromHours(24));
        Assert.True(limits.TakeTry("kim", "10.0.0.1"));
    }
}
