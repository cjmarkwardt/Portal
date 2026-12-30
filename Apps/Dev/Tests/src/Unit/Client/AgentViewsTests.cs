namespace Markwardt.Portal.Dev.Tests;

public sealed class AgentViewsTests
{
    private readonly IReadOnlyList<AgentChoice> agents =
    [
        new()
        {
            Id = "daily",
            Name = "Daily",
            DefaultLevelId = "standard",
            Levels = [Level("quick", "Quick"), Level("standard", "Standard")],
        },
        new() { Id = "deep", Name = "Deep", Owner = new() { Id = "u", Name = "Ada" }, DefaultLevelId = "gone", Levels = [Level("only", "Only")] },
    ];

    [Fact]
    public void APickIsNamedByItsAgentAndLevel()
    {
        Assert.Equal("Daily · Quick", agents.Named(Pick("daily", "quick")));
        Assert.Null(agents.Named(Pick("daily", "only")));
        Assert.Null(agents.Named((AgentPick?)null));
    }

    [Fact]
    public void GroupsAreNamedInOrderWithoutWhatIsGone()
        => Assert.Equal("Daily · Quick, Deep · Only then Daily · Standard",
            agents.Named([[Pick("daily", "quick"), Pick("deep", "only")], [Pick("gone", "quick")], [Pick("daily", "standard")]]));

    [Fact]
    public void PickingAnAgentSelectsItsDefaultLevelOrItsFirst()
    {
        Assert.Equal(Pick("daily", "standard"), agents[0].DefaultPick);
        Assert.Equal(Pick("deep", "only"), agents[1].DefaultPick);
        Assert.Equal("Deep (Ada)", agents[1].Titled);
    }

    [Theory]
    [InlineData(true, false, null)]
    [InlineData(false, true, "At Limit")]
    [InlineData(false, false, "Unavailable")]
    public void ALevelSaysWhyNothingIsAvailable(bool available, bool atLimit, string? notice)
        => Assert.Equal(notice, new LevelUsage { LevelId = "l", IsAvailable = available, IsAtLimit = atLimit }.Notice);

    [Fact]
    public void ALevelHeldByASecondaryLimitNamesIt()
        => Assert.Equal("Fable At Limit", new LevelUsage { LevelId = "l", IsAtLimit = true, LimitedBy = "Fable" }.Notice);

    [Fact]
    public void ALevelMarksUseBehindItsFirstGroup()
    {
        LevelUsage usage = new() { LevelId = "l", Groups = [new() { Engines = [new() { IsInUse = true }] }, new() { Engines = [new()] }] };

        Assert.False(usage.IsInUseLater);
        Assert.True((usage with { Groups = [new() { Engines = [new()] }, new() { Engines = [new() { IsInUse = true }] }] }).IsInUseLater);
    }

    [Fact]
    public void AnOwnAgentIsOfferedWithTheUsageOfEachLevel()
    {
        AgentView view = new()
        {
            Agent = new() { Id = "a", Name = "Mine", DefaultLevelId = "l", Levels = [new() { Id = "l", Name = "Standard" }, new() { Id = "m", Name = "Careful" }] },
            Usage = [new() { LevelId = "l", IsAvailable = true }],
        };

        AgentChoice choice = view.Choice();

        Assert.Equal(["Standard", "Careful"], choice.Levels.Select(level => level.Name));
        Assert.True(choice.Levels[0].Usage.IsAvailable);
        Assert.Equal("m", choice.Levels[1].Usage.LevelId);
    }

    private static LevelChoice Level(string id, string name)
        => new() { Id = id, Name = name, Usage = new() { LevelId = id } };

    private AgentPick Pick(string agent, string level)
        => new() { AgentId = agent, LevelId = level };
}
