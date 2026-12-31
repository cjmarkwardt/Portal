namespace Markwardt.Portal.Dev.Tests;

public sealed class CompactionTests
{
    private static async Task Later(Rig rig, double days)
    {
        rig.Time.Pass(TimeSpan.FromDays(days));
        await rig.Tick();
    }

    private static async Task<string> Over(Rig rig)
    {
        string id = await rig.Merged();
        await rig.Send("developer", new AddComment { ChangeId = id, Text = "Kept comment." });
        await rig.Send("developer", new SavePrompt { ChangeId = id, Text = "Left prepared." });
        return id;
    }

    [Fact]
    public async Task AMergedChangeIsCompactedAfterAMonth()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Merged();

        await Later(rig, 29);
        Assert.False((await rig.Change(id)).IsCompacted);
        await Later(rig, 2);

        ChangeView change = await rig.Change(id);
        Assert.True(change.IsCompacted);
        Assert.Empty(change.Thread);
        Assert.Empty(change.Prepared);
        Assert.Equal(ChangeState.Merged, change.Summary.State);
        Assert.NotNull(change.Report);
        Assert.Contains("Fix it.", await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Changes.Find(id)!.History), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACancelledOneIsTooAndItsDiscussionStays()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Report();
        await rig.Send("developer", new AddComment { ChangeId = id, Text = "Kept comment." });
        await rig.Send("developer", new CancelChange { ChangeId = id });

        await Later(rig, 31);

        ChangeView change = await rig.Change(id);
        Assert.True(change.IsCompacted);
        Assert.Empty(change.Prepared);
        Assert.Equal("Kept comment.", Assert.Single(change.Comments).Text);
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(30, 0)]
    [InlineData(10, 90)]
    public async Task TheSuiteOrElseTheProductSaysWhenAndEitherMaySayNever(int suite, int? product)
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new SaveSuiteSettings { SuiteId = rig.SuiteId, Name = "Suite", Visibility = Visibility.Private, Source = Source.Developers, CompactDays = suite, StatusMinutes = 5 });
        await rig.Send("owner", new SetProductAccess { ProductId = rig.ProductId, CompactDays = product });
        string id = await Over(rig);

        await Later(rig, 40);

        Assert.False((await rig.Change(id)).IsCompacted);
    }

    [Fact]
    public async Task ADeveloperKeepsOneWholeAndAReporterDoesNot()
    {
        await using Rig rig = await Rig.Create();
        string id = await Over(rig);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new SetKeepWhole { ChangeId = id, Keep = true }));
        await rig.Send("developer", new SetKeepWhole { ChangeId = id, Keep = true });

        await Later(rig, 40);

        ChangeView change = await rig.Change(id);
        Assert.Equal((true, false), (change.IsKept, change.IsCompacted));
        Assert.NotEmpty(change.Thread);
    }
}
