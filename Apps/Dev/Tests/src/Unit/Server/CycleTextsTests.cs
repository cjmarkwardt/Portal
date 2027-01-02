namespace Markwardt.Portal.Dev.Tests;

/// <summary>What a planner is told and how its answers are read.</summary>
public sealed class CycleTextsTests
{
    private readonly CycleTexts texts = new(Mock.Of<IBriefs>(), new Voices(Mock.Of<IPeople>()));

    private static SuiteState Suite(params ChangeData[] changes)
    {
        SuiteState suite = new("s", "/none");
        foreach (ChangeData change in changes)
        {
            suite.Changes.Add(change);
        }

        return suite;
    }

    [Theory]
    [InlineData("""{"changes":[{"title":"A","prompt":"Do a."}]}""", "A")]
    [InlineData("""{"changes":[{"title":"A","prompt":"Do a."},{"title":"B","prompt":"Do b."},{"title":"a","prompt":"Again."},{"title":"","prompt":"x"}]}""", "A,B")]
    [InlineData("""{"changes":[]}""", "")]
    [InlineData("""{"changes":[{"title":"A"}]}""", null)]
    [InlineData("""{"changes":"none"}""", null)]
    [InlineData("""{"picks":[]}""", null)]
    [InlineData("Nothing to do.", null)]
    [InlineData("", null)]
    public void PicksAreReadAndChecked(string answer, string? titles)
        => Assert.Equal(titles, texts.Picked(answer) is { } picked ? string.Join(',', picked.Select(pick => pick.Title)) : null);

    [Fact]
    public void ATitleIsOneShortLineThatNamesNobody()
    {
        string answer = JsonSerializer.Serialize(new { changes = new[] { new { title = $"Ask\n[[person:abc]] {new string('x', 200)}", prompt = "As [[person:abc]] said." } } });

        PickedChange picked = Assert.Single(texts.Picked(answer)!);

        Assert.StartsWith("Ask someone xxx", picked.Title, StringComparison.Ordinal);
        Assert.Equal((100, "As someone said."), (picked.Title.Length, picked.Prompt));
    }

    [Theory]
    [InlineData("""{"brief":" Only tests. ","picks":"- a"}""", "Only tests.", "- a")]
    [InlineData("""{"brief":""}""", "", null)]
    [InlineData("no notes", null, null)]
    public void NotesAreRead(string answer, string? brief, string? older)
        => Assert.Equal((brief, older), texts.Briefed(answer));

    [Fact]
    public void OnlySettledPicksBeforeTheLatestAreSummedUp()
    {
        ChangeData[] changes = [.. Enumerable.Range(1, 40).Select(number => new ChangeData { Id = $"c{number}", Number = number, State = number == 2 ? ChangeState.Ready : ChangeState.Merged })];
        CycleRunData run = new() { Id = "m", Picks = [.. changes.Select(change => new CyclePickData { ChangeId = change.Id, Number = change.Number, Title = "T" })] };
        run.Picks[0].IsFolded = true;

        Assert.Equal([3, 4, 5, 6, 7, 8, 9, 10], texts.Foldable(Suite(changes), run).Select(pick => pick.Number));
        run.Older = "- The first.";
        string known = texts.Known(Suite(changes), run);
        Assert.Contains("> - The first.", known, StringComparison.Ordinal);
        Assert.DoesNotContain("- #1 ", known, StringComparison.Ordinal);
        Assert.Contains("- #2 ", known, StringComparison.Ordinal);
    }

    [Fact]
    public void WhatBecameOfAPickIsSaidWithTheReason()
    {
        SuiteState suite = Suite(new ChangeData { Id = "a", State = ChangeState.Cancelled, CancelReason = "Not wanted." }, new ChangeData { Id = "b", State = ChangeState.Released });

        Assert.Equal(
            ["cancelled, because: Not wanted.", "merged", "deleted", "cancelled, then deleted, because: Twice."],
            ((CyclePickData[])[new() { ChangeId = "a" }, new() { ChangeId = "b" }, new() { ChangeId = "c" }, new() { ChangeId = "d", Outcome = "cancelled, then deleted", Reason = "Twice." }]).Select(pick => texts.Outcome(suite, pick)));
    }
}
