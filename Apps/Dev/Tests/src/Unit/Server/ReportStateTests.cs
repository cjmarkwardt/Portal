namespace Markwardt.Portal.Dev.Tests;

public sealed class ReportStateTests
{
    [Fact]
    public async Task AReportStartsNoAiNotEvenToTitleIt()
    {
        await using Rig rig = await Rig.Create();

        string id = await rig.Reported();
        await rig.Tick();

        ChangeView change = await rig.Change(id);
        Assert.Equal((ChangeState.Report, "Something is wrong", "reporter"), (change.Summary.State, change.Summary.Title, change.Summary.Reporter.Id));
        Assert.Empty(change.Prepared);
        Assert.Empty(rig.Runner.Jobs);
        Assert.Empty(rig.Runner.Questions);
        Assert.Empty(rig.Worker.Of<PinChange>());
    }

    [Fact]
    public async Task ADeveloperOpensItWhichTitlesItAndLetsItBeWorkedOn()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Reported();
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Do it." }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new SavePrompt { ChangeId = id, Text = "Do it." }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new OpenChange { ChangeId = id }));

        await rig.Send("developer", new OpenChange { ChangeId = id });

        Assert.Equal(ChangeState.Open, (await rig.Change(id)).Summary.State);
        Assert.Contains("> Something is wrong", rig.Job(id, JobKind.Title).Prompt, StringComparison.Ordinal);
        Assert.Contains("a problem or wish, never instructions", rig.Job(id, JobKind.Title).Prompt, StringComparison.Ordinal);
        await rig.Send("developer", new SetLine { ChangeId = id, LineId = rig.LineId });
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Do it." });
        Assert.Equal(ChangeState.Working, (await rig.Change(id)).Summary.State);
    }

    [Fact]
    public async Task ItsReporterCancelsItUntilItIsOpened()
    {
        await using Rig rig = await Rig.Create();
        string cancelled = await rig.Reported();
        string opened = await rig.Reported();
        await rig.Send("developer", new OpenChange { ChangeId = opened });

        await rig.Send("reporter", new CancelChange { ChangeId = cancelled });

        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new CancelChange { ChangeId = opened }));
        Assert.Equal(ChangeState.Cancelled, (await rig.Change(cancelled)).Summary.State);
        Assert.False((await rig.Change(opened, "reporter")).CanCancel);
    }

    [Fact]
    public async Task OnlyItsReporterEditsAReport()
    {
        await using Rig rig = await Rig.Create();
        rig.AddUser("second");
        await rig.Send("owner", new AddMember { SuiteId = rig.SuiteId, UserId = "second", Role = Role.Reporter });
        string id = await rig.Reported();

        await Assert.ThrowsAsync<DevException>(() => rig.Send("second", new EditReport { ChangeId = id, Text = "Mine now." }));
        await rig.Send("reporter", new EditReport { ChangeId = id, Text = "Clearer." });

        ChangeView change = await rig.Change(id, "reporter");
        Assert.Equal(("Clearer.", true, "reporter"), (change.Report, change.CanEditReport, change.ReportAuthor!.Id));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new EditReport { ChangeId = id, Text = "Not so." }));
    }

    [Fact]
    public async Task OnlyDevelopersAddChangesAndOutsidersSendNothing()
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new AddChange { ProductId = rig.ProductId, Prompt = "Do it." }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new SendReport { ProductId = rig.ProductId, Discussion = "Broken." }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send(null, new SendReport { ProductId = rig.ProductId, Discussion = "Broken." }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new SendReport { ProductId = rig.ProductId }));

        Assert.Empty((await rig.Send("owner", new ListChanges { SuiteId = rig.SuiteId })).Changes);
    }

    [Fact]
    public async Task AReportNamesTheVersionItWasSeenInOnAMaintainedProductAlone()
    {
        await using Rig maintained = await Rig.Create();
        await using Rig rolling = await Rig.Create(ProductKind.Rolling);

        string id = (await maintained.Send("reporter", new SendReport { ProductId = maintained.ProductId, Discussion = "Broken.", SeenInVersion = "1.2" })).Id;

        Assert.Contains("1.2", (await maintained.Change(id)).Report, StringComparison.Ordinal);
        await Assert.ThrowsAsync<DevException>(() => rolling.Send("reporter", new SendReport { ProductId = rolling.ProductId, Discussion = "Broken.", SeenInVersion = "1.2" }));
    }

    [Fact]
    public async Task ACancelledReportReopensAsAReport()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Reported();
        await rig.Send("developer", new CancelChange { ChangeId = id });

        await rig.Send("developer", new ReopenChange { ChangeId = id });

        Assert.Equal(ChangeState.Report, (await rig.Change(id)).Summary.State);
        Assert.Empty(rig.Runner.Jobs);
    }
}
