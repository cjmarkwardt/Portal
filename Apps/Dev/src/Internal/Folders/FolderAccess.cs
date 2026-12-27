namespace Markwardt.Portal.Dev;

/// <summary>What Dev's account may do with folders of this computer.</summary>
internal interface IFolderAccess
{
    /// <summary>Whether the account may open a folder.</summary>
    /// <param name="folder">The folder's full path.</param>
    /// <returns>Whether it may.</returns>
    bool CanOpen(string folder);

    /// <summary>Whether permissions keep the account from using a folder, there or not yet.</summary>
    /// <param name="folder">The folder's full path.</param>
    /// <param name="writes">Whether things are to be stored in it, rather than only read.</param>
    /// <returns>Whether they do.</returns>
    bool IsBlocked(string folder, bool writes);

    /// <summary>The commands an administrator of the computer runs to let the account use a folder.</summary>
    /// <param name="folder">The folder's full path.</param>
    /// <param name="writes">Whether things are to be stored in it, rather than only read.</param>
    /// <returns>The commands, one a line.</returns>
    string Command(string folder, bool writes);

    /// <summary>The failure of using a folder the account is kept out of.</summary>
    /// <param name="folder">The folder.</param>
    /// <returns>The failure.</returns>
    DevException Refused(string folder);
}

/// <inheritdoc />
internal sealed class FolderAccess : IFolderAccess
{
    /// <inheritdoc />
    public bool CanOpen(string folder)
        => May(folder, 4 | 1);

    /// <inheritdoc />
    public bool IsBlocked(string folder, bool writes)
    {
        if (Above(folder).Any(parent => Directory.Exists(parent) && !May(parent, 1)))
        {
            return true;
        }

        if (Directory.Exists(folder))
        {
            return !May(folder, writes ? 4 | 2 | 1 : 4 | 1);
        }

        // One still to be made needs the nearest folder that is there to take it.
        return writes && !File.Exists(folder) && Above(folder).LastOrDefault(Directory.Exists) is { } nearest && !May(nearest, 2 | 1);
    }

    /// <inheritdoc />
    public string Command(string folder, bool writes)
    {
        string account = Environment.UserName;
        List<string> commands = [];
        if (writes)
        {
            commands.Add($"[ -d {Quote(folder)} ] || sudo install -d -o \"$USER\" {Quote(folder)}");
        }

        // Nothing is known of what is below the first folder that cannot be passed through, so all of those are opened.
        string[] shut = [.. Above(folder).SkipWhile(parent => May(parent, 1))];
        if (shut.Length > 0)
        {
            commands.Add($"sudo setfacl -m u:{account}:--x {string.Join(' ', shut.Select(Quote))}");
        }

        // The default entry leaves whoever runs this a way into the folders Dev makes there.
        commands.Add(writes
            ? $"sudo setfacl -m u:{account}:rwx -m d:u:\"$USER\":rwx {Quote(folder)}"
            : $"sudo setfacl -R -m u:{account}:rX {Quote(folder)}");
        return string.Join('\n', commands);
    }

    /// <inheritdoc />
    public DevException Refused(string folder)
        => new($"Dev runs as the account {Environment.UserName}, which may not use {folder}. Choose a folder it may use, or give it access to that one.");

    [DllImport("libc", EntryPoint = "access")]
    private static extern int Access([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int mode);

    // The kernel's own answer, which takes access lists into account.
    private bool May(string path, int mode)
        => Access(path, mode) == 0;

    // The folders a folder is in, the outermost first.
    private IEnumerable<string> Above(string folder)
    {
        Stack<string> above = new();
        for (string? parent = Path.GetDirectoryName(folder); parent is not null; parent = Path.GetDirectoryName(parent))
        {
            above.Push(parent);
        }

        return above;
    }

    private string Quote(string path)
        => $"'{path.Replace("'", "'\\''", StringComparison.Ordinal)}'";
}
