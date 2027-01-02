namespace Markwardt.Portal.Tests.Integration;

public sealed class SpaceMoveTests : IDisposable
{
    private readonly TempFolder drive = new();
    private readonly TestFileTree tree = new();
    private readonly TestDrives drives = new();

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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMoveCutOffWhileItWasPuttingCopiesInPlaceTakesThemBack(bool isOld)
    {
        await using TestPortal portal = await Start();
        using Browser admin = await portal.Admin();
        await portal.Space(admin, "Drive", drive.File("space"));
        string from = Path.GetDirectoryName(await Fill(portal))!;
        string to = Directory.CreateDirectory(drive.File("space/fixture/files")).FullName;

        // The state a crash between the renames leaves: checked, noted and in place, but not yet switched to.
        List<FileRecord> records = await tree.CopyRecorded(from, to, ["one"]).ToListAsync();
        MoveJournal journal = Cut(from, to);
        string moves = Directory.CreateDirectory(Path.Combine(portal.Config.DataFolder, "moves")).FullName;
        if (isOld)
        {
            // As the version before noted it: all in one document, folders ahead of what is in them.
            records.Reverse();
            await File.WriteAllTextAsync(Path.Combine(moves, $"{journal.Id}.json"), JsonSerializer.Serialize(new Dictionary<int, IReadOnlyList<FileRecord>> { [0] = records }));
        }
        else
        {
            await File.WriteAllLinesAsync(Path.Combine(moves, $"{journal.Id}-0.jsonl"), records.Select(record => JsonSerializer.Serialize(record)));
        }

        await portal.Services.GetRequiredService<ISettingsStore>().Set("spaces.move", JsonSerializer.Serialize(journal));

        await portal.Restart();

        Assert.Empty(Directory.EnumerateFileSystemEntries(to));
        Assert.Equal("kept", File.ReadAllText(Path.Combine(from, "one", "data")));
        Assert.Empty(Directory.EnumerateFiles(moves));
    }

