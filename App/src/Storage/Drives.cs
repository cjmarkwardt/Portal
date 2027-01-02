namespace Markwardt.Portal;

/// <summary>
/// The drives the folders of this computer are on.
/// </summary>
internal interface IDrives
{
    /// <summary>Gets the room left for the portal's account on the drive of a folder, in bytes.</summary>
    long Free(string folder);

    /// <summary>Gets the size of the drive of a folder, in bytes.</summary>
    long Size(string folder);

    /// <summary>Gets what tells the drive of a folder apart from others.</summary>
    string Device(string folder);

    /// <summary>
    /// Tells whether a file or folder can be renamed into an existing folder: both are on one device, and nothing is
    /// mounted on it or below it, which would stay behind.
    /// </summary>
    bool CanRename(string path, string folder);

    /// <summary>Gets the folder a path leads to, with every link on the way followed.</summary>
    string Resolve(string path);
}

/// <inheritdoc />
internal sealed class Drives(string mounts = "/proc/self/mountinfo") : IDrives
{
    /// <inheritdoc />
    public long Free(string folder)
        => new DriveInfo(folder).AvailableFreeSpace;

    /// <inheritdoc />
    public long Size(string folder)
        => new DriveInfo(folder).TotalSize;

    /// <inheritdoc />
    public string Device(string folder)
    {
        string path = Resolve(folder);
        string device = string.Empty;
        int longest = -1;
        foreach ((string number, string mount) in Mounted())
        {
            // Of two on the same folder, the later one is on top.
            if ((mount == "/" || path == mount || path.StartsWith($"{mount}/", StringComparison.Ordinal)) && mount.Length >= longest)
            {
                (device, longest) = (number, mount.Length);
            }
        }

        return device;
    }

    /// <inheritdoc />
    public bool CanRename(string path, string folder)
    {
        if (UnixFiles.Look(path) is not { } moving || UnixFiles.Look(Resolve(folder))?.Device != moving.Device)
        {
            return false;
        }

        // A link is renamed itself, so only what leads to it is followed.
        string resolved = Path.Combine(Resolve(Path.GetDirectoryName(path)!), Path.GetFileName(path));
        return !Mounted().Any(mounted => mounted.Folder == resolved || mounted.Folder.StartsWith($"{resolved}/", StringComparison.Ordinal));
    }

    /// <inheritdoc />
    public string Resolve(string path)
    {
        string resolved = "/";
        foreach (string part in Path.GetFullPath(path).Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            resolved = Path.Combine(resolved, part);
            FileSystemInfo entry = new DirectoryInfo(resolved);
            if (entry.LinkTarget is not null && entry.ResolveLinkTarget(true) is { } target)
            {
                resolved = Resolve(target.FullName);
            }
        }

        return resolved;
    }

    private IEnumerable<(string Device, string Folder)> Mounted()
        => File.ReadLines(mounts).Select(line => line.Split(' ')).Where(parts => parts.Length >= 5)
            .Select(parts => (parts[2], parts[4].Replace("\\040", " ").Replace("\\011", "\t").Replace("\\012", "\n").Replace("\\134", "\\")));
}
