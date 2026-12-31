namespace Markwardt.Portal.Tests.Integration;

public sealed class SpaceTests
{
    private readonly UnixFileMode own = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    [Fact]
    public async Task ASpaceIsAddedOnlyWhereThePortalMayKeepThingsAndRemovedOnlyWhenEmpty()
    {
        using TempFolder drive = new();
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        string spaces = $"{portal.StorageApi}/spaces";

        Assert.Contains("full path", (await admin.Post(spaces, new SpaceRequest { Name = "A", Path = "relative" })).Message);
        Assert.Contains("data folder", (await admin.Post(spaces, new SpaceRequest { Name = "A", Path = Path.Combine(portal.Config.DataFolder, "inside") })).Message);
        Assert.Contains("data folder", (await admin.Post(spaces, new SpaceRequest { Name = "A", Path = Path.GetDirectoryName(portal.Config.DataFolder)! })).Message);

        // One the portal may not write to shows what an administrator of the computer runs.
        string shut = Directory.CreateDirectory(drive.File("shut"), UnixFileMode.UserRead | UnixFileMode.UserExecute).FullName;
        Reply refused = await admin.Post(spaces, new SpaceRequest { Name = "Shut", Path = shut });
        Assert.True(refused.IsError);
        Assert.Contains($"setfacl -m u:{Environment.UserName}:rwx '{shut}'", refused.Link);
        File.SetUnixFileMode(shut, own);

        // What is in the folder already stays, through adding and removing.
        string folder = drive.File("space");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "theirs.txt"), "theirs");
        string id = await portal.Space(admin, "Big", folder);
        Assert.Contains("name", (await admin.Post(spaces, new SpaceRequest { Name = "big", Path = drive.File("other") })).Message);
        Assert.Contains("is the Space Big's", (await admin.Post(spaces, new SpaceRequest { Name = "Nested", Path = Path.Combine(folder, "nested") })).Message);

        await admin.Do($"{portal.StorageApi}/assign", new AssignRequest { Module = "fixture", Groups = ["files"], Space = id });
        Assert.Contains("assigned", (await admin.Post($"{spaces}/{id}/remove")).Message);
        string kept = portal.Spaces.Folder(new("fixture", "files"))!;
        File.WriteAllText(Path.Combine(kept, "data"), "data");
        SpaceRow row = (await portal.Storage(admin)).Spaces.Single(space => space.Id == id);
        Assert.Equal((false, "Fixture: Files"), (row.CanRemove, Assert.Single(row.Kept)));
        Assert.True(row.Free > 0);

        File.Delete(Path.Combine(kept, "data"));
        await admin.Do($"{portal.StorageApi}/assign", new AssignRequest { Module = "fixture", Groups = ["files"], Space = "default" });
        await admin.Do($"{spaces}/{id}/remove");
        Assert.Equal("theirs", File.ReadAllText(Path.Combine(folder, "theirs.txt")));
        Assert.False(File.Exists(Path.Combine(folder, ".portal-space")));
        Assert.Single((await portal.Storage(admin)).Spaces);
    }

    [Fact]
    public async Task ASpaceThatCannotBeReachedMakesItsDataUnavailableAndNothingIsStartedInItsPlace()
    {
        using TempFolder drive = new();
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        string id = await portal.Space(admin, "Drive", drive.File("mount"));
        await portal.Assign(admin, "fixture", "files", id);
        string folder = portal.Spaces.Folder(new("fixture", "files", "one"))!;
        Assert.Equal(drive.File("mount/fixture/files/one"), folder);
        File.WriteAllText(Path.Combine(folder, "data"), "data");

        // Unmounted: the folder is still there, empty, as a mount point is.
        Directory.Move(drive.File("mount"), drive.File("away"));
        Directory.CreateDirectory(drive.File("mount"));
        Assert.Throws<PortalSpaceException>(() => portal.Spaces.Folder(new("fixture", "files", "one")));
        await Assert.ThrowsAsync<PortalSpaceException>(() => portal.Spaces.Items("fixture", "files"));
        Assert.Throws<PortalSpaceException>(() => portal.Spaces.CheckRoom(new("fixture", "files")));
        Assert.Contains("cannot be reached", portal.Spaces.Warning(new("fixture", "files")));
        Assert.Contains("cannot be reached", (await portal.Assign(admin, "fixture", "files", "default")).Message);
        Assert.Empty(Directory.EnumerateFileSystemEntries(drive.File("mount")));
        Assert.False((await portal.Storage(admin)).Spaces.Single(space => space.Id == id).IsReachable);

        Directory.Delete(drive.File("mount"));
        Directory.Move(drive.File("away"), drive.File("mount"));
        Assert.Equal("data", File.ReadAllText(Path.Combine(portal.Spaces.Folder(new("fixture", "files", "one"))!, "data")));
    }

    [Fact]
    public async Task GroupsAndItemsHaveSpacesOfTheirOwnAndOptionalOnesNoneUntilGiven()
    {
        using TempFolder drive = new();
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        ISpaces spaces = portal.Spaces;
        string one = await portal.Space(admin, "One", drive.File("one"));
        string two = await portal.Space(admin, "Two", drive.File("two"));

        Assert.Null(spaces.Folder(new("fixture", "archive")));
        Assert.Null(spaces.Folder(new("fixture", "archive", "one")));
        Assert.Contains("first", (await portal.Assign(admin, "fixture", "archive", two, "one")).Message);
        await portal.Assign(admin, "fixture", "archive", one);
        await portal.Assign(admin, "fixture", "archive", two, "one");
        Assert.Equal(drive.File("two/fixture/archive/one"), spaces.Folder(new("fixture", "archive", "one")));
        Assert.Equal(drive.File("one/fixture/archive/other"), spaces.Folder(new("fixture", "archive", "other")));

        string defaults = Path.Combine(portal.Config.DataFolder, "spaces", "fixture", "files");
        Assert.Equal(Path.Combine(defaults, "here"), spaces.Folder(new("fixture", "files", "here")));
        File.WriteAllText(Path.Combine(defaults, "here", "data"), "data");

        // One found only in another Space, as after an older list was restored, is listed and used where it is.
        Directory.CreateDirectory(drive.File("two/fixture/files/found"));
        File.WriteAllText(drive.File("two/fixture/files/found/data"), "data");
        Assert.Equal(["found", "here"], await spaces.Items("fixture", "files"));
        Assert.Equal(drive.File("two/fixture/files/found"), spaces.Folder(new("fixture", "files", "found")));

        StorageView view = await portal.Storage(admin);
        Assert.Equal(["Data", "Backups"], view.Assignments.Where(row => row.Item == "one").Select(row => row.Name));
        Assert.Throws<ArgumentException>(() => spaces.Folder(new("fixture", "files", "../out")));
        Assert.Throws<ArgumentException>(() => spaces.Folder(new("fixture", "unknown")));
    }

    [Fact]
    public async Task UploadsAreRefusedWhereTooLittleRoomIsLeftAndTextIsStillTaken()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        (string ana, Browser anas) = await portal.Person("Ana");
        (string ben, Browser bens) = await portal.Person("Ben");
        using Browser first = anas;
        using Browser second = bens;
        await portal.Write(second, ana, "hello");

        await admin.Do($"{portal.StorageApi}/minimum", new MinimumRequest { Gigabytes = 1_000_000 });
        (HttpStatusCode status, string body) = await portal.Upload(first, ben, "a.txt", 10);
        Assert.NotEqual(HttpStatusCode.OK, status);
        Assert.Contains("GB free", body);
        Assert.Throws<PortalSpaceException>(() => portal.Spaces.CheckRoom(new("fixture", "files")));
        Assert.False((await portal.Write(first, ben, "text still arrives")).IsError);

        await admin.Do($"{portal.StorageApi}/minimum", new MinimumRequest { Gigabytes = 0 });
        Assert.Equal(HttpStatusCode.OK, (await portal.Upload(first, ben, "a.txt", 10)).Status);
        Assert.StartsWith(Path.Combine(portal.Config.DataFolder, "spaces", "portal", "messages"), portal.Stored(await portal.Attach(first, ben)));
    }
}
