namespace Markwardt.Portal.Dev.Tests;

/// <summary>The backups portal admins manage, and suites kept in the portal's Spaces.</summary>
public sealed class BackupTests
{
    [Fact]
    public async Task OnlyPortalAdminsManageThem()
    {
        await using Rig rig = await Rig.Create();
        string backup = await rig.BackUp();

        await Refused(() => rig.Send("owner", new GetBackups()));
        await Refused(() => rig.Send("owner", new SetBackupHours { Hours = 1 }));
        await Refused(() => rig.Send("owner", new SetBackupLeftOut { SuiteId = rig.SuiteId, IsLeftOut = true }));
        await Refused(() => rig.Send("owner", new BackupNow { SuiteId = rig.SuiteId }));
        await Refused(() => rig.Send("owner", new RestoreSuiteBackup { SuiteId = rig.SuiteId, Backup = backup }));
    }

    [Fact]
    public async Task NoneAreMadeUntilTheyHaveASpace()
    {
        await using Rig rig = await Rig.Create();
        rig.Spaces.HasBackups = false;

        await rig.Tick();

        Assert.False((await rig.Admin(new GetBackups())).IsAvailable);
        await Assert.ThrowsAsync<DevException>(() => rig.Admin(new BackupNow { SuiteId = rig.SuiteId }));
        Assert.Empty(rig.Worker.Of<BackUpSuite>());

        rig.Spaces.HasBackups = true;
        rig.Time.Pass(TimeSpan.FromMinutes(1));
        await rig.Tick();

        Assert.Single(rig.Worker.Of<BackUpSuite>());
    }

    [Fact]
    public async Task TheyAreDailyUnlessSetOtherwiseAndTheLastSevenAreKept()
    {
        await using Rig rig = await Rig.Create();
        await rig.Tick();
        rig.Time.Pass(TimeSpan.FromHours(23));
        await rig.Tick();
        Assert.Single(await rig.Backups());

        rig.Time.Pass(TimeSpan.FromHours(2));
        await rig.Tick();
        Assert.Equal(2, (await rig.Backups()).Count);

        await rig.Admin(new SetBackupHours { Hours = 1 });
        foreach (int _ in Enumerable.Range(0, 8))
        {
            rig.Time.Pass(TimeSpan.FromHours(1.5));
            await rig.Tick();
        }

        Assert.Equal(7, (await rig.Backups()).Count);
        Assert.Equal(1, (await rig.Admin(new GetBackups())).Hours);
        await Assert.ThrowsAsync<DevException>(() => rig.Admin(new SetBackupHours { Hours = 0 }));
    }

    [Fact]
    public async Task ASuiteLeftOutIsNotBackedUp()
    {
        await using Rig rig = await Rig.Create();
        await rig.Admin(new SetBackupLeftOut { SuiteId = rig.SuiteId, IsLeftOut = true });

        await rig.Tick();

        Assert.Empty(rig.Worker.Of<BackUpSuite>());
        Assert.True(Assert.Single((await rig.Admin(new GetBackups())).Suites).IsLeftOut);
    }

    [Fact]
    public async Task AFailureWarnsAdminsAndOwners()
    {
        await using Rig rig = await Rig.Create();
        rig.AddUser("admin", true);
        rig.Worker.Answers[typeof(BackUpSuite)] = _ => throw new DevException("The disk is full.");

        await rig.Tick();
        rig.Time.Pass(TimeSpan.FromDays(2));
        await rig.Tick();

        foreach (string user in (string[])["owner", "admin"])
        {
            PortalNotice told = Assert.Single(rig.Notices.Of(user));
            Assert.Equal(("backups", "Suite", $"_/suites/{rig.SuiteId}"), (told.Kind, told.Title, told.Path));
            Assert.Contains("The disk is full.", told.Text, StringComparison.Ordinal);
        }

        Assert.Single(rig.Notices.Sent, item => item.UserId == "owner");
        Assert.DoesNotContain(rig.Notices.Sent, item => item.UserId == "manager");
        Assert.Contains("The disk is full.", (await rig.Send("owner", new GetSuite { SuiteId = rig.SuiteId })).BackupWarning, StringComparison.Ordinal);
        Assert.Null((await rig.Send("manager", new GetSuite { SuiteId = rig.SuiteId })).BackupWarning);
    }

    [Fact]
    public async Task ThoseOfADeletedSuiteAreKeptNinetyDaysAndNothingElseGoesWithThem()
    {
        await using Rig rig = await Rig.Create();
        await rig.BackUp();
        string folder = rig.Spaces.At("backups", rig.SuiteId);
        string foreign = Path.Combine(folder, "mine.txt");
        await File.WriteAllTextAsync(foreign, "x");
        await rig.Send("owner", new SetSuiteState { SuiteId = rig.SuiteId, State = LifeState.Retired });
        await rig.Send("owner", new DeleteSuite { SuiteId = rig.SuiteId });
        Assert.All((string[])["repositories", "releases", "attachments"], group => Assert.False(Directory.Exists(rig.Spaces.At(group, rig.SuiteId))));

        rig.Time.Pass(TimeSpan.FromDays(89));
        await rig.Tick();

        DeletedBackups kept = Assert.Single((await rig.Admin(new GetBackups())).Deleted);
        Assert.Equal(("Suite", 1), (kept.Name, kept.Backups.Count));

        rig.Time.Pass(TimeSpan.FromDays(2));
        await rig.Tick();

        Assert.Empty((await rig.Admin(new GetBackups())).Deleted);
        Assert.Equal([foreign], Directory.EnumerateFileSystemEntries(folder));
    }

