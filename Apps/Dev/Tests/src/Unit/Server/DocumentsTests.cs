namespace Markwardt.Portal.Dev.Tests;

/// <summary>Only the records used are compared, and none that may have been altered is missed.</summary>
public sealed class DocumentsTests
{
    private readonly Documents<LineData> lines = new("line", item => item.Id);

    public DocumentsTests()
    {
        foreach (string id in (string[])["a", "b", "c"])
        {
            lines.Load(id, $$"""{"id":"{{id}}","productId":"p","major":1,"older":true}""");
        }

        // What an older version wrote is written anew once.
        Assert.Equal(3, lines.Changes().Count);
        lines.Settle(lines.Changes());
    }

    [Fact]
    public void WhatIsHandedOutInAnyWayIsSavedOnceAltered()
    {
        Action[] alterations =
        [
            () => lines.Find("a")!.Major = 2,
            () => lines.FirstOrDefault(line => line.Id == "a")!.Major = 3,
            () => lines.Where(line => line.Id == "a").Single().Major = 4,
            () => lines.First(line => line.Id == "a").Major = 5,
            () => lines.ToList().Single(line => line.Id == "a").Major = 6,
            () => lines.Select(line => line).OrderBy(line => line.Id).First().Major = 7,
            () => lines.Any(line => line.Id == "a" && lines.Find("a")!.Major++ > 0),
        ];

        foreach (Action alter in alterations)
        {
            alter();
            IReadOnlyList<DocumentWrite> writes = lines.Changes();
            Assert.Equal("a", Assert.Single(writes).Id);
            lines.Settle(writes);
            Assert.Empty(lines.Changes());
        }
    }

    [Fact]
    public void OneAlteredLongAfterItWasFoundIsSaved()
    {
        LineData line = lines.Find("b")!;
        Assert.Empty(lines.Changes());

        // Not settled yet, as within one request.
        line.Major = 9;

        Assert.Equal("b", Assert.Single(lines.Changes()).Id);
    }

    [Fact]
    public void AddedReplacedAndRemovedOnesAreSaved()
    {
        lines.Add(new() { Id = "d", ProductId = "p" });
        lines.Add(new() { Id = "a", ProductId = "other" });
        lines.Remove("b");
        lines.Add(new() { Id = "e", ProductId = "p" });
        lines.Remove("e");

        IReadOnlyList<DocumentWrite> writes = lines.Changes();

        Assert.Equal([("a", true), ("b", false), ("d", true)], writes.Select(write => (write.Id, write.Json is not null)).Order());
        Assert.All(writes.Where(write => write.Id != "d"), write => Assert.NotNull(write.Before));
        lines.Settle(writes);
        Assert.Empty(lines.Changes());
        Assert.Null(lines.Find("b"));
    }

    [Fact]
    public void AConditionHandsOutOnlyWhatMeetsIt()
    {
        List<LineData> all = [.. lines.Peek()];

        Assert.True(lines.Any(line => line.Id == "b"));
        Assert.Equal(1, lines.Count(line => line.Id == "b"));
        Assert.Single(lines.Where(line => line.Id == "b"));

        // Altering what was only looked at breaks the rule, which shows here that it is not compared.
        all.ForEach(line => line.Major = 8);
        Assert.Equal("b", Assert.Single(lines.Changes()).Id);
    }

    [Fact]
    public void RollingBackPutsBackWhatWasAlteredAddedAndRemoved()
    {
        LineData untouched = lines.Peek().Single(line => line.Id == "c");
        lines.Find("a")!.Major = 2;
        lines.Remove("b");
        lines.Add(new() { Id = "d", ProductId = "p" });

        lines.Rollback();

        Assert.Equal([("a", 1), ("b", 1), ("c", 1)], lines.Peek().Select(line => (line.Id, line.Major)).Order());
        Assert.Same(untouched, lines.Find("c"));
        Assert.Empty(lines.Changes());
    }

    [Fact]
    public void WhatCouldNotBeStoredIsTriedAgain()
    {
        lines.Find("a")!.Major = 2;
        Assert.Single(lines.Changes());

        // Nothing was settled, as the write failed. Another use in between changes nothing about that.
        lines.Find("c");

        Assert.Equal("a", Assert.Single(lines.Changes()).Id);
    }
}
