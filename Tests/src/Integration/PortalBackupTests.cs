namespace Markwardt.Portal.Tests.Integration;

public sealed class PortalBackupTests : IDisposable
{
    private readonly TempFolder drive = new();
    private readonly FakeTime time = new();

    [Fact]
    public async Task BackupsAreMadeEachDayOnceTheyHaveASpaceAndTheLastSevenAreKept()
    {
        await using TestPortal portal = await TestPortal.Start(time, modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        IPortalBackups backups = portal.Services.GetRequiredService<IPortalBackups>();

        await backups.MakeDue();
        Assert.Empty(await backups.List());
        Assert.Null(await backups.Problem());
        Assert.True((await admin.Post($"{portal.StorageApi}/backup")).IsError);

        // Given a Space, one is made at once, and the warning says it is on the drive of the data.
        await portal.Assign(admin, "portal", "backups", await portal.Space(admin, "Backups", drive.File("backups")));
        Assert.Single(await backups.List());
        Assert.Contains("same drive", await backups.Problem());
        Assert.True((await admin.Read<MeView>($"{portal.Url}/_portal/viewer")).StorageWarning);

        await backups.MakeDue();
        Assert.Single(await backups.List());
        for (int day = 0; day < 9; day++)
        {
            time.Advance(TimeSpan.FromDays(1));
            await backups.MakeDue();
        }

        IReadOnlyList<StoredBackup> kept = await backups.List();
        Assert.Equal(7, kept.Count);
        string folder = drive.File($"backups/portal/backups/{kept[0].Name}");
        Assert.True(File.Exists(Path.Combine(folder, "portal.db")));
        Assert.True(Directory.Exists(Path.Combine(folder, "modules", "fixture")));
        Assert.True(File.Exists(drive.File("backups/portal/backups/deleted-accounts.json")));
        foreach (string path in Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories).Append(folder))
        {
            Assert.Equal((UnixFileMode)0, File.GetUnixFileMode(path) & ~(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute));
        }

        // A failing one is warned about, and leaves the others alone.
        File.Move(drive.File("backups/.portal-space"), drive.File("marker"));
        time.Advance(TimeSpan.FromDays(1));
        await backups.MakeDue();
        Assert.Contains("failing", await backups.Problem());
        File.Move(drive.File("marker"), drive.File("backups/.portal-space"));
        Assert.Equal(7, (await backups.List()).Count);
    }

    [Fact]
    public async Task ARestorePutsBackWhatWasThereAndKeepsWhatWasDeletedDeletedAndWhereDataIs()
    {
        await using TestPortal portal = await TestPortal.Start(time, modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        string keep = await portal.Account("kim@example.test", "Kim");
        string gone = await portal.Account("sam@example.test", "Sam");
        await File.WriteAllTextAsync(Path.Combine(portal.FixtureData, "kept"), "before");
        await portal.Assign(admin, "portal", "backups", await portal.Space(admin, "Backups", drive.File("backups")));
        StorageView view = await portal.Storage(admin);
        string backup = Assert.Single(view.Backups).Name;

        // Since the backup: a change, a new account, a deletion, the module's own data and data given another Space.
        IUserStore users = portal.Services.GetRequiredService<IUserStore>();
        await portal.Services.GetRequiredService<IAccountService>().SetName(keep, "Kimberly");
        await portal.Account("new@example.test", "New");
        await portal.Services.GetRequiredService<IAccountService>().Delete(gone);
        await File.WriteAllTextAsync(Path.Combine(portal.FixtureData, "kept"), "after");
        string files = await portal.Space(admin, "Files", drive.File("files"));
        await portal.Assign(admin, "fixture", "files", files);

        Assert.Contains("maintenance", (await admin.Post($"{portal.StorageApi}/restore", new RestoreRequest { Backup = backup })).Message);
        await portal.Maintain(admin, true, "Restoring.");
        Assert.Contains("no such backup", (await admin.Post($"{portal.StorageApi}/restore", new RestoreRequest { Backup = "../.." })).Message);
        IRestart restart = portal.Services.GetRequiredService<IRestart>();
        time.Advance(TimeSpan.FromMinutes(1));
        Reply restored = await admin.Do($"{portal.StorageApi}/restore", new RestoreRequest { Backup = backup });
        Assert.StartsWith("Restored.", restored.Message);
        for (int attempt = 0; !restart.IsRequested && attempt < 100; attempt++)
        {
            await Task.Delay(50);
        }

        Assert.True(restart.IsRequested);
        await portal.Restart();
        users = portal.Services.GetRequiredService<IUserStore>();

        // Still signed in and still in maintenance.
        Assert.True((await admin.Read<MeView>($"{portal.Url}/_portal/viewer")).SignedIn);
        Assert.True((await admin.Read<MeView>($"{portal.Url}/_portal/viewer")).InMaintenance);
        Assert.Equal("Kim", (await users.Find(keep))!.Name);
        Assert.Null(await users.FindByEmail("new@example.test"));
        Assert.Null(await users.Find(gone));
        Assert.Contains(await portal.Services.GetRequiredService<IDeletionList>().All(), record => record.UserId == gone);
        Assert.Equal("before", await File.ReadAllTextAsync(Path.Combine(portal.FixtureData, "kept")));
        Assert.Equal(drive.File("files/fixture/files"), portal.Spaces.Folder(new("fixture", "files")));

        // What was there before the restore is a backup of its own, which restores it again.
        view = await portal.Storage(admin);
        Assert.Contains(view.Backups, row => row.IsBeforeRestore);
        Assert.Null(view.BackupProblem is { } problem && problem.Contains("did not finish", StringComparison.Ordinal) ? problem : null);
    }

    public void Dispose()
        => drive.Dispose();
}
