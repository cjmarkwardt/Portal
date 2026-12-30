namespace Markwardt.Portal.Dev.Tests;

/// <summary>The jobs a suite gives to agents of its own choosing.</summary>
public sealed class SuiteJobTests
{
    // Gives a job to an agent of a second engine, which tells what went there from the rest.
    private static async Task<(Rig Rig, string Engine)> Assigned(SuiteJobKind kind)
    {
        Rig rig = await Rig.Create();
        string engine = await rig.AddEngine("Second");
        AgentPick agent = await rig.AddAgent("Jobs", "owner", [[engine]]);
        await rig.Send("owner", new SaveSuiteJob { SuiteId = rig.SuiteId, Job = new() { Kind = kind, Groups = [[agent]] } });
        return (rig, engine);
    }

    [Fact]
    public async Task MergesGoToTheAgentOfThatJobAndTheWorkStaysWhereItWas()
    {
        (Rig rig, string engine) = await Assigned(SuiteJobKind.Merge);
        await using Rig owned = rig;

        string change = await rig.Merged();

        Assert.Equal((rig.EngineId, engine), (rig.Job(change).Engine.EngineId, rig.Job(change, JobKind.Merge).Engine.EngineId));
    }

    [Fact]
    public async Task ReleasesAreSummarizedByTheAgentOfThatJob()
    {
        (Rig rig, string engine) = await Assigned(SuiteJobKind.Release);
        await using Rig owned = rig;
        await rig.Merged();

        await rig.Send("manager", new MakeRelease { LineId = rig.LineId, Notes = "Notes" });

        Assert.Equal(engine, rig.Runner.Jobs.Single(job => job.Kind == JobKind.Highlights).Engine.EngineId);
        Assert.Equal(ReleaseStep.Build, Assert.Single(rig.Runner.Scripts).Step);
    }

    [Fact]
    public async Task TitlesAreWrittenByTheAgentOfThatJob()
    {
        (Rig rig, string engine) = await Assigned(SuiteJobKind.Titles);
        await using Rig owned = rig;

        string change = await rig.Report();

        Assert.Equal(engine, rig.Job(change, JobKind.Title).Engine.EngineId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HelpAndLabelSuggestionsAreAskedOfTheAgentOfThatJob(bool isHelp)
    {
        (Rig rig, string engine) = await Assigned(isHelp ? SuiteJobKind.Help : SuiteJobKind.LabelSuggestions);
        await using Rig owned = rig;
        rig.Runner.Answers[RunnerQueryKind.Ask] = query => new() { QueryId = query.Id, Text = "NEW-LABEL: Chore | #64748b | Often seen." };

        if (isHelp)
        {
            await rig.Send("developer", new AskHelp { SuiteId = rig.SuiteId, Text = "How?" });
            await rig.Settle();
        }
        else
        {
            await rig.Send("manager", new SuggestLabels { SuiteId = rig.SuiteId });
        }

        Assert.Equal(engine, Assert.Single(rig.Runner.Questions).EngineId);
    }

    [Fact]
    public async Task OnlyAHostAssignsAJobAndOnlyToAnAgentOpenToAll()
    {
        await using Rig rig = await Rig.Create();
        AgentPick unshared = await rig.AddAgent("Own", "owner", [[rig.EngineId]], false);
        SaveSuiteJob save = new() { SuiteId = rig.SuiteId, Job = new() { Kind = SuiteJobKind.Merge, Groups = [[rig.Agent]] } };

        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", save));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", save with { Job = new() { Kind = SuiteJobKind.Merge, Groups = [[unshared]] } }));
        await rig.Send("owner", save);

        SuiteJob job = (await rig.Send("owner", new GetSuiteAgents { SuiteId = rig.SuiteId })).Jobs.Single(item => item.Kind == SuiteJobKind.Merge);
        Assert.Equal(rig.Agent, Assert.Single(Assert.Single(job.Groups)));
    }
}
