namespace Markwardt.Portal.Dev.Tests;

public sealed class AgentDraftTests
{
    [Fact]
    public void ANewAgentStartsWithOneLevelThatIsItsDefault()
    {
        AgentDraft draft = AgentDraft.From(null);

        LevelDraft level = Assert.Single(draft.Levels);
        Assert.Equal(level.Id, draft.DefaultLevelId);
        Assert.Equal(32, level.Id.Length);
        Assert.Empty(draft.Id);
    }

    [Fact]
    public void WhatNamesNothingIsNotSaved()
    {
        AgentDraft draft = AgentDraft.From(null);
        draft.Name = " Daily ";
        draft.Levels[0].Groups.Add([new() { EngineId = "e", Model = "", Effort = "" }, new()]);
        draft.Levels[0].Groups.Add([new()]);
        draft.Levels[0].Groups.Add([new() { AgentId = "other", LevelId = "l" }]);
        draft.Levels[0].ImageQuality = "High";

        AgentInfo saved = draft.Saved();

        Assert.Equal("Daily", saved.Name);
        AgentLevel level = Assert.Single(saved.Levels);
        Assert.Equal([[new() { EngineId = "e" }], [new() { AgentId = "other", LevelId = "l" }]], level.Groups);
        Assert.Null(level.ImageQuality);
    }

    [Fact]
    public void RemovingTheDefaultLevelPassesTheDefaultOn()
    {
        AgentDraft draft = AgentDraft.From(new()
        {
            Id = "a",
            Name = "Daily",
            DefaultLevelId = "one",
            Levels = [new() { Id = "one", Name = "Quick" }, new() { Id = "two", Name = "Careful" }],
        });

        draft.Remove(draft.Levels[0]);

        Assert.Equal("two", draft.Saved().DefaultLevelId);
    }

    [Fact]
    public void ASavedLevelComesBackAsItWas()
    {
        AgentLevel level = new()
        {
            Id = "one",
            Name = "Quick",
            Groups = [[new() { EngineId = "e", Model = "opus 5.6", Effort = "high" }]],
            ImageEngineId = "i",
            ImageModel = "m",
            ImageQuality = "Draft",
        };

        AgentLevel saved = LevelDraft.From(level).Saved();

        Assert.Equal(level.Groups, saved.Groups);
        Assert.Equal(("i", "m", "Draft"), (saved.ImageEngineId, saved.ImageModel, saved.ImageQuality));
    }
}
