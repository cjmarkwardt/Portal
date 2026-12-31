namespace Markwardt.Portal;

/// <summary>
/// Where the files of messages are on disk: those of messages, and the copies reports keep. They are in the Space
/// given to the portal's message files.
/// </summary>
internal interface IMessageFiles
{
    /// <summary>Gets the path of a file, making sure its folder is there.</summary>
    /// <exception cref="PortalException">The Space cannot be used.</exception>
    string Path(string id);

    /// <summary>Gets the folder unfinished files are kept in while they arrive in parts.</summary>
    /// <exception cref="PortalException">The Space cannot be used.</exception>
    string Parts();

    /// <summary>Gets the path of a report's copy of a file, making sure its folder is there.</summary>
    /// <exception cref="PortalException">The Space cannot be used.</exception>
    string ReportPath(long report, string id);

    /// <summary>Tells whether a file is there to be read.</summary>
    bool Has(string id);

    /// <summary>Tells whether a report's copy of a file is there to be read.</summary>
    bool HasReport(long report, string id);

    /// <summary>Checks that the Space takes a file of a size.</summary>
    /// <exception cref="PortalException">It does not.</exception>
    void CheckRoom(long length);

    /// <summary>Removes a file, if it is there. One whose Space cannot be used is left for the cleanup to remove.</summary>
    void Delete(string id);

    /// <summary>Removes the copies of a report, in the same way.</summary>
    void DeleteReport(long report);

    /// <summary>Lists the files stored before a time.</summary>
    IReadOnlyList<string> Stored(DateTimeOffset before);

    /// <summary>Lists the reports copies are kept of.</summary>
    IReadOnlyList<long> StoredReports();
}

/// <inheritdoc />
internal sealed class MessageFiles(ISpaces spaces) : IMessageFiles
{
    private readonly SpaceKey key = new(PortalData.App, PortalData.Messages);

    private string Root
    {
        get
        {
            try
            {
                return spaces.Folder(key)!;
            }
            catch (PortalSpaceException exception)
            {
                throw new PortalException(exception.Message);
            }
        }
    }

    /// <inheritdoc />
    public string Path(string id)
        => System.IO.Path.Combine(Private(System.IO.Path.Combine(Root, "files")), Plain(id));

    /// <inheritdoc />
    public string Parts()
        => Private(System.IO.Path.Combine(Root, "parts"));

    /// <inheritdoc />
    public string ReportPath(long report, string id)
        => System.IO.Path.Combine(Private(Report(Root, report)), Plain(id));

    /// <inheritdoc />
    public bool Has(string id)
        => Usable() is { } root && File.Exists(System.IO.Path.Combine(root, "files", Plain(id)));

    /// <inheritdoc />
    public bool HasReport(long report, string id)
        => Usable() is { } root && File.Exists(System.IO.Path.Combine(Report(root, report), Plain(id)));

    /// <inheritdoc />
    public void CheckRoom(long length)
    {
        try
        {
            spaces.CheckRoom(key, length);
        }
        catch (PortalSpaceException exception)
        {
            throw new PortalException(exception.Message);
        }
    }

    /// <inheritdoc />
    public void Delete(string id)
    {
        if (Usable() is { } root && File.Exists(System.IO.Path.Combine(root, "files", Plain(id))))
        {
            File.Delete(System.IO.Path.Combine(root, "files", Plain(id)));
        }
    }

    /// <inheritdoc />
    public void DeleteReport(long report)
    {
        if (Usable() is { } root && Directory.Exists(Report(root, report)))
        {
            Directory.Delete(Report(root, report), true);
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string> Stored(DateTimeOffset before)
    {
        if (Usable() is not { } root)
        {
            return [];
        }

        DirectoryInfo folder = new(System.IO.Path.Combine(root, "files"));
        return folder.Exists ? [.. folder.EnumerateFiles().Where(file => file.LastWriteTimeUtc < before.UtcDateTime).Select(file => file.Name)] : [];
    }

    /// <inheritdoc />
    public IReadOnlyList<long> StoredReports()
    {
        if (Usable() is not { } root)
        {
            return [];
        }

        DirectoryInfo folder = new(System.IO.Path.Combine(root, "reports"));
        return folder.Exists
            ? [.. folder.EnumerateDirectories().Select(report => long.TryParse(report.Name, CultureInfo.InvariantCulture, out long id) ? id : 0).Where(id => id > 0)]
            : [];
    }

    private string Report(string root, long report)
        => System.IO.Path.Combine(root, "reports", report.ToString(CultureInfo.InvariantCulture));

    // The root, or null while the Space is away or the files are moving.
    private string? Usable()
    {
        try
        {
            return spaces.Folder(key);
        }
        catch (PortalSpaceException)
        {
            return null;
        }
    }

    private string Private(string folder)
    {
        Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return folder;
    }

    // Identifiers are the portal's own, but no other name may lead anywhere.
    private string Plain(string id)
        => id.Length is > 0 and <= 64 && id.All(char.IsAsciiHexDigit) ? id : throw new PortalException("There is no such file.");
}
