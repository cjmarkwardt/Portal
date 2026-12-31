namespace Markwardt.Portal;

/// <summary>
/// Remembers which module took the portal down, for the start after that.
/// </summary>
internal interface ICrashLog
{
    /// <summary>Notes that a portal of a version is starting a module, until <see cref="Started" />.</summary>
    Task Starting(string id, string version, CancellationToken cancellation = default);

    /// <summary>Notes that starting a module came to an end, well or not.</summary>
    void Started(string id);

    /// <summary>Gets the version of the portal that did not survive starting a module.</summary>
    Task<string?> Interrupted(string id, CancellationToken cancellation = default);

    /// <summary>Records an exception of a module that is ending the process. Returns only once it is on disk.</summary>
    void Crashed(string id);

    /// <summary>Tells whether a module has ended the process again and again lately.</summary>
    Task<bool> Repeated(string id, CancellationToken cancellation = default);

    /// <summary>Forgets what was recorded about a module.</summary>
    void Clear(string id);
}

/// <inheritdoc />
internal sealed class CrashLog(PortalConfig config, TimeProvider time) : ICrashLog
{
    private readonly int tooMany = 3;

    private readonly TimeSpan lately = TimeSpan.FromHours(1);

    private readonly Lock writing = new();

    private string Folder => Path.Combine(config.DataFolder, "module-crashes");

    /// <inheritdoc />
    public async Task Starting(string id, string version, CancellationToken cancellation = default)
    {
        Directory.CreateDirectory(Folder);
        await File.WriteAllTextAsync(Marker(id), version, cancellation);
    }

    /// <inheritdoc />
    public void Started(string id)
    {
        if (File.Exists(Marker(id)))
        {
            File.Delete(Marker(id));
        }
    }

    /// <inheritdoc />
    public async Task<string?> Interrupted(string id, CancellationToken cancellation = default)
        => File.Exists(Marker(id)) ? await File.ReadAllTextAsync(Marker(id), cancellation) : null;

    /// <inheritdoc />
    public void Crashed(string id)
    {
        lock (writing)
        {
            Directory.CreateDirectory(Folder);
            File.AppendAllText(Record(id), $"{time.GetUtcNow().ToUnixTimeSeconds()}\n");
        }
    }

    /// <inheritdoc />
    public async Task<bool> Repeated(string id, CancellationToken cancellation = default)
    {
        if (!File.Exists(Record(id)))
        {
            return false;
        }

        long since = (time.GetUtcNow() - lately).ToUnixTimeSeconds();
        string[] lines = await File.ReadAllLinesAsync(Record(id), cancellation);
        return lines.Count(line => long.TryParse(line, CultureInfo.InvariantCulture, out long at) && at >= since) >= tooMany;
    }

    /// <inheritdoc />
    public void Clear(string id)
    {
        Started(id);
        if (File.Exists(Record(id)))
        {
            File.Delete(Record(id));
        }
    }

    private string Marker(string id)
        => Path.Combine(Folder, $"{id}.starting");

    private string Record(string id)
        => Path.Combine(Folder, $"{id}.crashed");
}
