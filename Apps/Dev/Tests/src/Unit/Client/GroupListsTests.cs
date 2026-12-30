namespace Markwardt.Portal.Dev.Tests;

public sealed class GroupListsTests
{
    private readonly List<List<string>> groups = [["a", "b"], ["c"]];

    [Fact]
    public void AnItemMovesWithinItsGroup()
    {
        groups.Move(0, 1, -1);

        Assert.Equal([["b", "a"], ["c"]], groups);
    }

    [Fact]
    public void AnItemMovesIntoTheGroupBesideItAndAnEmptyGroupGoes()
    {
        groups.Move(0, 1, 1);

        Assert.Equal([["a"], ["b", "c"]], groups);

        groups.Move(0, 0, 1);

        Assert.Equal([["a", "b", "c"]], groups);
    }

    [Fact]
    public void AnItemAtEitherEndStays()
    {
        groups.Move(0, 0, -1);
        groups.Move(1, 0, 1);

        Assert.Equal([["a", "b"], ["c"]], groups);
    }

    [Fact]
    public void RemovingTheLastItemRemovesItsGroup()
    {
        groups.Drop(1, 0);

        Assert.Equal([["a", "b"]], groups);
    }

    [Fact]
    public void PicksAreSavedWithoutRowsThatNameNothing()
    {
        IReadOnlyList<IReadOnlyList<AgentPick>> picks = [[new() { AgentId = "a", LevelId = "l" }]];
        List<List<TargetDraft>> drafts = picks.Drafts();
        drafts.Add([new()]);

        Assert.Equal(picks, drafts.Picks());
    }
}
