namespace Markwardt.Portal;

/// <summary>
/// Where each app's files are.
/// </summary>
internal interface IAppFolders
{
    /// <summary>Gets the socket apps reach the portal on.</summary>
    string ApiSocket { get; }

    /// <summary>Gets the folder of an app.</summary>
    string Root(string id);

    /// <summary>Gets the folder of the releases of an app.</summary>
    string Releases(string id);

    /// <summary>Gets the folder of one release.</summary>
    string Release(string id, string version);

    /// <summary>Gets the folder of an app's own data, which updates never touch.</summary>
    string Data(string id);

    /// <summary>Gets the file of an app's settings.</summary>
    string Settings(string id);

    /// <summary>Gets the file of an app's environment variables.</summary>
    string Environment(string id);

    /// <summary>Gets the file of an app's output.</summary>
    string Log(string id);

    /// <summary>Gets the socket an app listens on.</summary>
    string Socket(string id);

    /// <summary>Writes a file only the portal's account can read.</summary>
    Task WritePrivate(string path, string content, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class AppFolders(PortalConfig config) : IAppFolders
{
    /// <inheritdoc />
    public string ApiSocket => Path.Combine(config.RuntimeFolder!, "api.sock");

    /// <inheritdoc />
    public string Root(string id) => Path.Combine(config.DataFolder, "apps", id);

    /// <inheritdoc />
    public string Releases(string id) => Path.Combine(Root(id), "releases");

    /// <inheritdoc />
    public string Release(string id, string version) => Path.Combine(Releases(id), version);

    /// <inheritdoc />
    public string Data(string id) => Path.Combine(Root(id), "data");

    /// <inheritdoc />
    public string Settings(string id) => Path.Combine(Root(id), "settings.json");

    /// <inheritdoc />
    public string Environment(string id) => Path.Combine(Root(id), "env");

    /// <inheritdoc />
    public string Log(string id) => Path.Combine(Root(id), "app.log");

    /// <inheritdoc />
    public string Socket(string id) => Path.Combine(config.RuntimeFolder!, $"{id}.sock");

    /// <inheritdoc />
    public async Task WritePrivate(string path, string content, CancellationToken cancellation = default)
    {
        FileStreamOptions options = new() { Mode = FileMode.Create, Access = FileAccess.Write, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite };
        await using StreamWriter writer = new(path, options);
        await writer.WriteAsync(content.AsMemory(), cancellation);
    }
}
