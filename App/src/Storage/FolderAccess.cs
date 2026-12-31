namespace Markwardt.Portal;

/// <summary>
/// What the portal's account may do with folders of this computer.
/// </summary>
internal interface IFolderAccess
{
    /// <summary>
    /// Gets the commands an administrator of the computer runs so that the portal can keep things in a folder, or
    /// <see langword="null" /> when it already can.
    /// </summary>
    string? Commands(string folder);
}

/// <inheritdoc />
internal sealed class FolderAccess : IFolderAccess
{
    /// <inheritdoc />
    public string? Commands(string folder)
    {
        List<string> above = [];
        for (string? parent = Path.GetDirectoryName(folder); parent is not null; parent = Path.GetDirectoryName(parent))
        {
            above.Insert(0, parent);
        }

        // Nothing is known of what is below the first folder that cannot be passed through, so all of those are opened.
        string[] shut = [.. above.SkipWhile(parent => !Directory.Exists(parent) || May(parent, 1))];
        bool exists = Directory.Exists(folder);
        bool writable = exists
            ? May(folder, 4 | 2 | 1)
            : above.LastOrDefault(Directory.Exists) is { } nearest && May(nearest, 2 | 1);
        if (writable && shut.Length == 0)
        {
            return null;
        }

        string account = Environment.UserName;
        List<string> commands = [];
        if (!exists)
        {
            commands.Add($"sudo install -d -o {Quote(account)} {Quote(folder)}");
        }

        if (shut.Length > 0)
        {
            commands.Add($"sudo setfacl -m u:{account}:--x {string.Join(' ', shut.Select(Quote))}");
        }

        if (exists && !writable)
        {
            commands.Add($"sudo setfacl -m u:{account}:rwx {Quote(folder)}");
        }

        return string.Join('\n', commands);
    }

    [DllImport("libc", EntryPoint = "access")]
    private static extern int Access([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int mode);

    // The kernel's own answer, which takes access lists into account.
    private bool May(string path, int mode)
        => Access(path, mode) == 0;

    private string Quote(string path)
        => $"'{path.Replace("'", "'\\''", StringComparison.Ordinal)}'";
}
