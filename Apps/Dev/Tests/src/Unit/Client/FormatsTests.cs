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

    [Theory]
    [InlineData(300, 0)]
    [InlineData(400, 0)]
    [InlineData(150, 50)]
    [InlineData(1, 99)]
    [InlineData(0, 100)]
    [InlineData(-10, 100)]
    public void HowFarAUsageWindowIsComesFromWhenItResets(int minutesLeft, int passed)
    {
        UsageWindow window = new() { Name = "Session", Percent = 10, Resets = now.AddMinutes(minutesLeft), Length = TimeSpan.FromHours(5) };

        Assert.Equal(passed, window.Passed(now));
    }

    [Theory]
    [InlineData(4500, "3d 3h")]
    [InlineData(130, "2h 10m")]
    [InlineData(45, "45m")]
    [InlineData(-5, "0m")]
    public void TheTimeLeftOfAUsageWindowIsSaidShortly(int minutes, string said)
    {
        DateTimeOffset now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

        Assert.Equal(said, new UsageWindow { Name = "Week", Percent = 1, Resets = now.AddMinutes(minutes) }.Left(now));
        Assert.Null(new UsageWindow { Name = "Week", Percent = 1 }.Left(now));
    }

    [Fact]
    public void AUsageWindowOfUnknownEndOrLengthSaysNothingOfTheTimePassed()
    {
        UsageWindow window = new() { Name = "Week", Percent = 10 };

        Assert.Null((window with { Length = TimeSpan.FromDays(7) }).Passed(now));
        Assert.Null((window with { Resets = now.AddDays(1) }).Passed(now));
        Assert.Null((window with { Resets = now.AddDays(1), Length = TimeSpan.Zero }).Passed(now));
    }

    [Fact]
    public void AnEnginesLimitsAreSaidInWhatItCounts()
    {
        EngineInfo engine = new() { Id = "e", Name = "Mine", Provider = ProviderKind.Claude, LimitTokens = 5 };

        Assert.Null(engine.Limits);
        Assert.Equal("Limit 90% · Shared 60%", (engine with { LimitPercent = 90, SharedPercent = 60 }).Limits);
        Assert.Equal("Limit 5 tokens per 24 h", (engine with { UsesApiKey = true }).Limits);
        Assert.Equal("Shared 2,000 tokens per 24 h", (engine with { Provider = ProviderKind.Local, LimitTokens = null, SharedTokens = 2000 }).Limits);
    }

    [Fact]
    public void WhatNeedsSomeoneComesBeforeWhatIsOver()
    {
        ChangeState[] states = [.. Enum.GetValues<ChangeState>().OrderBy(state => state.Rank)];

        Assert.Equal([ChangeState.Failed, ChangeState.Paused, ChangeState.Ready], states[..3]);
        Assert.All(states[^3..], state => Assert.True(state.IsOver));
        Assert.All(states[..^3], state => Assert.False(state.IsOver));
    }

    [Theory]
    [InlineData("gpt-image-2", "GPT Image 2")]
    [InlineData("gpt-image-2.6-flare", "GPT Image 2.6 Flare")]
    [InlineData("gpt-image-2-2026-04-21", "GPT Image 2-2026-04-21")]
    [InlineData("v1-5-pruned", "v1-5-pruned")]
    public void ImageModelsOfOpenAiAreNamedAsItWritesThemAndOthersAsTheyAre(string model, string shown)
        => Assert.Equal(shown, model.AsImageModel);

    [Theory]
    [InlineData(false, null, null, "Automatic", null)]
    [InlineData(false, "gpt-image-2", "gpt-image-2", "GPT Image 2", null)]
    [InlineData(false, "gpt-image-2", null, "Fast GPT Image 2 · Strong Automatic", null)]
    [InlineData(true, null, null, null, "Models Missing")]
    [InlineData(true, "xl", null, "Fast xl · Strong Missing", "Models Missing")]
    [InlineData(true, "xl", "xl", "xl", null)]
    public void AnImageEngineShowsItsModelsAndWhatItLacks(bool isLocal, string? fast, string? strong, string? models, string? lack)
    {
        ImageEngineInfo engine = new() { Id = "i", Name = "Images", IsLocal = isLocal, FastModel = fast, StrongModel = strong, HasKey = true };

        Assert.Equal((models, lack), (engine.Models, engine.Lack));
        Assert.Equal(isLocal ? lack : "Key Missing", (engine with { HasKey = false }).Lack);
    }
}
