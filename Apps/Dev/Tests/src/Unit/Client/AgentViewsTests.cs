namespace Markwardt.Portal.Dev.Tests;

public sealed class AgentViewsTests
{
    private readonly IReadOnlyList<AgentChoice> agents =
    [
        new() { Id = "daily", Name = "Daily", Usage = new() },
        new() { Id = "deep", Name = "Deep", Owner = new() { Id = "u", Name = "Ada" }, Usage = new() },
    ];

    [Fact]
    public void AnAgentIsNamedWithWhoseItIs()
    {
        Assert.Equal(("Daily", null), (agents.Named("daily"), agents.Named((string?)null)));
        Assert.Equal(("Daily", "Deep (Ada)"), (agents[0].Titled, agents[1].Titled));
    }

    [Fact]
    public void GroupsAreNamedInOrderAndSayWhatIsGone()
    {
        Assert.Equal("Daily, Deep then Not Available then Daily", agents.Named([["daily", "deep"], ["gone"], [], ["daily"]]));
        Assert.Equal("", agents.Named([]));
    }

    [Theory]
    [InlineData(true, false, null)]
    [InlineData(false, true, "At Limit")]
    [InlineData(false, false, "Unavailable")]
    public void AnAgentSaysWhyNothingIsAvailable(bool available, bool atLimit, string? notice)
        => Assert.Equal(notice, new AgentUsage { IsAvailable = available, IsAtLimit = atLimit }.Notice);

    [Fact]
    public void APausedAgentSaysSo()
        => Assert.Equal("Paused", new AgentUsage { IsPaused = true }.Notice);

    [Fact]
    public void AnAgentHeldByASecondaryLimitNamesIt()
        => Assert.Equal("Fable At Limit", new AgentUsage { IsAtLimit = true, LimitedBy = "Fable" }.Notice);

    [Fact]
    public void AnAgentMarksUseBehindItsFirstGroup()
    {
        AgentUsage usage = new() { Groups = [new() { Engines = [new() { IsInUse = true }] }, new() { Engines = [new()] }] };

        Assert.False(usage.IsInUseLater);
        Assert.True((usage with { Groups = [new() { Engines = [new()] }, new() { Engines = [new() { IsInUse = true }] }] }).IsInUseLater);
    }

    [Fact]
    public void TheModelsAreNamedByGroup()
    {
        AgentModel opus = new() { Provider = ProviderKind.Claude, Model = "opus 5.6", Effort = "high" };
        AgentUsage usage = new() { Groups = [new() { Models = [opus, opus, new() { Provider = ProviderKind.Codex }] }, new(), new() { Models = [new() { Provider = ProviderKind.Local, Model = "qwen" }] }] };

        Assert.Equal("Claude Opus 5.6 High, Codex then Local Qwen", usage.Models);
        Assert.Equal("", new AgentUsage().Models);
    }
}
