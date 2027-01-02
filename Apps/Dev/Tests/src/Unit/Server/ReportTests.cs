namespace Markwardt.Portal.Dev.Tests;

public sealed class ReportTests
{
    private static AddChange Report(Rig rig)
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
    public async Task ADeveloperStartsWorkAtOnceWithTheAgentAndLabelsChosen()
    {
        await using Rig rig = await Rig.Create();
        IReadOnlyList<string> labels = await Labelled(rig);
        string careful = await rig.AddAgent(rig.Named("Careful", [[rig.EngineId]], "high"), "owner");
        AgentChoice offered = (await rig.Send("developer", new GetReportOptions { ProductId = rig.ProductId })).Agents.Single(item => item.Id == careful);

        string id = (await rig.Send("developer", Report(rig) with { AgentId = offered.Id, Start = true, LabelIds = labels })).Id;

        ChangeView change = await rig.Change(id);
        Assert.Equal((ChangeState.Working, careful, "Careful"), (change.Summary.State, change.Agent!.AgentId, change.Agent.Name));
        Assert.Equal(labels.Take(2).Order(), change.Summary.LabelIds.Order());
        Assert.Empty(change.Prepared);
        Assert.Equal("Add a readme.", Assert.Single(change.Thread).Text);
        RigJob work = rig.Job(id);
        Assert.Equal((Rig.Framed("Add a readme."), "sonnet", "high"), (work.Prompt, work.Engine.Model, work.Engine.Effort));

        // Its title is still written, beside the work.
        Assert.NotNull(rig.Job(id, JobKind.Title));
        Assert.Empty(rig.Runner.Cancels);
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

        string id = (await rig.Send("developer", Report(rig) with { AgentId = rig.AgentId, AutoComplete = true })).Id;

        ChangeView change = await rig.Change(id, "developer");
        Assert.Equal((ChangeState.Open, rig.AgentId, true, false), (change.Summary.State, change.Agent!.AgentId, change.AutoComplete, change.AutoMerge));
        Assert.Equal("Add a readme.", Assert.Single(change.Prepared).Text);
        Assert.DoesNotContain(rig.Runner.Jobs, job => job.Kind == JobKind.Work);
    }

    [Theory]
    [InlineData("start")]
    [InlineData("agent")]
    [InlineData("complete")]
    [InlineData("merge")]
    [InlineData("labels")]
    public async Task AReporterSettlesNothingAndARefusalLeavesNoChange(string asked)
    {
        await using Rig rig = await Rig.Create();
        IReadOnlyList<string> labels = await Labelled(rig);
        AddChange report = asked switch
        {
            "start" => Report(rig) with { Start = true },
            "agent" => Report(rig) with { AgentId = rig.AgentId },
            "complete" => Report(rig) with { AutoComplete = true },
            "merge" => Report(rig) with { AutoMerge = true },
            _ => Report(rig) with { LabelIds = labels },
        };

        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", report));

        Assert.Empty((await rig.Send("owner", new ListChanges { SuiteId = rig.SuiteId })).Changes);
    }

    [Fact]
    public async Task AnUnknownAgentOrALinelessStartIsRefused()
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", Report(rig) with { AgentId = "gone" }));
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
    public async Task PagesLearnWhatTheDefaultIs()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Report();

        ReportOptions options = await rig.Send("developer", new GetReportOptions { ProductId = rig.ProductId });
        ChangeView change = await rig.Change(id, "developer");
        ChangeView unable = await rig.Change(id, "reporter");

