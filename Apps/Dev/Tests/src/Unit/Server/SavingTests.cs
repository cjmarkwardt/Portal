namespace Markwardt.Portal.Dev.Tests;

/// <summary>What is in memory is what is stored, whichever way a record was reached.</summary>
public sealed class SavingTests
{
    [Fact]
    public async Task WhatWasOnlyLookedAtIsNotSavedWhichTheTestsNotice()
    {
        Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Store.Run(() => rig.Store.Suites.Single().Changes.Peek().Single(item => item.Id == change).Title = "Lost");

        await Assert.ThrowsAnyAsync<Xunit.Sdk.XunitException>(async () => await rig.DisposeAsync());
    }

    [Fact]
    public async Task WhatARequestAltersIsThereAfterARestart()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("owner", new SetTitle { ChangeId = change, Title = "Kept" });
        await rig.Restart();

        Assert.Equal("Kept", (await rig.Change(change)).Summary.Title);
    }

    [Fact]
    public async Task AFailedRequestLeavesNothingBehind()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        string title = (await rig.Change(change)).Summary.Title;

        await Assert.ThrowsAsync<DevException>(() => rig.Store.Run<bool>(() =>
        {
            SuiteState suite = rig.Store.Suites.Single();
            suite.Changes.Find(change)!.Title = "Half";
            suite.Changes.Add(new() { Id = "new", ProductId = rig.ProductId, Title = "Half", Number = 99 });
            throw new DevException("No.");
        }));

        Assert.Equal(title, (await rig.Change(change)).Summary.Title);
        Assert.Single((await rig.Send("owner", new ListChanges { SuiteId = rig.SuiteId })).Changes);
    }
}
