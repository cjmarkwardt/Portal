namespace Markwardt.Portal.Dev.Tests;

/// <summary>Deleting the suites made before the portal had Spaces, and nothing that is not theirs.</summary>
public sealed class LegacyUpgradeTests
{
    private static readonly string stamp = "20260101-000000-000";

    [Fact]
    public async Task AnOldSuiteGoesWithItsFilesAndBackupsAndNothingElseDoes()
    {
        await using Rig rig = await Rig.Create();
        Old old = await Old.Make(rig);
        await rig.Store.Run(() => rig.Store.Global.Notifications.Add(new() { Id = "n", UserId = "owner", Title = "Old", Text = "Old", Url = $"suites/{old.Id}", Time = rig.Time.GetUtcNow() }));

        await rig.Get<IPortalModuleHooks>().Settled();

        Assert.All(old.Own, path => Assert.False(Path.Exists(path), path));
        Assert.All(old.Foreign, path => Assert.True(File.Exists(path), path));
        Assert.Null(rig.Store.Global.Suites.Find(old.Id));
        Assert.DoesNotContain(rig.Store.Global.Notifications, item => item.UserId == "owner" && item.Url == $"suites/{old.Id}");
        Assert.Equal(old.Location, Assert.Single(rig.Worker.Of<DeleteSuiteData>()).Suite.Location);
        ControlData told = Assert.Single(rig.Store.Global.Controls, control => control.Job?.Kind == RunnerJobKind.DropSuite);
        Assert.Equal((rig.Runner.Id, old.Id), (told.ComputerId, told.Job!.SuiteId));

        // What is installed carries over.
        Assert.NotNull(rig.Store.Global.Runners.Find(rig.Runner.Id));
        Assert.NotNull(rig.Store.Global.Engines.Find(rig.EngineId));
        Assert.NotNull(rig.Store.Global.Agents.Find(rig.Agent.AgentId));
        Assert.Equal(rig.SuiteId, Assert.Single((await rig.Send("owner", new ListSuites())).Suites).Id);
    }

    [Fact]
    public async Task AWorkerThatIsNotUpYetIsTriedAgainWithinAMinute()
    {
        await using Rig rig = await Rig.Create();
        Old old = await Old.Make(rig);
        rig.Worker.Answers[typeof(DeleteSuiteData)] = _ => throw new DevException("The Dev worker cannot be reached.");
        await rig.Get<IPortalModuleHooks>().Settled();
        await rig.Tick();
        Assert.NotNull(rig.Store.Global.Suites.Find(old.Id));

        rig.Worker.Answers.Remove(typeof(DeleteSuiteData));
        rig.Time.Pass(TimeSpan.FromMinutes(1));
        await rig.Tick();

        Assert.Null(rig.Store.Global.Suites.Find(old.Id));
        Assert.All(old.Own, path => Assert.False(Path.Exists(path), path));
    }

    [Fact]
    public async Task NothingGoesWhileTheUpdateCanStillBeUndone()
    {
        await using Rig rig = await Rig.Create();
        rig.IsSettled = false;
        Old old = await Old.Make(rig);

        await rig.Get<IPortalModuleHooks>().Settled();
        await rig.Tick();

        Assert.All(old.Own.Concat(old.Foreign), path => Assert.True(Path.Exists(path), path));
        Assert.NotNull(rig.Store.Global.Suites.Find(old.Id));
        Assert.Empty(rig.Worker.Of<DeleteSuiteData>());

        rig.IsSettled = true;
        rig.Time.Pass(TimeSpan.FromDays(1));
        await rig.Tick();

        Assert.All(old.Own, path => Assert.False(Path.Exists(path), path));
    }