    [Fact]
    public async Task ASuiteWhoseDriveIsAwayIsUnavailableAndNotStartedAnew()
    {
        await using Rig rig = await Rig.Create();
        string folder = rig.SuiteFolder();
        Directory.Move(folder, folder + ".away");
        await rig.Restart();

        Assert.Empty((await rig.Send("owner", new ListSuites())).Suites);
        await rig.Tick();

        Assert.False(File.Exists(Path.Combine(folder, "suite.db")));
        Assert.Equal(rig.SuiteId, Assert.Single(await rig.Get<IPortalModuleHooks>().DataItems()).Id);

        Directory.Delete(folder, true);
        Directory.Move(folder + ".away", folder);

        Assert.Equal(rig.SuiteId, Assert.Single((await rig.Send("owner", new ListSuites())).Suites).Id);
    }

    [Fact]
    public async Task NewSuitesNeedRoomAndARefusedOneLeavesNoFolder()
    {
        await using Rig rig = await Rig.Create();
        rig.Spaces.Full.Add("repositories");

        DevException refused = await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new CreateSuite { Name = "Other" }));

        Assert.Equal("There is no room left.", refused.Message);
        Assert.Single(await rig.Spaces.Items("repositories"));
        await rig.Report();
    }

    [Fact]
    public async Task ASuiteNamesItsGroupsAndItsBackupsToThePortal()
    {
        await using Rig rig = await Rig.Create();

        PortalDataItem item = Assert.Single(await rig.Get<IPortalModuleHooks>().DataItems());

        Assert.Equal((rig.SuiteId, "Suite", "backups"), (item.Id, item.Name, item.BackupGroup));
        Assert.Equal(["repositories", "releases", "attachments"], item.Groups);
    }

    [Fact]
    public async Task ASuiteMadeSinceTheListWasBackedUpIsListedAgain()
    {
        await using Rig rig = await Rig.Create();
        IPortalModuleHooks hooks = rig.Get<IPortalModuleHooks>();
        string folder = Directory.CreateDirectory(Path.Combine(rig.Folder, "portal-backup")).FullName;
        await hooks.Backup(folder);
        string later = (await rig.Send("owner", new CreateSuite { Name = "Later" })).Id;

        await hooks.Restore(folder);

        Assert.Equal([later, rig.SuiteId], (await rig.Send("owner", new ListSuites())).Suites.Select(suite => suite.Id));
    }

    [Fact]
    public async Task OneThatWasCutOffIsGoneOnFromAndIsNoBackupUntilThen()
    {
        await using Rig rig = await Rig.Create();
        string attached = Path.Combine(Directory.CreateDirectory(Path.Combine(rig.Spaces.At("attachments", rig.SuiteId), "kept")).FullName, "a.txt");
        await File.WriteAllTextAsync(attached, "attached");
        rig.Worker.Answers[typeof(BackUpSuite)] = request =>
        {
            string folder = ((BackUpSuite)request).Destination;
            Assert.True(File.Exists(Path.Combine(folder, "records", "suite.db")));
            File.WriteAllText(Path.Combine(folder, "had.txt"), "x");
            throw new DevException("The disk is full.");
        };
        await Assert.ThrowsAsync<DevException>(() => rig.Admin(new BackupNow { SuiteId = rig.SuiteId }));
        Assert.Empty(await rig.Backups());

        rig.Worker.Answers.Remove(typeof(BackUpSuite));
        rig.Time.Pass(TimeSpan.FromMinutes(1));
        string made = await rig.BackUp();

        string root = rig.Spaces.At("backups", rig.SuiteId);
        Assert.Equal([made], Directory.EnumerateDirectories(root).Select(path => Path.GetFileName(path)));
        Assert.True(File.Exists(Path.Combine(root, made, "had.txt")));
        Assert.False(Directory.Exists(Path.Combine(root, made, "records")));
        Assert.Equal("attached", await File.ReadAllTextAsync(Path.Combine(root, made, "attachments", "kept", "a.txt")));
    }

    [Fact]
    public async Task OneIsMadeAgainOfWhatIsLeftWhenAProductIsDeletedMeanwhile()
    {
        await using Rig rig = await Rig.Create();
        string product = (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Gone", Kind = ProductKind.Rolling })).Id;
        bool isDeleted = false;
        rig.Worker.Answers[typeof(BackUpSuite)] = _ =>
        {
            if (!isDeleted)
            {
                isDeleted = true;
                rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Products.Remove(product)).Wait();
            }

            return new Done();
        };

        await rig.BackUp();

        Assert.Equal(2, rig.Worker.Of<BackUpSuite>().Count);
    }

    private static async Task Refused<T>(Func<Task<T>> action)
        => Assert.Equal(403, (await Assert.ThrowsAsync<DevException>(action)).Status);
}
