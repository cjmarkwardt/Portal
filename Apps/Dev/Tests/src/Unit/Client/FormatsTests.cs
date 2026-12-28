namespace Markwardt.Portal.Dev.Tests;

public sealed class FormatsTests
{
    private readonly DateTimeOffset now = new(2026, 5, 20, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(20, "now")]
    [InlineData(-20, "now")]
    [InlineData(60 * 59, "59m ago")]
    [InlineData(60 * 60 * 5, "5h ago")]
    [InlineData(60 * 60 * 24 * 13, "13d ago")]
    public void TimesAreToldByHowLongAgoTheyWere(int seconds, string expected)
        => Assert.Equal(expected, now.AddSeconds(-seconds).Ago(now));

    [Theory]
    [InlineData(-20)]
    [InlineData(2)]
    public void FarTimesAreToldByTheirDate(int days)
    {
        DateTimeOffset time = now.AddDays(days);

        Assert.Equal(time.Shown, time.Ago(now));
    }

    [Fact]
    public void WhatNeedsSomeoneComesBeforeWhatIsOver()
    {
        ChangeState[] states = [.. Enum.GetValues<ChangeState>().OrderBy(state => state.Rank)];

        Assert.Equal([ChangeState.Failed, ChangeState.Paused, ChangeState.Ready], states[..3]);
        Assert.All(states[^3..], state => Assert.True(state.IsOver));
        Assert.All(states[..^3], state => Assert.False(state.IsOver));
    }
}