    [Fact]
    public async Task ARunnerIsToldOnceItKnowsHowToDropASuite()
    {
        await using Rig rig = await Rig.Create();
        Old old = await Old.Make(rig);
        await rig.Get<IPortalModuleHooks>().Settled();
        IRunnerService runners = rig.Get<IRunnerService>();
        string current = rig.Get<IRunnerDownloads>().Version("linux");
        Assert.NotEmpty(current);

        RunnerJobs early = await runners.Poll(rig.Runner.Id, Rig.AppUrl, new() { Version = "1", IsIsolationReady = true, ActiveJobIds = [], Engines = -1 });
        RunnerJobs updated = await runners.Poll(rig.Runner.Id, Rig.AppUrl, new() { Version = current, IsIsolationReady = true, ActiveJobIds = [], Engines = -1 });

        Assert.DoesNotContain(early.Jobs, job => job.Kind == RunnerJobKind.DropSuite);
        Assert.Equal(old.Id, Assert.Single(updated.Jobs, job => job.Kind == RunnerJobKind.DropSuite).SuiteId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFolderThatDoesNotProvablyHoldTheSuiteIsLeftAsItIs(bool hasRecords)
    {
        await using Rig rig = await Rig.Create();
        Old old = await Old.Make(rig, recordsOf: hasRecords ? Ids.New() : null);
        if (!hasRecords)
        {
            File.Delete(Path.Combine(old.Location, "suite.db"));
        }

        await rig.Get<IPortalModuleHooks>().Settled();

        Assert.All(old.Own.Where(path => hasRecords || !path.EndsWith("suite.db", StringComparison.Ordinal)), path => Assert.True(Path.Exists(path), path));
        Assert.All(old.Foreign, path => Assert.True(File.Exists(path), path));
        Assert.Empty(rig.Worker.Of<DeleteSuiteData>());
    }

    [Fact]
    public async Task BackupsOnADriveThatIsAwayAreWaitedFor()
    {
        await using Rig rig = await Rig.Create();
        Old old = await Old.Make(rig);
        string away = old.Backups + ".away";
        Directory.Move(old.Backups, away);

        await rig.Get<IPortalModuleHooks>().Settled();

        Assert.NotNull(rig.Store.Global.Suites.Find(old.Id));
        Assert.True(File.Exists(Path.Combine(old.Location, "suite.db")));

        Directory.Move(away, old.Backups);
        await rig.Get<IPortalModuleHooks>().Settled();

        Assert.Null(rig.Store.Global.Suites.Find(old.Id));
        Assert.All(old.Own, path => Assert.False(Path.Exists(path), path));
    }

    // A suite as it was made before: in a folder of its own, with backups in another, both holding others' files too.
    private sealed record Old(string Id, string Location, string Backups, IReadOnlyList<string> Own, IReadOnlyList<string> Foreign)
    {
        public static async Task<Old> Make(Rig rig, string? recordsOf = null)
        {
            string id = Ids.New();
            string location = Path.Combine(rig.Folder, "old");
            string backups = Path.Combine(rig.Folder, "old-backups");
            string other = Ids.New();
            string[] own =
            [
                Put(location, "releases", Ids.New(), "app.dll"),
                Put(location, "attachments", Ids.New()),
                Put(location, "zips", $"{Ids.New()}.zip"),
                Put(backups, id, stamp, "suite.db"),
                Path.Combine(location, "suite.db"),
            ];
            string[] foreign =
            [
                Put(location, "notes.txt"),
                Put(location, "releases", "mine.txt"),
                Put(location, "other", "file"),
                Put(backups, "readme.txt"),
                Put(backups, id, "mine", "file"),
                Put(backups, other, stamp, "suite.db"),
            ];
            SuiteState state = new(recordsOf ?? id, location);
            state.Data.Name = "Old";
            state.Data.BackupLocation = backups;
            state.Data.LastBackup = rig.Time.GetUtcNow();
            await new Database().Save(state.File, [.. state.All.SelectMany(documents => documents.Commit())]);
            await rig.Store.Run(() => rig.Store.Global.Suites.Add(new() { Id = id, Name = "Old", Location = location }));
            return new(id, location, backups, own, foreign);
        }

        private static string Put(params string[] parts)
        {
            string file = Path.Combine(parts);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "x");
            return file;
        }
    }
}
