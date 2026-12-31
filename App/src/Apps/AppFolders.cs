namespace Markwardt.Portal;

/// <summary>
/// Where each app's files are.
/// </summary>
internal interface IAppFolders
{
    /// <summary>Gets the folder of an app.</summary>
    string Root(string id);

    /// <summary>Gets the folder the files packed into a module are written to.</summary>
    string Built(string id);

    /// <summary>Gets the folder of an app's own data, which updates never touch.</summary>
    string Data(string id);

    /// <summary>Gets the folder within an app's data that its worker writes to.</summary>
    string Worker(string id);

    /// <summary>Gets the Unix socket the worker of an app listens on.</summary>
    string Socket(string id);

    /// <summary>Gets the file of an app's log.</summary>
    string Log(string id);

    /// <summary>Writes a file only the portal's account can read.</summary>
    Task WritePrivate(string path, string content, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class AppFolders(PortalConfig config) : IAppFolders
{
    /// <inheritdoc />
    public string Root(string id) => Path.Combine(config.DataFolder, "apps", id);

    /// <inheritdoc />
    public string Built(string id) => Path.Combine(Root(id), "built");

    /// <inheritdoc />
    public string Data(string id) => Path.Combine(Root(id), "data");

    /// <inheritdoc />
    public string Worker(string id) => Path.Combine(Data(id), "worker");

    /// <inheritdoc />
    public string Socket(string id)
    {
        string path = Path.Combine(Worker(id), "worker.sock");

        // The address of a Unix socket holds 107 bytes; a deep data folder moves it to a short one.
        if (Encoding.UTF8.GetByteCount(path) <= 107)
        {
            return path;
        }

        string root = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } runtime ? runtime : "/tmp";
        return Path.Combine(root, $"portal-worker-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..16]}", "worker.sock");
    }

    /// <inheritdoc />
    public string Log(string id) => Path.Combine(Root(id), "app.log");

    /// <inheritdoc />
    public async Task WritePrivate(string path, string content, CancellationToken cancellation = default)
    {
        FileStreamOptions options = new() { Mode = FileMode.Create, Access = FileAccess.Write, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite };
        await using StreamWriter writer = new(path, options);
        await writer.WriteAsync(content.AsMemory(), cancellation);
    }
}
