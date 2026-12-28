namespace Markwardt.Portal.Dev.Tests;

public sealed class ReportTests
{
    private static ReportChange Report(Rig rig)
        => new() { ProductId = rig.ProductId, LineId = rig.LineId, Prompt = "Add a readme." };

    private static async Task<IReadOnlyList<string>> Labelled(Rig rig)
    {
        string other = (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Other", Kind = ProductKind.Rolling })).Id;
        List<string> ids = [];
        foreach ((string name, string? product) in ((string, string?)[])[("Bug", null), ("UI", rig.ProductId), ("Elsewhere", other)])
        {
            ids.Add((await rig.Send("owner", new SaveLabel { SuiteId = rig.SuiteId, Label = new() { Id = "", Name = name, Color = "red", ProductId = product } })).Id);
        }

        return ids;
    }

    [Fact]
    public async Task ADeveloperStartsWorkAtOnceWithTheModelEffortAndLabelsChosen()
    {
        await using Rig rig = await Rig.Create();
        IReadOnlyList<string> labels = await Labelled(rig);
        EngineChoice engine = Assert.Single((await rig.Send("developer", new GetReportOptions { ProductId = rig.ProductId })).Engines);
        string? model = engine.Models.Count == 0 ? "opus" : engine.Models[0].Name;
        string? effort = engine.Models.Count == 0 ? "low" : engine.Models[0].Efforts.FirstOrDefault();

        string id = (await rig.Send("developer", Report(rig) with { EngineId = engine.Id, Model = model, Effort = effort, Start = true, LabelIds = labels })).Id;

        ChangeView change = await rig.Change(id);
        Assert.Equal((ChangeState.Working, engine.Id, model, effort), (change.Summary.State, change.EngineId, change.Model, change.Effort));
        Assert.Equal(labels.Take(2).Order(), change.Summary.LabelIds.Order());
        Assert.Empty(change.Prepared);
        Assert.Equal("Add a readme.", Assert.Single(change.Thread).Text);
        StartJob work = rig.Job(id);
        Assert.Equal(("Add a readme.", model, effort), (work.Prompt, work.Engine.Model, work.Engine.Effort));

        // Its title is still written, beside the work.
        Assert.NotNull(rig.Job(id, JobKind.Title));
        Assert.Empty(rig.Worker.Of<CancelJob>());
    }

    [Fact]
    public async Task AChangeToCompleteAndMergeByItselfGoesAllTheWay()
    {
        await using Rig rig = await Rig.Create();

        string id = (await rig.Send("developer", Report(rig) with { Start = true, AutoComplete = true, AutoMerge = true })).Id;
        await rig.Complete(id);
        ChangeState merging = (await rig.Change(id)).Summary.State;
        await rig.Complete(id, JobKind.Merge);

        Assert.Equal((ChangeState.Merging, ChangeState.Merged), (merging, (await rig.Change(id)).Summary.State));
    }

    [Fact]
    public async Task SettlingAChangeWithoutStartingItLeavesTheReportPrepared()
    {
        await using Rig rig = await Rig.Create();
        EngineChoice engine = Assert.Single((await rig.Send("developer", new GetReportOptions { ProductId = rig.ProductId })).Engines);

        string id = (await rig.Send("developer", Report(rig) with { EngineId = engine.Id, AutoComplete = true })).Id;

        ChangeView change = await rig.Change(id);
        Assert.Equal((ChangeState.Open, engine.Id, true, false), (change.Summary.State, change.EngineId, change.AutoComplete, change.AutoMerge));
        Assert.Equal("Add a readme.", Assert.Single(change.Prepared).Text);
        Assert.DoesNotContain(rig.Worker.Of<StartJob>(), job => job.Kind == JobKind.Work);
    }

    [Theory]
    [InlineData("start")]
    [InlineData("engine")]
    [InlineData("model")]
    [InlineData("effort")]
    [InlineData("complete")]
    [InlineData("merge")]
    [InlineData("labels")]
    public async Task AReporterSettlesNothingAndARefusalLeavesNoChange(string asked)
    {
        await using Rig rig = await Rig.Create();
        IReadOnlyList<string> labels = await Labelled(rig);
        ReportChange report = asked switch
        {
            "start" => Report(rig) with { Start = true },
            "engine" => Report(rig) with { EngineId = "any" },
            "model" => Report(rig) with { Model = "opus" },
            "effort" => Report(rig) with { Effort = "low" },
            "complete" => Report(rig) with { AutoComplete = true },
            "merge" => Report(rig) with { AutoMerge = true },
            _ => Report(rig) with { LabelIds = labels },
        };

        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", report));

        Assert.Empty((await rig.Send("owner", new ListChanges { SuiteId = rig.SuiteId })).Changes);
    }

    [Fact]
    public async Task AnUnknownEngineOrALinelessStartIsRefused()
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", Report(rig) with { EngineId = "gone" }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", Report(rig) with { LineId = null, Start = true }));

        Assert.Empty((await rig.Send("owner", new ListChanges { SuiteId = rig.SuiteId })).Changes);
    }

    [Fact]
    public async Task ARollingProductStartsOnItsOnlyLine()
    {
        await using Rig rig = await Rig.Create(ProductKind.Rolling);

        string id = (await rig.Send("developer", Report(rig) with { LineId = null, Start = true })).Id;

        Assert.Equal(ChangeState.Working, (await rig.Change(id)).Summary.State);
    }

    [Fact]
    public async Task PagesLearnWhatTheDefaultsAre()
    {
        await using Rig rig = await Rig.Create();
        await rig.Store.Run(() =>
        {
            EngineData engine = rig.Store.Suite(rig.SuiteId)!.Data.Engines[0];
            (engine.DefaultModel, engine.DefaultEffort) = ("opus", "high");
        });
        string id = await rig.Report();

        ReportOptions options = await rig.Send("developer", new GetReportOptions { ProductId = rig.ProductId });
        ChangeView change = await rig.Change(id, "developer");
        ChangeView unable = await rig.Change(id, "reporter");

        EngineChoice engine = Assert.Single(change.Engines);
        Assert.Equal((engine.Id, "opus", "high"), (change.DefaultEngineId, engine.DefaultModel, engine.DefaultEffort));
        Assert.Equal(("opus", "high"), (options.Engines[0].DefaultModel, options.Engines[0].DefaultEffort));
        Assert.Null(unable.DefaultEngineId);
    }

    [Fact]
    public async Task TheOptionsAreWhatTheOneAskingMaySettle()
    {
        await using Rig rig = await Rig.Create();
        IReadOnlyList<string> labels = await Labelled(rig);

        ReportOptions reporter = await rig.Send("reporter", new GetReportOptions { ProductId = rig.ProductId });
        ReportOptions developer = await rig.Send("developer", new GetReportOptions { ProductId = rig.ProductId });

        Assert.Equal((false, false, 0, null, 0), (reporter.CanRun, reporter.CanMerge, reporter.Engines.Count, reporter.DefaultEngineId, reporter.Labels.Count));
        Assert.Equal((true, true), (developer.CanRun, developer.CanMerge));
        Assert.Equal(Assert.Single(developer.Engines).Id, developer.DefaultEngineId);
        Assert.Equal(labels.Take(2).Order(), developer.Labels.Select(label => label.Id).Order());
        await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new GetReportOptions { ProductId = rig.ProductId }));
    }

    [Fact]
    public async Task ADiscussionAloneLeavesNoPromptAndCannotStartWork()
    {
        await using Rig rig = await Rig.Create();
        ReportChange report = Report(rig) with { Prompt = "  ", Discussion = "It crashes.\nOn start." };

        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", report with { Start = true }));
        string id = (await rig.Send("reporter", report)).Id;

        ChangeView change = await rig.Change(id);
        Assert.Equal(("It crashes.", "It crashes.\nOn start."), (change.Summary.Title, change.Report));
        Assert.Empty(change.Prepared);
    }

    [Fact]
    public async Task APromptAloneStartsNoDiscussionAndIsFoundByItsWords()
    {
        await using Rig rig = await Rig.Create();

        string id = (await rig.Send("reporter", Report(rig) with { SeenInVersion = "1.2" })).Id;

        ChangeView change = await rig.Change(id, "reporter");
        Prompt prompt = Assert.Single(change.Prepared);
        Assert.Equal(("Add a readme.", "", true, true), (change.Summary.Title, change.Report, prompt.IsFirst, prompt.CanEdit));
        Assert.Equal("Add a readme.\n\nSeen in version 1.2.", prompt.Text);
        Assert.Contains("Add a readme.", rig.Job(id, JobKind.Title).Prompt);
        Assert.Single((await rig.Send("owner", new ListChanges { SuiteId = rig.SuiteId, Text = "seen in version" })).Changes);
    }

    [Fact]
    public async Task ADiscussionAndAPromptAreKeptApart()
    {
        await using Rig rig = await Rig.Create();

        string id = (await rig.Send("developer", Report(rig) with { Discussion = "It has no readme.", Start = true })).Id;

        ChangeView change = await rig.Change(id);
        Assert.Equal(("It has no readme.", "It has no readme."), (change.Summary.Title, change.Report));
        Assert.Equal("Add a readme.", rig.Job(id).Prompt);
        string title = rig.Job(id, JobKind.Title).Prompt!;
        Assert.Contains("It has no readme.", title);
        Assert.Contains("Add a readme.", title);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AReportNeedsWordsAndAPromptsFilesNeedAPrompt(bool hasFile)
    {
        await using Rig rig = await Rig.Create();
        ReportChange report = Report(rig) with { Prompt = " " };

        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", hasFile
            ? report with { Discussion = "Something.", PromptAttachmentIds = ["file"] }
            : report));

        Assert.Empty((await rig.Send("owner", new ListChanges { SuiteId = rig.SuiteId })).Changes);
    }

    [Fact]
    public async Task APromptAddedLaterIsNotTheReportersToEdit()
    {
        await using Rig rig = await Rig.Create();
        string id = (await rig.Send("reporter", Report(rig) with { Prompt = "", Discussion = "Broken." })).Id;

        await rig.Send("developer", new SavePrompt { ChangeId = id, Text = "Fix it." });

        Prompt prompt = Assert.Single((await rig.Change(id, "reporter")).Prepared);
        Assert.Equal((false, false), (prompt.IsFirst, prompt.CanEdit));
    }

    [Fact]
    public async Task AReplicaStartsWithTheSameDiscussionAndPrompt()
    {
        await using Rig rig = await Rig.Create();
        string id = (await rig.Send("developer", Report(rig) with { Discussion = "It has no readme." })).Id;
        string line = (await rig.Send("manager", new CreateLine { ProductId = rig.ProductId, Major = 0 })).Id;

        string copy = (await rig.Send("developer", new Replicate { ChangeId = id, LineId = line })).Id;

        ChangeView change = await rig.Change(copy);
        Assert.Equal("It has no readme.", change.Report);
        Assert.Equal("Add a readme.", Assert.Single(change.Prepared).Text);
    }
}
