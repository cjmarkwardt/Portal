namespace Markwardt.Portal.Dev.Tests;

public sealed class ReleaseTests
{
    private static async Task<string> Release(Rig rig, string file = "app.dll")
    {
        string id = (await rig.Send("manager", new MakeRelease { LineId = rig.LineId, Notes = "Notes" })).Id;
        BuildRelease build = rig.Worker.Of<BuildRelease>().Last();
        Publish(rig, build, file);
        await rig.Pump();
        return id;
    }

    internal static void Publish(Rig rig, BuildRelease build, string file = "app.dll")
    {
        Directory.CreateDirectory(build.OutputFolder);
        File.WriteAllText(Path.Combine(build.OutputFolder, file), "built");
        rig.Worker.Emit(build.JobId, WorkerEventKind.Started);
        rig.Worker.Emit(build.JobId, WorkerEventKind.Highlights, item => item with { Text = "Better." });
        rig.Worker.Emit(build.JobId, WorkerEventKind.Finished, item => item with
        {
            Success = true,
            Commit = "released",
            Files = [new WorkerFile { Name = file, Size = 5, Sha256 = "hash" }],
        });
    }

    [Fact]
    public async Task AReleaseTakesTheMergedChangesAndNumbersTheVersions()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Merged();
        string first = (await rig.Send("manager", new PreviewRelease { LineId = rig.LineId })).Version;

        string release = await Release(rig);

        ReleaseView view = await rig.Send("manager", new GetRelease { ReleaseId = release });
        Assert.Equal(first, view.Summary.Version);
        Assert.Equal("Better.", view.Highlights);
        Assert.Equal("app.dll", Assert.Single(view.Files).Name);
        Assert.Equal(change, Assert.Single(view.Changes).ChangeId);
        Assert.Equal(ChangeState.Released, (await rig.Change(change)).Summary.State);
        await rig.Merged();
        Assert.NotEqual(first, (await rig.Send("manager", new PreviewRelease { LineId = rig.LineId })).Version);
    }

    [Fact]
    public async Task ADeveloperCannotMakeARelease()
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new MakeRelease { LineId = rig.LineId }));

        Assert.Empty(rig.Worker.Of<BuildRelease>());
    }

    [Fact]
    public async Task AFailedBuildPublishesNothing()
    {
        await using Rig rig = await Rig.Create();
        await rig.Merged();
        string release = (await rig.Send("manager", new MakeRelease { LineId = rig.LineId })).Id;

        rig.Worker.Emit(rig.Worker.Of<BuildRelease>()[^1].JobId, WorkerEventKind.Failed, item => item with { Text = "The check failed." });
        await rig.Pump();

        ReleaseView view = await rig.Send("manager", new GetRelease { ReleaseId = release });
        Assert.Equal(RunState.Failed, view.Summary.State);
        Assert.Equal("The check failed.", view.Failure);
        Assert.Empty(view.Files);
    }

    [Fact]
    public async Task RetiringDeletesTheFilesAndRestoringBuildsThemAgain()
    {
        await using Rig rig = await Rig.Create();
        await rig.Merged();
        string release = await Release(rig);
        string folder = rig.Worker.Of<BuildRelease>()[^1].OutputFolder;

        await rig.Send("manager", new SetReleaseState { ReleaseId = release, Retired = true });
        Assert.False(Directory.Exists(folder));
        Assert.Empty((await rig.Send("manager", new GetRelease { ReleaseId = release })).Files);
        await rig.Send("manager", new SetReleaseState { ReleaseId = release, Retired = false });
        BuildRelease rebuild = rig.Worker.Of<BuildRelease>()[^1];
        Publish(rig, rebuild);
        await rig.Pump();

        ReleaseView view = await rig.Send("manager", new GetRelease { ReleaseId = release });
        Assert.False(view.Summary.IsRetired);
        Assert.Single(view.Files);
    }
}