        Assert.Equal((rig.AgentId, true), (change.Agent!.AgentId, change.Agent.IsDefault));
        Assert.Equal("Daily", Assert.Single(change.Agents).Name);
        Assert.Equal(rig.AgentId, options.DefaultAgentId);
        Assert.Null(unable.Agent);
        Assert.Empty(unable.Agents);
    }

    [Fact]
    public async Task TheOptionsAreWhatTheOneAskingMaySettle()
    {
        await using Rig rig = await Rig.Create();
        IReadOnlyList<string> labels = await Labelled(rig);

        ReportOptions reporter = await rig.Send("reporter", new GetReportOptions { ProductId = rig.ProductId });
        ReportOptions developer = await rig.Send("developer", new GetReportOptions { ProductId = rig.ProductId });

        Assert.Equal((false, false, 0, (string?)null, false), (reporter.CanRun, reporter.CanMerge, reporter.Agents.Count, reporter.DefaultAgentId, reporter.CanAdd));
        Assert.Equal(labels.Take(2).Order(), reporter.Labels.Select(label => label.Id).Order());
        Assert.Equal((true, true), (developer.CanRun, developer.CanMerge));
        Assert.Equal(Assert.Single(developer.Agents).Id, developer.DefaultAgentId);
        Assert.Equal(labels.Take(2).Order(), developer.Labels.Select(label => label.Id).Order());
        await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new GetReportOptions { ProductId = rig.ProductId }));
    }

    [Fact]
    public async Task ADiscussionAloneLeavesNoPromptAndCannotStartWork()
    {
        await using Rig rig = await Rig.Create();
        AddChange report = Report(rig) with { Prompt = "  ", Discussion = "It crashes.\nOn start." };

        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", report with { Start = true }));
        string id = (await rig.Send("developer", report)).Id;

        ChangeView change = await rig.Change(id);
        Assert.Equal(("It crashes.", "It crashes.\nOn start."), (change.Summary.Title, change.Report));
        Assert.Empty(change.Prepared);
    }

    [Fact]
    public async Task APromptAloneStartsNoDiscussionAndIsFoundByItsWords()
    {
        await using Rig rig = await Rig.Create();

        string id = (await rig.Send("developer", Report(rig) with { SeenInVersion = "1.2" })).Id;

        ChangeView change = await rig.Change(id, "developer");
        Prompt prompt = Assert.Single(change.Prepared);
        Assert.Equal(("New Change", "", true, true), (change.Summary.Title, change.Report, prompt.IsFirst, prompt.CanEdit));
        Assert.Equal("Add a readme.\n\nSeen in version 1.2.", prompt.Text);
        Assert.Contains("Add a readme.", rig.Job(id, JobKind.Title).Prompt);
        Assert.Single((await rig.Send("developer", new ListChanges { SuiteId = rig.SuiteId, Text = "seen in version" })).Changes);
    }

    [Fact]
    public async Task ADiscussionAndAPromptAreKeptApart()
    {
        await using Rig rig = await Rig.Create();

        string id = (await rig.Send("developer", Report(rig) with { Discussion = "It has no readme.", Start = true })).Id;

        ChangeView change = await rig.Change(id);
        Assert.Equal(("It has no readme.", "It has no readme."), (change.Summary.Title, change.Report));
        Assert.Equal(Rig.Framed("Add a readme."), rig.Job(id).Prompt);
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
        AddChange report = Report(rig) with { Prompt = " " };

        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", hasFile
            ? report with { Discussion = "Something.", PromptAttachmentIds = ["file"] }
            : report));

        Assert.Empty((await rig.Send("owner", new ListChanges { SuiteId = rig.SuiteId })).Changes);
    }

    [Fact]
    public async Task AReplicaStartsWithTheSameDiscussionAndPrompt()
    {
        await using Rig rig = await Rig.Create();
        string id = (await rig.Send("developer", Report(rig) with { Discussion = "It has no readme." })).Id;
        string line = (await rig.Send("manager", new CreateLine { ProductId = rig.ProductId, Major = 0 })).Id;

        string copy = (await rig.Send("developer", new Replicate { ChangeId = id, LineId = line })).Id;

        ChangeView change = await rig.Change(copy, "developer");
        Assert.Equal("It has no readme.", change.Report);
        Assert.Equal("Add a readme.", Assert.Single(change.Prepared).Text);
    }
}
