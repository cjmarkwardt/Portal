namespace Markwardt.Portal.Dev.Tests;

public sealed class ChangeListTests
{
    [Fact]
    public async Task ChangesAreGivenAPageOfEachGroupAtATimeWithHowManyThereAre()
    {
        await using Rig rig = await Rig.Create();
        List<string> open = [];
        for (int index = 0; index < 5; index++)
        {
            open.Add(await rig.Discussed());
            rig.Time.Pass(TimeSpan.FromSeconds(1));
        }

        string cancelled = await rig.Discussed();
        await rig.Send("owner", new CancelChange { ChangeId = cancelled });
        ListChanges request = new() { SuiteId = rig.SuiteId, Groups = [new() { States = [ChangeState.Open], Take = 2 }, new() { States = [ChangeState.Ready, ChangeState.Cancelled], Take = 2 }] };

        ChangeList list = await rig.Send("owner", request);

        Assert.Equal([5, 1], list.Counts);
        Assert.Equal([cancelled, open[4], open[3]], list.Changes.Select(change => change.Id));
        Assert.Equal([1], (await rig.Send("owner", new ListChanges { SuiteId = rig.SuiteId, Text = "#2", Groups = [new() { Take = 50 }] })).Counts);
        Assert.Equal(6, (await rig.Send("owner", new ListChanges { SuiteId = rig.SuiteId })).Changes.Count);
        Assert.Equal((ChangeState.Open, 5), (await rig.Send("owner", new GetProduct { ProductId = rig.ProductId })).Unfinished.Select(count => (count.State, count.Count)).Single());
    }
}
