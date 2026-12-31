namespace Markwardt.Portal.Tests.Integration;

public sealed class SpaceMoveTests : IDisposable
{
    private readonly TempFolder drive = new();
    private readonly TestFileTree tree = new();

    [Fact]
    public async Task DataMovesOnlyInMaintenanceAndArrivesAsItWas()
    {
        await using TestPortal portal = await Start();
        using Browser admin = await portal.Admin();
        string space = await portal.Space(admin, "Drive", drive.File("space"));
        string from = await Fill(portal);
        string separate = await portal.Space(admin, "Separate", drive.File("separate"));
        await portal.Assign(admin, "fixture", "files", separate, "apart");
        File.WriteAllText(Path.Combine(portal.Spaces.Folder(new("fixture", "files", "apart"))!, "data"), "apart");

        Assert.Contains("maintenance", (await portal.Assign(admin, "fixture", "files", space)).Message);
        Assert.Equal(from, portal.Spaces.Folder(new("fixture", "files", "one")));

        await portal.Maintain(admin, true);
        Assert.Equal("Moving the data.", (await portal.Assign(admin, "fixture", "files", space)).Message);
        await portal.Mover.Wait();
        Assert.Null(await portal.Mover.Failure());

        string to = portal.Spaces.Folder(new("fixture", "files", "one"))!;
        Assert.Equal(drive.File("space/fixture/files/one"), to);
        Assert.False(Directory.Exists(from));
        Assert.Equal("kept", File.ReadAllText(Path.Combine(to, "data")));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserExecute, File.GetUnixFileMode(Path.Combine(to, "locked")));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(Path.Combine(to, "run")));
        Assert.Equal("data", new FileInfo(Path.Combine(to, "link")).LinkTarget);

        // Two names of one file are still one file.
        File.AppendAllText(Path.Combine(to, "hard"), "!");
        Assert.Equal("kept!", File.ReadAllText(Path.Combine(to, "data")));
        Assert.Empty(Directory.EnumerateDirectories(drive.File("space/fixture/files"), ".moving-*"));

        // What was given a Space of its own stays there.
        Assert.Equal("apart", File.ReadAllText(drive.File("separate/fixture/files/apart/data")));
        Assert.False(Directory.Exists(drive.File("space/fixture/files/apart")));
    }

    [Fact]
    public async Task ACopyThatDiffersLeavesTheDataWhereItWas()
    {
        await using TestPortal portal = await Start();
        using Browser admin = await portal.Admin();
        string space = await portal.Space(admin, "Drive", drive.File("space"));
        string from = await Fill(portal);
        await portal.Maintain(admin, true);
        tree.Copied = (folder, _) =>
        {
            // Same size and time, other content.
            string copy = Path.Combine(folder, "one", "data");
            DateTime written = File.GetLastWriteTimeUtc(copy);
            File.WriteAllText(copy, "lost");
            File.SetLastWriteTimeUtc(copy, written);
            return Task.CompletedTask;
        };

        await portal.Assign(admin, "fixture", "files", space);
        await portal.Mover.Wait();

        Assert.Contains("differs", await portal.Mover.Failure());
        Assert.Equal(from, portal.Spaces.Folder(new("fixture", "files", "one")));
        Assert.Equal("kept", File.ReadAllText(Path.Combine(from, "data")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(drive.File("space/fixture/files")));
    }

    [Fact]
    public async Task ADriveThatGoesAwayMidMoveIsNotWrittenInItsPlace()
    {
        await using TestPortal portal = await Start();
        using Browser admin = await portal.Admin();
        string space = await portal.Space(admin, "Drive", drive.File("space"));
        string from = await Fill(portal);
        await portal.Maintain(admin, true);
        tree.Copied = (_, _) =>
        {
            File.Move(drive.File("space/.portal-space"), drive.File("marker"));
            return Task.CompletedTask;
        };

        await portal.Assign(admin, "fixture", "files", space);
        await portal.Mover.Wait();

        Assert.Contains("cannot be reached", await portal.Mover.Failure());
        Assert.Equal("kept", File.ReadAllText(Path.Combine(from, "data")));
        Assert.Equal(from, portal.Spaces.Folder(new("fixture", "files", "one")));

        // Once it is back, what was copied to it is cleared away.
        File.Move(drive.File("marker"), drive.File("space/.portal-space"));
        await portal.Mover.Recover();
        Assert.Empty(Directory.EnumerateFileSystemEntries(drive.File("space/fixture/files")));
    }

    [Fact]
    public async Task NothingIsWrittenOver()
    {
        await using TestPortal portal = await Start();
        using Browser admin = await portal.Admin();
        string space = await portal.Space(admin, "Drive", drive.File("space"));
        string from = await Fill(portal);
        Directory.CreateDirectory(drive.File("space/fixture/files/one"));
        File.WriteAllText(drive.File("space/fixture/files/one/other"), "other");
        await portal.Maintain(admin, true);

        Assert.Contains("already there", (await portal.Assign(admin, "fixture", "files", space)).Message);
        Assert.Equal("kept", File.ReadAllText(Path.Combine(from, "data")));
        Assert.Equal("other", File.ReadAllText(drive.File("space/fixture/files/one/other")));
    }

    [Fact]
    public async Task MaintenanceStaysOnWhileDataMovesAndAMoveCutOffByARestartLeavesTheDataWhereItWas()
    {
        await using TestPortal portal = await Start();
        using Browser admin = await portal.Admin();
        string space = await portal.Space(admin, "Drive", drive.File("space"));
        string from = await Fill(portal);
        await portal.Maintain(admin, true);
        TaskCompletionSource copied = new();
        tree.Copied = async (_, cancellation) =>
        {
            copied.SetResult();
            await Task.Delay(Timeout.Infinite, cancellation);
        };

        await portal.Assign(admin, "fixture", "files", space);
        await copied.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Contains("moving data", (await portal.Maintain(admin, false)).Message);
        Assert.Contains("moving data", (await admin.Post($"{portal.StorageApi}/spaces", new SpaceRequest { Name = "More", Path = drive.File("more") })).Message);
        Assert.True((await portal.Storage(admin)).IsMoving);
        Assert.Throws<PortalSpaceException>(() => portal.Spaces.Folder(new("fixture", "files", "one")));

        tree.Copied = null;
        await portal.Restart();

        Assert.Contains("interrupted", await portal.Mover.Failure());
        Assert.Equal(from, portal.Spaces.Folder(new("fixture", "files", "one")));
        Assert.Equal("kept", File.ReadAllText(Path.Combine(from, "data")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(drive.File("space/fixture/files")));
        using Browser again = await portal.SignedIn("admin@example.test");
        Assert.False((await portal.Maintain(again, false)).IsError);
    }

    [Fact]
    public async Task OldDataThatCouldNotBeDeletedGoesLaterExceptWhatChangedSince()
    {
        await using TestPortal portal = await Start();
        using Browser admin = await portal.Admin();
        string space = await portal.Space(admin, "Drive", drive.File("space"));
        string from = await Fill(portal);
        await portal.Maintain(admin, true);
        tree.KeepsOld = true;

        await portal.Assign(admin, "fixture", "files", space);
        await portal.Mover.Wait();
        Assert.Equal(drive.File("space/fixture/files/one"), portal.Spaces.Folder(new("fixture", "files", "one")));
        Assert.Equal("kept", File.ReadAllText(Path.Combine(from, "data")));

        File.WriteAllText(Path.Combine(from, "added"), "added since");
        tree.KeepsOld = false;
        await portal.Restart();

        Assert.Equal(["added"], Directory.EnumerateFileSystemEntries(from).Select(path => Path.GetFileName(path)));
        Assert.Contains("left in", await portal.Mover.Failure());
    }

    [Fact]
    public async Task AMoveCutOffWhileItWasPuttingCopiesInPlaceTakesThemBack()
    {
        await using TestPortal portal = await Start();
        using Browser admin = await portal.Admin();
        await portal.Space(admin, "Drive", drive.File("space"));
        string from = Path.GetDirectoryName(await Fill(portal))!;
        string to = Directory.CreateDirectory(drive.File("space/fixture/files")).FullName;

        // The state a crash between the renames leaves: checked, noted and in place, but not yet switched to.
        await tree.Copy([Path.Combine(from, "one")], to);
        IReadOnlyList<FileRecord> records = await tree.Verify(from, to, ["one"]);
        MoveJournal journal = new()
        {
            Id = "0123456789abcdef",
            Phase = MoveJournal.Placing,
            Parts = [new MovePart { From = from, To = to, Names = ["one"] }],
            Choices = [],
        };
        Directory.CreateDirectory(Path.Combine(portal.Config.DataFolder, "moves"));
        await File.WriteAllTextAsync(Path.Combine(portal.Config.DataFolder, "moves", $"{journal.Id}.json"), JsonSerializer.Serialize(new Dictionary<int, IReadOnlyList<FileRecord>> { [0] = records }));
        await portal.Services.GetRequiredService<ISettingsStore>().Set("spaces.move", JsonSerializer.Serialize(journal));

        await portal.Restart();

        Assert.Empty(Directory.EnumerateFileSystemEntries(to));
        Assert.Equal("kept", File.ReadAllText(Path.Combine(from, "one", "data")));
    }

    public void Dispose()
        => drive.Dispose();

    private Task<TestPortal> Start()
        => TestPortal.Start(modules: Published.Fixtures(), also: services => services.AddSingleton<IFileTree>(tree));

    // An item with what has to survive a move: permissions, links, a second name of a file and a folder that is read-only.
    private async Task<string> Fill(TestPortal portal)
    {
        string folder = portal.Spaces.Folder(new("fixture", "files", "one"))!;
        await File.WriteAllTextAsync(Path.Combine(folder, "data"), "kept");
        await File.WriteAllTextAsync(Path.Combine(folder, "run"), "#!/bin/sh\n");
        File.SetUnixFileMode(Path.Combine(folder, "run"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.CreateSymbolicLink(Path.Combine(folder, "link"), "data");
        using Process hard = Process.Start("ln", [Path.Combine(folder, "data"), Path.Combine(folder, "hard")]);
        await hard.WaitForExitAsync();
        string locked = Directory.CreateDirectory(Path.Combine(folder, "locked")).FullName;
        await File.WriteAllTextAsync(Path.Combine(locked, "object"), "object");
        File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        return folder;
    }
}
