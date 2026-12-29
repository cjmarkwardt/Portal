namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class UsageResetsTests
{
    private readonly Mock<IProviderCli> cli = new();

    private readonly Mock<TimeProvider> time = new();

    public UsageResetsTests()
    {
        cli.Setup(item => item.Find("claude")).Returns("claude");
        time.Setup(clock => clock.GetUtcNow()).Returns(new DateTimeOffset(2026, 12, 28, 18, 0, 0, TimeSpan.Zero));
    }

    [Theory]
    [InlineData("22% used · day 3 of 7 · resets Jan 2, 2027, 1am (America/Chicago)", "2027-01-02T07:00:00Z")]
    [InlineData("0% used · resets Jan 2, 1am (America/Chicago)", "2027-01-02T07:00:00Z")]
    [InlineData("5% used · resets Dec 30, 3:40pm (UTC)", "2026-12-30T15:40:00Z")]
    [InlineData("5% used · resets 11pm (UTC)", "2026-12-28T23:00:00Z")]
    [InlineData("5% used · resets 9:30am (UTC)", "2026-12-29T09:30:00Z")]
    public async Task ReadsTheResetTimeClaudeReports(string report, string expected)
    {
        Reports($"Current week (all models): {report}\n");

        UsageWindow window = Assert.Single(await Fill(Window("Week")));

        Assert.Equal(DateTimeOffset.Parse(expected, CultureInfo.InvariantCulture), window.Resets);
    }

    [Fact]
    public async Task GivesEachWindowItsOwnTime()
    {
        Reports("""
            You are currently using your subscription

            Current session: 3% used · resets 8pm (UTC)
            Current week (all models): 22% used · day 3 of 7 · resets Jan 2, 2027, 1am (UTC)
            Current week (Fable): 0% used · resets Jan 3, 2027, 1am (UTC)
            """);

        IReadOnlyList<UsageWindow> windows = await Fill(Window("Session"), Window("Week"), Window("Week (Fable)"), Window("Week (Other)"));

        Assert.Equal([28, 2, 3, null], windows.Select(window => window.Resets?.Day));
    }

    [Fact]
    public async Task AsksNothingWhenEveryTimeIsKnown()
    {
        UsageWindow known = Window("Week") with { Resets = DateTimeOffset.UnixEpoch };

        Assert.Equal([known], await Fill(known));
        cli.Verify(item => item.Run(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<TimeSpan>(), It.IsAny<IReadOnlyDictionary<string, string>?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task LeavesAWindowAsItIsWhenNoTimeIsFound()
    {
        Reports("Current week (all models): 22% used\nCurrent week (Fable): 0% used · resets Foo 40, 1am (UTC)");

        IReadOnlyList<UsageWindow> windows = await Fill(Window("Week"), Window("Week (Fable)"));

        Assert.All(windows, window => Assert.Null(window.Resets));
    }

    private UsageWindow Window(string name)
        => new() { Name = name, Percent = 1 };

    private void Reports(string output)
        => cli.Setup(item => item.Run("claude", It.IsAny<IReadOnlyList<string>>(), It.IsAny<TimeSpan>(), It.IsAny<IReadOnlyDictionary<string, string>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CliResult { Success = true, Output = output });

    private Task<IReadOnlyList<UsageWindow>> Fill(params UsageWindow[] windows)
        => new UsageResets(cli.Object, time.Object).Fill(windows);
}
