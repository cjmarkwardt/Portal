namespace Markwardt.Portal.Dev.Tests;

/// <summary>Stopping runs, proving the server to a runner, and what is done about disk space.</summary>
public sealed class StopAndDiskTests
{
    private static async Task<Rig> Create()
    {
        Rig rig = await Rig.Create();
        rig.Worker.Answers[typeof(ReadActions)] = _ => new ActionsFile
        {
            Actions = [new() { Name = "Seed", Script = "Seed.cs", IsRemote = true }, new() { Name = "Play", Script = "Play.cs", IsRemote = false }],
        };
        return rig;
    }

    [Fact]
    public async Task ARunIsStoppedByWhoStartedItOrAManagerAndTheWorkIsToldToo()
    {
        await using Rig rig = await Create();
        await rig.Send("owner", new AddMember { SuiteId = rig.SuiteId, UserId = "outsider", Role = Role.Developer });
        string run = (await rig.Send("developer", new RunAction { ProductId = rig.ProductId, Name = "Seed", LineId = rig.LineId })).Id;

        await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new StopRun { RunId = run }));
        Assert.False((await rig.Send("outsider", new GetRun { RunId = run })).CanStop);
        Assert.True((await rig.Send("manager", new GetRun { RunId = run })).CanStop);
        await rig.Pump();
        await rig.Send("developer", new StopRun { RunId = run });
        await rig.Pump();

        RunInfo stopped = await rig.Send("developer", new GetRun { RunId = run });
        Assert.Equal((RunState.Failed, false), (stopped.State, stopped.CanStop));
        Assert.StartsWith("Stopped by", stopped.Problem);
        Assert.Equal(run, Assert.Single(rig.Worker.Of<CancelJob>()).JobId);
    }

    [Fact]
    public async Task AStoppedLocalRunsTicketNoLongerSignsIn()
    {
        await using Rig rig = await Create();
        RunStarted started = await rig.Send("developer", new RunAction { ProductId = rig.ProductId, Name = "Play", LineId = rig.LineId, IsClean = true });
        IRunnerService runners = rig.Get<IRunnerService>();
        string runner = (await runners.Authenticate(started.Ticket!))!;
        RunnerJob job = await runners.Claim(runner, new() { RunId = started.Id });

        ServerProof proof = await runners.Prove(new() { Id = $"run.{rig.SuiteId}.{started.Id}", Nonce = "n" });
        await rig.Send("developer", new StopRun { RunId = started.Id });

        Assert.True(job.IsClean);
        Assert.Equal(Proof(started.Ticket!, "n"), proof.Proof);
        Assert.Null(await runners.Authenticate(started.Ticket!));
        await Assert.ThrowsAsync<DevException>(() => runners.Prove(new() { Id = $"run.{rig.SuiteId}.{started.Id}", Nonce = "n" }));
        await Assert.ThrowsAsync<DevException>(() => runners.Prove(new() { Id = "unknown", Nonce = "n" }));
    }

    [Fact]
    public async Task ARunnerIsToldToDropWhatItKeptForACancelledChange()
    {
        await using Rig rig = await Create();
        RunnerRig runner = await RunnerRig.Register(rig, "developer");
        string engine = await runner.Engine("developer");
        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "developer", Role = Role.Host });
        AgentPick agent = await rig.AddAgent("Mine", "developer", [[engine]], false);
        string change = await rig.Report();
        await rig.Send("developer", new SetAgent { ChangeId = change, Pick = agent });
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        await runner.Poll();
        RunnerJob work = runner.Taken.Single(job => job.Kind == RunnerJobKind.Work);
        await rig.Get<IRunnerService>().Finish(runner.Id, new() { JobId = work.Id, Success = true });
        await rig.Pump();

        await rig.Send("developer", new CancelChange { ChangeId = change });
        RunnerJobs polled = await runner.Poll();

        RunnerJob drop = Assert.Single(polled.Jobs, job => job.Kind == RunnerJobKind.Drop);
        Assert.Equal((work.CopyKey, true, 1), (drop.CopyKey, drop.IsKeptForLater, polled.Engines));
    }

    [Fact]
    public async Task ReleasesShareTheFilesThatAreTheSame()
    {
        await using Rig rig = await Create();
        foreach (int number in Enumerable.Range(0, 2))
        {
            await rig.Merged();
            await rig.Send("manager", new MakeRelease { LineId = rig.LineId });
            ReleaseTests.Publish(rig, rig.Worker.Of<BuildRelease>()[^1]);
            await rig.Pump();
        }

        string[] files = Directory.GetFiles(Path.Combine(rig.Folder, "suite"), "app.dll", SearchOption.AllDirectories);

        Assert.Equal(2, files.Length);
        Assert.Equal(await Inode(files[0]), await Inode(files[1]));
    }

    [Fact]
    public async Task ChangesLeftIdleForTwoWeeksGiveUpTheirCopies()
    {
        await using Rig rig = await Create();
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        await rig.Complete(change);
        await rig.Tick();
        Assert.Empty(rig.Worker.Of<FreeCopy>());
        Assert.NotEmpty(rig.Worker.Of<TidySuite>());

        rig.Time.Pass(TimeSpan.FromDays(15));
        await rig.Tick();

        Assert.Equal(change, Assert.Single(rig.Worker.Of<FreeCopy>()).ChangeId);
    }

    [Fact]
    public async Task ABackupIsToldWhatTheOneBeforeHolds()
    {
        await using Rig rig = await Create();

        await rig.Send("owner", new BackupNow { SuiteId = rig.SuiteId });
        rig.Time.Pass(TimeSpan.FromMinutes(5));
        await rig.Send("owner", new BackupNow { SuiteId = rig.SuiteId });

        IReadOnlyList<BackUpSuite> made = rig.Worker.Of<BackUpSuite>();
        Assert.Equal(2, made.Count);
        Assert.Null(made[0].Previous);
        Assert.NotNull(made[1].Previous);
    }

    private static string Proof(string token, string nonce)
    {
        string key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        return Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(nonce)));
    }

    private static async Task<string> Inode(string file)
    {
        using Process process = Process.Start(new ProcessStartInfo("stat", ["-c", "%i", file]) { RedirectStandardOutput = true })!;
        string output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        return output.Trim();
    }
}
