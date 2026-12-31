namespace Markwardt.Portal.Tests.Unit;

public sealed class PortalUpdaterTests : IDisposable
{
    private readonly TempFolder folder = new();
    private readonly Mock<IReleaseSource> releases = new();
    private readonly Mock<ISettingsStore> settings = new();
    private readonly string executable;

    public PortalUpdaterTests()
    {
        executable = folder.File("Markwardt.Portal");
        File.WriteAllText(executable, "old");
        releases.Setup(r => r.Download(It.IsAny<ReleaseAsset>(), It.IsAny<string>(), default))
            .Returns<ReleaseAsset, string, CancellationToken>((_, path, _) => File.WriteAllTextAsync(path, "new"));
    }

    public void Dispose()
        => folder.Dispose();

    [Fact]
    public async Task AnUpdateIsSwappedInAndCanBeTakenBack()
    {
        Release("2.0.0");
        PortalUpdater updater = Updater();

        Assert.False(updater.Apply());
        Assert.Equal("old", File.ReadAllText(executable));
        Assert.Null(updater.QueuedExecutable);
        await updater.Stage();
        await Assert.ThrowsAsync<PortalException>(() => updater.Stage());
        Assert.Equal(("2.0.0", $"{executable}.new"), (updater.Queued, updater.QueuedExecutable));

        // What is queued is still so for a portal started afresh.
        updater = Updater();
        Assert.True(updater.Apply());
        Assert.Null(updater.Queued);

        Assert.Equal("new", File.ReadAllText(executable));
        Assert.Equal("old", File.ReadAllText($"{executable}.previous"));
        Assert.Equal("2.0.0", File.ReadAllText(folder.File("update.pending")));
    }

    [Fact]
    public async Task AQueuedUpdateCanBeDropped()
    {
        Release("2.0.0");
        PortalUpdater updater = Updater();
        await updater.Stage();

        await updater.Cancel();

        Assert.Null(updater.Queued);
        Assert.False(updater.Apply());
        Assert.False(File.Exists($"{executable}.new"));
    }

    [Theory]
    [InlineData(1, "new")]
    [InlineData(2, "old")]
    public void TheRecoveryScriptPutsAQueuedVersionInPlace(int starts, string expected)
    {
        File.WriteAllText($"{executable}.new", "new");
        File.WriteAllText(folder.File("update.queued"), "2.0.0");

        Recover(starts);

        Assert.Equal(expected, File.ReadAllText(executable));
        Assert.False(File.Exists($"{executable}.new"));
    }

    [Fact]
    public async Task OnlyANewerReleaseIsInstalled()
    {
        Release("1.0.0");
        await Assert.ThrowsAsync<PortalException>(() => Updater().Stage());
        releases.Setup(r => r.Latest("cjmarkwardt/Portal", default)).ReturnsAsync(new ReleaseInfo { Version = "2.0.0" });
        await Assert.ThrowsAsync<PortalException>(() => Updater().Stage());
        releases.Setup(r => r.Latest("cjmarkwardt/Portal", default)).ReturnsAsync((ReleaseInfo?)null);
        await Assert.ThrowsAsync<PortalException>(() => Updater().Stage());
    }

    [Fact]
    public async Task ADevelopmentBuildDoesNotUpdateItself()
    {
        PortalUpdater updater = Updater(installed: false);

        Assert.False(updater.CanUpdate);
        await Assert.ThrowsAsync<PortalException>(() => updater.Stage());
        await updater.Started();
    }

    [Fact]
    public async Task StartingRecordsATakenBackUpdate()
    {
        File.WriteAllText(folder.File("update.failed"), "2.0.0\n");
        await Updater().Started();

        settings.Verify(s => s.Set("update.failure", It.Is<string>(text => text.Contains("2.0.0")), default));
        Assert.False(File.Exists(folder.File("update.failed")));
    }

    [Fact]
    public async Task AnUpdateCanBeUndoneUntilItIsConfirmed()
    {
        Release("3.0.0");
        PortalUpdater updater = Updater();
        Assert.False(updater.IsUnconfirmed);
        await updater.Note("nothing to note");
        Assert.False(File.Exists(folder.File("update.pending")));

        // As the recovery script leaves it before the new version starts for the first time.
        File.WriteAllText(folder.File("update.pending"), "1.0.0");
        File.WriteAllText(folder.File("update.attempted"), string.Empty);
        Assert.Equal((true, true), (updater.IsUnconfirmed, updater.CanUndo));
        await Assert.ThrowsAsync<PortalException>(() => updater.Stage());
        await updater.Note("Dev did not start:\nbroken.");
        Assert.Equal("1.0.0 (Dev did not start: broken)", File.ReadAllText(folder.File("update.pending")));

        // Stopped by hand before it was confirmed, the version is not held to have failed.
        updater.Interrupted();
        Assert.Equal((true, false), (updater.IsUnconfirmed, updater.CanUndo));

        updater.Confirm();
        Assert.False(updater.IsUnconfirmed);
        Assert.False(File.Exists(folder.File("update.pending")));
    }

    [Fact]
    public async Task CheckingRemembersTheNewestVersion()
    {
        Release("2.0.0");
        settings.Setup(s => s.Get("update.latest", default)).ReturnsAsync("2.0.0");
        PortalUpdater updater = Updater();

        await updater.Check();

        settings.Verify(s => s.Set("update.latest", "2.0.0", default));
        Assert.Equal("2.0.0", await updater.Latest());
        Assert.Null(await updater.Failure());
        Assert.Equal("1.0.0", updater.Version);
    }

    [Theory]
    [InlineData(1, "new", false)]
    [InlineData(2, "old", true)]
    public void TheRecoveryScriptRestoresAVersionThatNeverStarted(int starts, string expected, bool failed)
    {
        File.WriteAllText(executable, "new");
        File.WriteAllText($"{executable}.previous", "old");
        File.WriteAllText(folder.File("update.pending"), "2.0.0");

        Recover(starts);

        Assert.Equal(expected, File.ReadAllText(executable));
        Assert.Equal(failed, File.Exists(folder.File("update.failed")));
    }

    private void Recover(int starts)
    {
        File.WriteAllText(folder.File("recover.sh"), Installer.RecoverScript);
        for (int start = 0; start < starts; start++)
        {
            using Process script = Process.Start("/bin/sh", [folder.File("recover.sh")]);
            script.WaitForExit();
            Assert.Equal(0, script.ExitCode);
        }
    }

    private PortalUpdater Updater(bool installed = true)
        => new(releases.Object, settings.Object, new PortalInstallation { Executable = installed ? executable : null, Version = "1.0.0" }, Make.Config());

    private void Release(string version)
        => releases.Setup(r => r.Latest("cjmarkwardt/Portal", default))
            .ReturnsAsync(new ReleaseInfo { Version = version, Assets = [new ReleaseAsset { Name = "Markwardt.Portal", Url = "u", Size = 3 }] });
}
