namespace Markwardt.Portal.Dev;

/// <summary>Where suites are stored.</summary>
internal interface ISuiteFolders
{
    /// <summary>Checks a location someone chose and makes the folder a new suite goes in; only within <see cref="IStore.Run{T}" />.</summary>
    /// <param name="location">The chosen folder.</param>
    /// <param name="name">The suite's name.</param>
    /// <param name="replaced">A suite that is being made again, whose old folder is free.</param>
    /// <returns>The chosen folder when empty, otherwise a new folder in it.</returns>
    string Prepare(string location, string name, string? replaced = null);

    /// <summary>Checks a folder backups go to; only within <see cref="IStore.Run{T}" />.</summary>
    /// <param name="backup">The folder.</param>
    /// <param name="suite">The suite's folder.</param>
    /// <returns>The full path.</returns>
    string Backup(string backup, string suite);

    /// <summary>Deletes what Dev keeps in a suite's folder, and the folder when nothing else is in it.</summary>
    /// <param name="location">The folder.</param>
    void Delete(string location);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="portal">The portal.</param>
/// <param name="access">What Dev's account may do.</param>
internal sealed class SuiteFolders(IStore store, IPortal portal, IFolderAccess access) : ISuiteFolders
{
    /// <inheritdoc />
    public string Prepare(string location, string name, string? replaced = null)
    {
        string full = Full(location);
        if (Paths.IsWithin(full, portal.DataFolder) || Paths.IsWithin(portal.DataFolder, full) || full == Path.GetPathRoot(full)
            || store.Global.Suites.Any(suite => suite.Id != replaced && Paths.IsWithin(full, suite.Location)))
        {
            throw new DevException("Choose another folder: not the portal's own, another suite's or a whole drive.");
        }

        try
        {
            if (Directory.Exists(full) && Directory.EnumerateFileSystemEntries(full).Any())
            {
                string slug = new string([.. name.ToLowerInvariant().Select(character => char.IsAsciiLetterOrDigit(character) ? character : '-')]).Trim('-');
                string folder = Path.Combine(full, slug.Length > 0 ? slug : "suite");
                for (int number = 2; Directory.Exists(folder) || File.Exists(folder); number++)
                {
                    folder = Path.Combine(full, $"{slug}-{number}");
                }

                full = folder;
            }

            Directory.CreateDirectory(full);
        }
        catch (UnauthorizedAccessException)
        {
            throw access.Refused(full);
        }
        catch (IOException exception)
        {
            throw new DevException($"The folder cannot be used: {exception.Message}");
        }

        return full;
    }

    /// <inheritdoc />
    public string Backup(string backup, string suite)
    {
        if (string.IsNullOrWhiteSpace(backup))
        {
            return "";
        }

        string full = Full(backup);
        if (Paths.IsWithin(full, suite) || Paths.IsWithin(suite, full))
        {
            throw new DevException("Backups must go outside the suite's own folder, preferably on another drive.");
        }

        try
        {
            Directory.CreateDirectory(full);
        }
        catch (UnauthorizedAccessException)
        {
            throw access.Refused(full);
        }
        catch (IOException exception)
        {
            throw new DevException($"The backup folder cannot be used: {exception.Message}");
        }

        return full;
    }

    /// <inheritdoc />
    public void Delete(string location)
    {
        foreach (string folder in (string[])["releases", "attachments", "runs", "runner", "zips", "dictation"])
        {
            Paths.Delete(Path.Combine(location, folder));
        }

        File.Delete(Path.Combine(location, "suite.db"));
        if (Directory.Exists(location) && !Directory.EnumerateFileSystemEntries(location).Any())
        {
            Directory.Delete(location);
        }
    }

    private string Full(string location)
        => Path.IsPathFullyQualified(location) ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(location)) : throw new DevException("Give the whole path of a folder.");
}
