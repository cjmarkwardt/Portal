namespace Markwardt.Portal.Dev.Tests;

public sealed class FolderTests
{
    [Fact]
    public async Task FoldersAreListedWithPlacesToJumpToAndHiddenOnesOnRequest()
    {
        await using Rig rig = await Rig.Create();
        string top = Directory.CreateDirectory(Path.Combine(rig.Folder, "top")).FullName;
        foreach (string name in (string[])["beta", "Alpha", ".hidden"])
        {
            Directory.CreateDirectory(Path.Combine(top, name));
        }

        await File.WriteAllTextAsync(Path.Combine(top, "file.txt"), "");

        FolderListing listing = await rig.Send("owner", new ListFolders { Path = top + "/" });

        Assert.Equal((top, rig.Folder, true), (listing.Path, listing.Parent, listing.CanList));
        Assert.Equal(["Alpha", "beta"], listing.Folders.Select(folder => folder.Name));
        Assert.All(listing.Folders, folder => Assert.False(folder.IsLocked));
        Assert.Contains(listing.Places, place => place.Path == "/");
        Assert.Equal(3, (await rig.Send("owner", new ListFolders { Path = top, ShowHidden = true })).Folders.Count);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new ListFolders { Path = Path.Combine(top, "missing") }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new ListFolders { Path = "relative" }));
    }

    [Fact]
    public async Task AFolderDevIsKeptOutOfIsMarkedAndComesWithTheCommandsThatLetItIn()
    {
        // Folder modes are how this is made to happen, and Dev's server only runs on Linux.
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        await using Rig rig = await Rig.Create();
        string shut = Directory.CreateDirectory(Path.Combine(rig.Folder, "it's shut")).FullName;
        string quoted = $"'{shut.Replace("'", "'\\''", StringComparison.Ordinal)}'";
        File.SetUnixFileMode(shut, UnixFileMode.None);

        try
        {
            FolderListing above = await rig.Send("owner", new ListFolders { Path = rig.Folder });
            FolderListing within = await rig.Send("owner", new ListFolders { Path = shut });
            FolderCheck check = await rig.Send("owner", new CheckFolder { Path = shut });
            FolderCheck below = await rig.Send("owner", new CheckFolder { Path = Path.Combine(shut, "new") });
            FolderCheck read = await rig.Send("owner", new CheckFolder { Path = shut, Writes = false });

            Assert.True(above.Folders.Single(folder => folder.Name == "it's shut").IsLocked);
            Assert.False(within.CanList);
            Assert.Equal(Environment.UserName, check.Account);
            Assert.Contains($"sudo setfacl -m u:{check.Account}:rwx -m d:u:\"$USER\":rwx {quoted}", check.Command, StringComparison.Ordinal);
            Assert.Contains($"sudo setfacl -m u:{check.Account}:--x {quoted}", below.Command, StringComparison.Ordinal);
            Assert.Contains("sudo install -d", below.Command, StringComparison.Ordinal);
            Assert.Contains($"sudo setfacl -R -m u:{check.Account}:rX {quoted}", read.Command, StringComparison.Ordinal);
            await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new CreateFolder { Parent = shut, Name = "new" }));
            await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new RestoreBackup { BackupFolder = shut, Location = Path.Combine(rig.Folder, "back") }));
        }
        finally
        {
            File.SetUnixFileMode(shut, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public async Task AFolderDevMayUseNeedsNoCommands()
    {
        await using Rig rig = await Rig.Create();

        foreach (string path in (string[])[rig.Folder, Path.Combine(rig.Folder, "not", "yet"), "relative", ""])
        {
            Assert.Null((await rig.Send("owner", new CheckFolder { Path = path })).Command);
        }
    }

    [Fact]
    public async Task ANewFolderCanBeMadeWhileChoosing()
    {
        await using Rig rig = await Rig.Create();

        string made = (await rig.Send("owner", new CreateFolder { Parent = rig.Folder, Name = " fresh " })).Text;

        Assert.Equal(Path.Combine(rig.Folder, "fresh"), made);
        Assert.True(Directory.Exists(made));
        foreach (string name in (string[])["fresh", "", "..", "a/b"])
        {
            await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new CreateFolder { Parent = rig.Folder, Name = name }));
        }
    }

    [Fact]
    public async Task OnlyThoseWhoChooseFoldersMayLookAtThem()
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new ListFolders()));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new CheckFolder { Path = rig.Folder }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new CreateFolder { Parent = rig.Folder, Name = "no" }));
    }
}
