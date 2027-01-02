namespace Markwardt.Portal.Dev.Tests;

public sealed class ReleaseTests
{
    private static async Task<string> Make(Rig rig)
        => (await rig.Send("manager", new MakeRelease { LineId = rig.LineId, Notes = "Notes" })).Id;

    private static async Task<string> Release(Rig rig)
    {
        string id = await Make(rig);
        await rig.Ran();
        return id;
    }

    private static Task<ReleaseView> View(Rig rig, string id, string user = "manager")
        => rig.Send(user, new GetRelease { ReleaseId = id });

    private static void Actions(Rig rig, string? check = null, string? deploy = null, string content = "send();")
    {
        rig.Worker.Answers[typeof(ReadActions)] = _ => new ActionsFile { Check = check, Build = "Scripts/Build.cs", Deploy = deploy };
        rig.Worker.Answers[typeof(ReadTreeFile)] = request => new FileContent { Path = ((ReadTreeFile)request).Path, Text = content };
    }

    // The AI ends its fix of a release's script.
    private static async Task Fixed(Rig rig, string commit = "fixed")
    {
        await rig.Pump();
        RigJob job = rig.Runner.Jobs.Last(job => job.Kind == JobKind.Fix);
        rig.Worker.Emit(job.JobId, WorkerEventKind.Completed, item => item with { Text = "Repaired the script.", Commit = commit, HasChanges = true });
        await rig.Pump();
        await rig.Pump();
    }

    private static async Task<(Rig Rig, string Release)> Held()
    {
        Rig rig = await Rig.Create();
        await rig.Send("owner", new SaveSecret { ProductId = rig.ProductId, Name = "KEY", Value = "value" });
        Actions(rig, deploy: "Scripts/Deploy.cs");
        await rig.Merged();
        return (rig, await Release(rig));
    }

    [Fact]
    public async Task AReleaseTakesTheMergedChangesAndNumbersTheVersions()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Merged();
        string first = (await rig.Send("manager", new PreviewRelease { LineId = rig.LineId })).Version;

        string release = await Release(rig);

