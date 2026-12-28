namespace Markwardt.Portal.Dev;

/// <summary>The folders of this computer, for someone choosing one.</summary>
internal interface IFolderBrowser
{
    /// <summary>Lists a folder.</summary>
    /// <param name="path">The folder, or null for the home folder.</param>
    /// <param name="showHidden">Whether hidden folders are listed too.</param>
    /// <returns>What is in it.</returns>
    FolderListing List(string? path, bool showHidden);

    /// <summary>Checks whether permissions keep Dev out of a folder.</summary>
    /// <param name="path">The folder.</param>
    /// <param name="writes">Whether things are to be stored in it.</param>
    /// <returns>What it may do.</returns>
    FolderCheck Check(string path, bool writes);

    /// <summary>Makes a folder.</summary>
    /// <param name="parent">The folder it goes in.</param>
    /// <param name="name">Its name.</param>
    /// <returns>Its full path.</returns>
    string Create(string parent, string name);
}

/// <inheritdoc />
/// <param name="access">What Dev's account may do.</param>
internal sealed class FolderBrowser(IFolderAccess access) : IFolderBrowser
{
    private readonly int shown = 1000;

    /// <inheritdoc />
    public FolderListing List(string? path, bool showHidden)
    {
        string full = string.IsNullOrWhiteSpace(path) ? Home : Full(path);
        FolderListing listing = new() { Path = full, Parent = Path.GetDirectoryName(full), Places = Places() };
        if (access.IsBlocked(full, false))
        {
            return listing with { CanList = false };
        }

        try
        {
            return listing with
            {
                Folders = [.. new DirectoryInfo(full).EnumerateDirectories()
                    .Where(folder => showHidden || !folder.Name.StartsWith('.'))
                    .OrderBy(folder => folder.Name, StringComparer.OrdinalIgnoreCase)
                    .Take(shown)
                    .Select(folder => new FolderEntry { Name = folder.Name, Modified = folder.LastWriteTimeUtc, IsLocked = !access.CanOpen(folder.FullName) })],
                FreeBytes = new DriveInfo(full).AvailableFreeSpace,
            };
        }
        catch (DirectoryNotFoundException)
        {
            throw new DevException("There is no such folder.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            throw new DevException($"The folder cannot be listed: {exception.Message}");
        }
    }

    /// <inheritdoc />
    public FolderCheck Check(string path, bool writes)
    {
        string? command = Path.IsPathFullyQualified(path) && !path.Contains('\0') && access.IsBlocked(Full(path), writes) ? access.Command(Full(path), writes) : null;
        return new() { Account = Environment.UserName, Command = command };
    }

    /// <inheritdoc />
    public string Create(string parent, string name)
    {
        string clean = name.Trim();
        if (clean is "" or "." or ".." || clean.Length > 200 || clean.Contains('/') || clean.Contains('\0'))
        {
            throw new DevException("That cannot be a folder's name.");
        }

        string folder = Path.Combine(Full(parent), clean);
        if (access.IsBlocked(folder, true))
        {
            throw access.Refused(Full(parent));
        }

        if (Directory.Exists(folder) || File.Exists(folder))
        {
            throw new DevException("There is something of that name already.");
        }

        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (UnauthorizedAccessException)
        {
            throw access.Refused(Full(parent));
        }
        catch (IOException exception)
        {
            throw new DevException($"The folder cannot be made: {exception.Message}");
        }

        return folder;
    }

    private string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private string Full(string path)
        => Path.IsPathFullyQualified(path) && !path.Contains('\0')
            ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(path))
            : throw new DevException("Give the whole path of a folder.");

    private IReadOnlyList<FolderPlace> Places()
    {
        List<FolderPlace> places =
        [
            new() { Name = $"{Environment.UserName}'s home", Path = Home },
            new() { Name = "Home Folders", Path = "/home" },
            new() { Name = "Computer", Path = "/" },
        ];
        string[] mounts = ["/media/", "/mnt/", "/run/media/"];
        places.AddRange(DriveInfo.GetDrives()
            .Select(drive => drive.Name)
            .Where(name => mounts.Any(mount => name.StartsWith(mount, StringComparison.Ordinal)))
            .Select(name => new FolderPlace { Name = Path.GetFileName(name), Path = name }));
        return places;
    }
}
