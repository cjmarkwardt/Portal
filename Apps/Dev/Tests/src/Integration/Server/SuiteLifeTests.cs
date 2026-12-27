namespace Markwardt.Portal.Dev.Tests;

/// <summary>Backing up, restoring, retiring and deleting, against a real worker.</summary>
public sealed class SuiteLifeTests
{
    private static async Task<string> Backup(LiveRig live)
    {
        await live.Rig.Send("owner", new BackupNow { SuiteId = live.Rig.SuiteId });
        live.Rig.Time.Pass(TimeSpan.FromSeconds(1));
        return (await live.Rig.Send("owner", new GetSuiteSettings { SuiteId = live.Rig.SuiteId })).Backups[0];
    }

    [Fact]
    public async Task RestoringABackupTakesTheCopiesOfChangesBackToo()
    {
        await using LiveRig live = await LiveRig.Create();
        Rig rig = live.Rig;
        await live.Merged("write a.txt 1");
        string change = await rig.Report();
        await live.Work(change, "write b.txt early");
        string backup = await Backup(live);
        await live.Work(change, "write c.txt late");
        await live.Merged("write d.txt late");

        await rig.Send("owner", new RestoreSuiteBackup { SuiteId = rig.SuiteId, Backup = backup });
        await live.Work(change, "write e.txt after");

        Assert.Equal("early", await live.Read("b.txt", change));
        Assert.Null(await live.Read("c.txt", change));
        Assert.Null(await live.Read("d.txt"));
        await live.Merge(change);
        Assert.Equal("after", await live.Read("e.txt"));
        Assert.Null(await live.Read("c.txt"));
    }

    [Fact]
    public async Task ASuiteWhoseFolderIsLostIsMadeAgainFromABackup()
    {
        await using LiveRig live = await LiveRig.Create();
        Rig rig = live.Rig;
        await live.Merged("write a.txt 1");
        string change = await rig.Report();
        await live.Work(change, "write b.txt 2\nrun head -c 6000000 /dev/zero > big.bin");
        string twin = await rig.Report();
        await live.Work(twin, "run head -c 7000000 /dev/zero > big.bin");
        Assert.Contains("big.bin", (await rig.Change(twin)).ConflictWarning, StringComparison.Ordinal);
        string backup = await Backup(live);
        string lost = Path.Combine(rig.Folder, "suite");
        await rig.Send("owner", new SetSuiteState { SuiteId = rig.SuiteId, State = LifeState.Retired });
        await rig.Send("owner", new DeleteSuite { SuiteId = rig.SuiteId });
        Assert.False(Directory.Exists(lost));
        string folder = Path.Combine(rig.Folder, "backup", rig.SuiteId, backup);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new RestoreBackup { BackupFolder = folder, Location = Path.Combine(rig.Folder, "restored") }));

        string id = (await rig.Send("owner", new RestoreBackup { BackupFolder = folder, Location = Path.Combine(rig.Folder, "restored") })).Id;
        await rig.Send("owner", new SetSuiteState { SuiteId = id, State = LifeState.Active });

        Assert.Equal(rig.SuiteId, id);
        Assert.Equal("1", await live.Read("a.txt"));
        await live.Work(change, "write c.txt 3");
        Assert.Equal("2", await live.Read("b.txt", change));
        await live.Merge(change);
        Assert.Equal("3", await live.Read("c.txt"));
        FileList files = await rig.Send("developer", new ListFiles { Target = new() { ProductId = rig.ProductId, LineId = rig.LineId }, Path = "" });
        Assert.Equal(6_000_000, files.Files.Single(file => file.Name == "big.bin").Size);
    }

    [Fact]
    public async Task AProductIsRetiredAndDeletedWithWhatItHas()
    {
        await using LiveRig live = await LiveRig.Create();
        Rig rig = live.Rig;
        string open = await rig.Report();
        await live.Work(open, "write a.txt 1");
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new DeleteProduct { ProductId = rig.ProductId }));

        await rig.Send("owner", new SetProductState { ProductId = rig.ProductId, State = LifeState.Retired });
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new SendPrompt { ChangeId = open, Text = "write b.txt 2" }));
        await rig.Send("owner", new DeleteProduct { ProductId = rig.ProductId });

        await live.Until(() => Task.FromResult(!Directory.Exists(Path.Combine(live.SuiteData, "repos", rig.ProductId + ".git")) && !Directory.Exists(Path.Combine(live.SuiteData, "copies", open))), "the repository to go");
        Assert.Empty((await rig.Send("owner", new GetSuite { SuiteId = rig.SuiteId })).Products);
    }

    [Fact]
    public async Task ResourcesAreMeasured()
    {
        await using LiveRig live = await LiveRig.Create();

        ResourceUse use = await live.Rig.Send("owner", new GetResources { SuiteId = live.Rig.SuiteId });

        Assert.True(use is { MemoryBytes: > 0, DiskBytes: > 0, Cpus: > 0 });
    }
}