        ReleaseView view = await View(rig, release);
        Assert.Equal(first, view.Summary.Version);
        Assert.Equal("- Better.", view.Highlights);
        Assert.Equal("app.dll", Assert.Single(view.Files).Name);
        Assert.Equal(change, Assert.Single(view.Changes).ChangeId);
        Assert.Equal(DeployState.None, view.Summary.Deploy);
        Assert.Equal(ChangeState.Released, (await rig.Change(change)).Summary.State);
        await rig.Merged();
        Assert.NotEqual(first, (await rig.Send("manager", new PreviewRelease { LineId = rig.LineId })).Version);
    }

    [Fact]
    public async Task ADownloadOfAReleaseGoesOnWhereItStoppedUnlessTheFileChanged()
    {
        await using Rig rig = await Rig.Create(listen: true);
        await rig.Merged();
        ReleaseView view = await View(rig, await Release(rig));
        using HttpClient client = new() { BaseAddress = new(rig.App.Urls.First() + "/") };
        client.DefaultRequestHeaders.Add("X-Test-User", "owner");
        string address = $"{DevRoutes.Releases}{rig.SuiteId}/{rig.ProductId}/{view.Summary.Version}/files/app.dll";
        using HttpResponseMessage whole = await client.GetAsync(address);
        EntityTagHeaderValue tag = whole.Headers.ETag!;

        async Task<(HttpStatusCode, string)> Rest()
        {
            using HttpRequestMessage request = new(HttpMethod.Get, address);
            request.Headers.Range = new RangeHeaderValue(2, null);
            request.Headers.IfRange = new RangeConditionHeaderValue(tag);
            using HttpResponseMessage response = await client.SendAsync(request);
            return (response.StatusCode, await response.Content.ReadAsStringAsync());
        }

        Assert.Equal((HttpStatusCode.PartialContent, "ilt"), await Rest());

        // The same size within the same second, which the time alone would not tell.
        string file = Assert.Single(Directory.GetFiles(rig.Folder, "app.dll", SearchOption.AllDirectories));
        DateTime written = File.GetLastWriteTimeUtc(file);
        await File.WriteAllTextAsync(file, "other");
        File.SetLastWriteTimeUtc(file, written.AddTicks(written.Ticks % TimeSpan.TicksPerSecond == 0 ? 10 : -10));

        Assert.Equal((HttpStatusCode.OK, "other"), await Rest());
    }

    [Fact]
    public async Task ADeveloperCannotMakeARelease()
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new MakeRelease { LineId = rig.LineId }));

        Assert.Empty(rig.Runner.Scripts);
    }

    [Fact]
    public async Task CheckThenBuildRunAsScriptsOnTheRunnerWithNoSecrets()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new SaveSecret { ProductId = rig.ProductId, Name = "KEY", Value = "value" });
        Actions(rig, check: "Scripts/Check.cs");
        await rig.Merged();

        string release = await Make(rig);
        RunnerJob check = await rig.Ran();
        RunnerJob build = await rig.Ran();

        Assert.Equal((ReleaseStep.Check, "Scripts/Check.cs", ReleaseStep.Build, "Scripts/Build.cs"), (check.Step, check.Script, build.Step, build.Script));
        Assert.Null(check.Environment);
        Assert.Null(build.Environment);
        ReleaseView view = await View(rig, release);
        Assert.Equal(RunState.Succeeded, view.Summary.State);
        Assert.Equal([(ReleaseStep.Check, true), (ReleaseStep.Build, true)], view.Runs.Select(run => (run.Step, run.IsSuccess)));
        Assert.Contains("Build ran.", view.Output);
    }

    [Fact]
    public async Task AReleaseWaitsForARunnerSayingWhyAndCanBeWithdrawn()
    {
        await using Rig rig = await Rig.Create();
        await rig.Merged();
        rig.Runner.IsAway = true;
        rig.Time.Pass(TimeSpan.FromMinutes(10));

        string release = await Make(rig);

        ReleaseView view = await View(rig, release);
        Assert.NotNull(view.Waiting);
        Assert.True(view.CanWithdraw);
        await rig.Send("manager", new WithdrawRelease { ReleaseId = release });
        Assert.Empty(rig.Runner.Scripts);
    }

    [Fact]
    public async Task ARunnerThatCannotRunAScriptFailsTheReleaseWithoutAFix()
    {
        await using Rig rig = await Rig.Create();
        await rig.Merged();
        string release = await Make(rig);

        await rig.Ran(false, isBroken: true);

        ReleaseView view = await View(rig, release);
        Assert.Equal(RunState.Failed, view.Summary.State);
        Assert.Contains("It broke.", view.Failure);
        Assert.Empty(view.Files);
        Assert.DoesNotContain(rig.Runner.Jobs, job => job.Kind == JobKind.Fix);
    }

    [Fact]
    public async Task TheAiFixesAFailedBuildWhichRunsAgainAndIsThenLanded()
    {
        await using Rig rig = await Rig.Create();
        await rig.Merged();
        string release = await Make(rig);

        await rig.Ran(false);
        await Fixed(rig);
        RunnerJob again = await rig.Ran();

        Assert.Equal(ReleaseStep.Build, again.Step);
        Assert.NotNull(again.UnmergedId);
        Assert.Equal("fixed", Assert.Single(rig.Worker.Of<LandFix>()).Commit);
        ReleaseView view = await View(rig, release);
        Assert.Equal(RunState.Succeeded, view.Summary.State);
        Assert.Equal([false, true], view.Runs.Select(run => run.IsSuccess));
    }

    [Fact]
    public async Task ABuildThatStaysBrokenFailsTheReleaseAfterSomeFixes()
    {
        await using Rig rig = await Rig.Create();
        await rig.Merged();
        string release = await Make(rig);

        for (int fix = 0; fix < 3; fix++)
        {
            await rig.Ran(false);
            await Fixed(rig, $"fix-{fix}");
        }

        await rig.Ran(false);

        ReleaseView view = await View(rig, release);
        Assert.Equal(RunState.Failed, view.Summary.State);
        Assert.Empty(rig.Worker.Of<LandFix>());
    }

    [Fact]
    public async Task DeployWaitsForTheApprovalOfItsScriptAndAloneGetsSecrets()
    {
        (Rig rig, string release) = await Held();
        await using Rig owned = rig;

        ReleaseView held = await View(rig, release);
        Assert.Equal((RunState.Succeeded, DeployState.Held, true), (held.Summary.State, held.Summary.Deploy, held.CanApprove));
        Assert.Equal(("Scripts/Deploy.cs", "send();", null), (held.Script!.Path, held.Script.Content, held.Script.Approved));
        Assert.Single(rig.Runner.Scripts);
        ApproveDeploy approve = new() { ReleaseId = release, Hash = held.Script.Hash };
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", approve));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", approve with { Hash = "other" }));

        await rig.Send("manager", approve);
        RunnerJob deploy = await rig.Ran();

        Assert.Equal((ReleaseStep.Deploy, "send();"), (deploy.Step, deploy.ScriptContent));
        Assert.Equal("value", deploy.Environment!["KEY"]);
        Assert.Equal("app.dll", Path.GetFileName(Assert.Single(deploy.Attachments).Name));
        Assert.Equal(DeployState.Done, (await View(rig, release)).Summary.Deploy);
    }

    [Fact]
    public async Task AnApprovedScriptIsNotAskedForAgainUntilItChanges()
    {
        (Rig rig, string release) = await Held();
        await using Rig owned = rig;
        await rig.Send("manager", new ApproveDeploy { ReleaseId = release, Hash = (await View(rig, release)).Script!.Hash });
        await rig.Ran();

        await rig.Merged();
        string same = await Release(rig);
        RunnerJob deploy = await rig.Ran();
        Actions(rig, deploy: "Scripts/Deploy.cs", content: "sendElsewhere();");
        await rig.Merged();
        string changed = await Release(rig);

        Assert.Equal(ReleaseStep.Deploy, deploy.Step);
        Assert.Equal(DeployState.Done, (await View(rig, same)).Summary.Deploy);
        ReleaseView view = await View(rig, changed);
        Assert.Equal((DeployState.Held, "send();"), (view.Summary.Deploy, view.Script!.Approved));
    }

    [Fact]
    public async Task TheAiFixesAFailedDeployAndTheNewScriptNeedsApproval()
    {
        (Rig rig, string release) = await Held();
        await using Rig owned = rig;
        await rig.Send("manager", new ApproveDeploy { ReleaseId = release, Hash = (await View(rig, release)).Script!.Hash });
        await rig.Ran(false);
        Actions(rig, deploy: "Scripts/Deploy.cs", content: "sendOnce();");

        await Fixed(rig);

        Assert.Contains("safe to run again", rig.Runner.Jobs.Last(job => job.Kind == JobKind.Fix).Prompt);
        ReleaseView view = await View(rig, release);
        Assert.Equal((DeployState.Held, "sendOnce();"), (view.Summary.Deploy, view.Script!.Content));
    }

    [Fact]
    public async Task AFailedDeployLeavesTheReleaseMadeAndCanBeRunAgain()
    {
        (Rig rig, string release) = await Held();
        await using Rig owned = rig;
        await rig.Send("manager", new ApproveDeploy { ReleaseId = release, Hash = (await View(rig, release)).Script!.Hash });
        await rig.Ran(false, isBroken: true);
        ReleaseView failed = await View(rig, release);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new RunDeploy { ReleaseId = release }));

        await rig.Send("manager", new RunDeploy { ReleaseId = release });
        await rig.Ran();

        Assert.Equal((RunState.Succeeded, DeployState.Failed, true), (failed.Summary.State, failed.Summary.Deploy, failed.CanDeploy));
        Assert.Single(failed.Files);
        Assert.Equal(DeployState.Done, (await View(rig, release)).Summary.Deploy);
    }

    [Fact]
    public async Task RetiringDeletesTheFilesAndRestoringBuildsThemAgainWithoutDeploying()
    {
        (Rig rig, string release) = await Held();
        await using Rig owned = rig;
        await rig.Send("manager", new ApproveDeploy { ReleaseId = release, Hash = (await View(rig, release)).Script!.Hash });
        await rig.Ran();
        string folder = Path.Combine(rig.Spaces.At("releases", rig.SuiteId), release);

        await rig.Send("manager", new SetReleaseState { ReleaseId = release, Retired = true });
        Assert.False(Directory.Exists(folder));
        Assert.Empty((await View(rig, release)).Files);
        await rig.Send("manager", new SetReleaseState { ReleaseId = release, Retired = false });
        RunnerJob rebuild = await rig.Ran();
        await rig.Pump();

        ReleaseView view = await View(rig, release);
        Assert.Equal(ReleaseStep.Build, rebuild.Step);
        Assert.False(view.Summary.IsRetired);
        Assert.Single(view.Files);
        Assert.Same(rebuild, rig.Runner.Scripts[^1]);
    }

    [Fact]
    public async Task ReleasingAndRestoringNeedRoom()
    {
        await using Rig rig = await Rig.Create();
        await rig.Merged();
        rig.Spaces.Full.Add("releases");

        DevException refused = await Assert.ThrowsAsync<DevException>(() => Make(rig));
        Assert.Equal("There is no room left.", refused.Message);
        rig.Spaces.Full.Clear();
        string release = await Release(rig);
        rig.Spaces.Full.Add("releases");
        await rig.Send("manager", new SetReleaseState { ReleaseId = release, Retired = true });
        refused = await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", new SetReleaseState { ReleaseId = release, Retired = false }));

        Assert.Equal("There is no room left.", refused.Message);
        Assert.True((await View(rig, release)).Summary.IsRetired);
    }
}