    [Fact]
    public async Task WithinADriveDataIsRenamedRatherThanCopied()
    {
        await using TestPortal portal = await Start();
        using Browser admin = await portal.Admin();
        string space = await portal.Space(admin, "Drive", drive.File("space"));
        string from = await Fill(portal);
        FileFacts before = UnixFiles.Look(Path.Combine(from, "data"))!;
        await portal.Maintain(admin, true);
        drives.IsOne = true;

        // No room is needed for it.
        await portal.Services.GetRequiredService<ISpaces>().SetMinimum(1_000_000);
        Assert.Equal("Moving the data.", (await portal.Assign(admin, "fixture", "files", space)).Message);
        await portal.Mover.Wait();

        Assert.Null(await portal.Mover.Failure());
        string to = portal.Spaces.Folder(new("fixture", "files", "one"))!;
        Assert.Equal(drive.File("space/fixture/files/one"), to);
        Assert.Equal(before, UnixFiles.Look(Path.Combine(to, "data")));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserExecute, File.GetUnixFileMode(Path.Combine(to, "locked")));
        Assert.False(Directory.Exists(from));
        Assert.Equal(["one"], Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(to)!).Select(path => Path.GetFileName(path)));
    }

    [Fact]
    public async Task ARenameThatCrossesDrivesAfterAllIsUndoneAndTheDataCopied()
    {
        await using TestPortal portal = await Start();
        using Browser admin = await portal.Admin();
        string space = await portal.Space(admin, "Drive", drive.File("space"));
        string from = await Fill(portal);
        string other = portal.Spaces.Folder(new("fixture", "files", "two"))!;
        await File.WriteAllTextAsync(Path.Combine(other, "data"), "other");
        ulong number = UnixFiles.Look(Path.Combine(from, "data"))!.Number;
        await portal.Maintain(admin, true);
        drives.IsOne = true;
        bool wasRenamed = false;
        tree.Renaming = (path, _) => wasRenamed |= path == from;
        tree.Crosses = path => path == other;

        await portal.Assign(admin, "fixture", "files", space);
        await portal.Mover.Wait();

        Assert.True(wasRenamed);
        Assert.Null(await portal.Mover.Failure());
        string to = drive.File("space/fixture/files");
        Assert.NotEqual(number, UnixFiles.Look(Path.Combine(to, "one", "data"))!.Number);
        Assert.Equal(("kept", "other"), (File.ReadAllText(Path.Combine(to, "one", "data")), File.ReadAllText(Path.Combine(to, "two", "data"))));
        Assert.Equal(["one", "two"], Directory.EnumerateFileSystemEntries(to).Select(path => Path.GetFileName(path)).Order());
        Assert.False(Directory.Exists(from));
        Assert.False(Directory.Exists(other));
    }

    [Fact]
    public async Task ARenameThatFailsHalfwayIsTakenBack()
    {
        await using TestPortal portal = await Start();
        using Browser admin = await portal.Admin();
        string space = await portal.Space(admin, "Drive", drive.File("space"));
        string from = await Fill(portal);
        string other = portal.Spaces.Folder(new("fixture", "files", "two"))!;
        await File.WriteAllTextAsync(Path.Combine(other, "data"), "other");
        await portal.Maintain(admin, true);
        drives.IsOne = true;
        tree.Renaming = (path, _) =>
        {
            if (path == other)
            {
                throw new IOException("The test lets it fail.");
            }
        };

        await portal.Assign(admin, "fixture", "files", space);
        await portal.Mover.Wait();

        Assert.Contains("lets it fail", await portal.Mover.Failure());
        Assert.Equal(from, portal.Spaces.Folder(new("fixture", "files", "one")));
        Assert.Equal(("kept", "other"), (File.ReadAllText(Path.Combine(from, "data")), File.ReadAllText(Path.Combine(other, "data"))));
        Assert.Empty(Directory.EnumerateFileSystemEntries(drive.File("space/fixture/files")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMoveCutOffBetweenRenamesIsTakenBackOnceTheSpaceIsThere(bool isLookedFor)
    {
        await using TestPortal portal = await Start();
        using Browser admin = await portal.Admin();
        await portal.Space(admin, "Drive", drive.File("space"));
        string one = await Fill(portal);
        string from = Path.GetDirectoryName(one)!;
        Directory.CreateDirectory(Path.Combine(from, "two"));
        await File.WriteAllTextAsync(Path.Combine(from, "two", "data"), "other");
        string to = Directory.CreateDirectory(drive.File("space/fixture/files")).FullName;
        MoveJournal journal = Cut(from, to, "one", "two");
        journal = journal with { Parts = [journal.Parts[0] with { IsRenamed = true }] };
        await portal.Services.GetRequiredService<ISettingsStore>().Set("spaces.move", JsonSerializer.Serialize(journal));
        Directory.Move(one, Path.Combine(to, "one"));
        if (isLookedFor)
        {
            // Something asked for the folder before the move was cleared up.
            Directory.CreateDirectory(one);
        }

        await portal.Restart();

        Assert.Equal(("kept", "other"), (File.ReadAllText(Path.Combine(one, "data")), File.ReadAllText(Path.Combine(from, "two", "data"))));
        Assert.Empty(Directory.EnumerateFileSystemEntries(to));
        Assert.Contains("interrupted", await portal.Mover.Failure());
    }

    [Fact]
    public async Task AMoveCutOffAfterTheSwitchStaysMoved()
    {
        await using TestPortal portal = await Start();
        using Browser admin = await portal.Admin();
        string space = await portal.Space(admin, "Drive", drive.File("space"));
        string one = await Fill(portal);
        string from = Path.GetDirectoryName(one)!;
        string to = Directory.CreateDirectory(drive.File("space/fixture/files")).FullName;
        MoveJournal journal = Cut(from, to);
        SpaceKey key = new("fixture", "files");
        journal = journal with { Phase = MoveJournal.Cleaning, Parts = [journal.Parts[0] with { IsRenamed = true }], Choices = [new() { Key = key, Space = space }] };
        Directory.Move(one, Path.Combine(to, "one"));
        await portal.Spaces.Choose([(key, space)]);
        await portal.Services.GetRequiredService<ISettingsStore>().Set("spaces.move", JsonSerializer.Serialize(journal));

        await portal.Restart();

        Assert.Equal(Path.Combine(to, "one"), portal.Spaces.Folder(key with { Item = "one" }));
        Assert.Equal("kept", File.ReadAllText(Path.Combine(to, "one", "data")));
        Assert.Null(await portal.Services.GetRequiredService<ISettingsStore>().Get("spaces.move"));
        Assert.Null(await portal.Services.GetRequiredService<ISettingsStore>().Get("spaces.leftovers"));
    }

    public void Dispose()
        => drive.Dispose();

    private Task<TestPortal> Start()
        => TestPortal.Start(modules: Published.Fixtures(), also: services => services.AddSingleton<IFileTree>(tree).AddSingleton<IDrives>(drives));

    private static MoveJournal Cut(string from, string to, params string[] names)
        => new()
        {
            Id = "0123456789abcdef",
            Phase = MoveJournal.Placing,
            Parts = [new MovePart { From = from, To = to, Names = names.Length == 0 ? ["one"] : names }],
            Choices = [],
        };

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
