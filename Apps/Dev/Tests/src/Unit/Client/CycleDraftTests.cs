namespace Markwardt.Portal.Dev.Tests;

/// <summary>A mission's settings while they are edited.</summary>
public sealed class CycleDraftTests
{
    private readonly CycleInfo saved = new() { Id = "c", ProductId = "p", LineId = "l", Name = "Tidy", IntervalMinutes = 120, MaxRuns = 4, AgentIds = [["a", "b"], ["c"]] };

    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(90, 90, 1)]
    [InlineData(120, 2, 60)]
    [InlineData(2880, 2, 1440)]
    public void AnIntervalShowsInItsLargestUnit(int minutes, int every, int unit)
    {
        CycleDraft draft = new(saved with { IntervalMinutes = minutes });

        Assert.Equal((every, unit, minutes), (draft.Every!.Value, draft.Unit, draft.Info("p").IntervalMinutes));
    }

    [Fact]
    public void ItIsChangedOnlyWhileItDiffers()
    {
        CycleDraft draft = new(saved);
        Assert.False(draft.IsChanged);

        draft.AtOnce = 3;
        Assert.True(draft.IsChanged);
        draft.AtOnce = 1;
        Assert.False(draft.IsChanged);
        draft.Groups.RemoveAt(1);
        Assert.True(draft.IsChanged);
        Assert.Equal([["a", "b"]], draft.Info("p").AgentIds);
    }

    [Fact]
    public void WhatIsLeftEmptyIsUnlimitedOrUsual()
    {
        CycleDraft draft = new(saved) { AtOnce = null, MaxRuns = null, Every = null };

        CycleInfo info = draft.Info("q");

        Assert.Equal(("q", 1, null, 60), (info.ProductId, info.AtOnce, info.MaxRuns, info.IntervalMinutes));
    }

    [Theory]
    [InlineData(1, "minute")]
    [InlineData(45, "45 minutes")]
    [InlineData(60, "hour")]
    [InlineData(1440, "day")]
    [InlineData(4320, "3 days")]
    public void AnIntervalIsSaidInWords(int minutes, string said)
        => Assert.Equal(said, minutes.Span);
}
