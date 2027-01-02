namespace Markwardt.Portal.Dev.Tests;

public sealed class AgentDraftTests
{
    [Fact]
    public void WhatNamesNothingIsNotSaved()
    {
        AgentDraft draft = AgentDraft.From(null);
        draft.Name = " Daily ";
        draft.Groups.Add([new() { EngineId = "e", Model = "", Effort = "" }, new()]);
        draft.Groups.Add([new()]);
        draft.Groups.Add([new() { AgentId = "other" }]);
        (draft.ImageQuality, draft.EditsImages) = ("High", true);
        draft.Helpers.AddRange([new() { AgentId = "other", Purpose = " Reviews " }, new() { Purpose = "Nothing" }]);

        AgentInfo saved = draft.Saved();

        Assert.Equal(("", "Daily"), (saved.Id, saved.Name));
        Assert.Equal([[new() { EngineId = "e" }], [new() { AgentId = "other" }]], saved.Groups);
        Assert.Equal((null, false), (saved.ImageQuality, saved.EditsImages));
        Assert.Equal([new() { AgentId = "other", Purpose = "Reviews" }], saved.Helpers);
    }

    [Fact]
    public void ASavedAgentComesBackAsItWas()
    {
        AgentInfo agent = Full("Daily");

        AgentInfo saved = AgentDraft.From(agent).Saved();

        Assert.Equal(agent.Groups, saved.Groups);
        Assert.Equal(agent.Helpers, saved.Helpers);
        Assert.Equal(agent with { Groups = [], Helpers = [] }, saved with { Groups = [], Helpers = [] });
    }

    [Theory]
    [InlineData("Daily", "Daily Copy")]
    [InlineData("12345678901234567890123456789012345678901234567890123456789012345678901234567890", "123456789012345678901234567890123456789012345678901234567890123456789012345 Copy")]
    public void ADuplicateIsANewAgentSetUpTheSame(string name, string expected)
    {
        AgentInfo agent = Full(name);

        AgentInfo saved = AgentDraft.From(agent.Duplicate()).Saved();

        Assert.Equal(("", expected), (saved.Id, saved.Name));
        Assert.Equal(agent.Groups, saved.Groups);
        Assert.Equal(agent.Helpers, saved.Helpers);
        Assert.Equal(agent with { Groups = [], Helpers = [] }, saved with { Id = agent.Id, Name = agent.Name, Groups = [], Helpers = [] });
    }

    private static AgentInfo Full(string name)
        => new()
        {
            Id = "a",
            Name = name,
            Groups = [[new() { EngineId = "e", Model = "opus 5.6", Effort = "high" }], [new() { AgentId = "b" }]],
            ImageEngineId = "i",
            ImageQuality = "Draft",
            EditsImages = true,
            MaxSessions = 3,
            Helpers = [new() { AgentId = "b", Purpose = "Reviews" }],
            HelpsItself = true,
        };
}
