namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The JSON files of the worker's data folder, readable by its user only, since some hold keys.
/// </summary>
internal interface IDataFiles
{
    /// <summary>Reads a file.</summary>
    /// <typeparam name="T">What it holds.</typeparam>
    /// <param name="name">Its path in the data folder.</param>
    /// <returns>The content, or nothing when there is none or it cannot be read.</returns>
    T? Read<T>(string name)
        where T : class;

    /// <summary>Writes a file whole.</summary>
    /// <typeparam name="T">What it holds.</typeparam>
    /// <param name="name">Its path in the data folder.</param>
    /// <param name="content">The content.</param>
    /// <param name="cancellation">Cancels the write.</param>
    /// <returns>A task that completes once it is written.</returns>
    Task Write<T>(string name, T content, CancellationToken cancellation = default);

    /// <summary>Deletes a file, if it is there.</summary>
    /// <param name="name">Its path in the data folder.</param>
    void Delete(string name);

    /// <summary>Deletes a folder with everything in it, if it is there.</summary>
    /// <param name="name">Its path in the data folder.</param>
    void DeleteFolder(string name);

    /// <summary>Gets the files of a folder.</summary>
    /// <param name="name">Its path in the data folder.</param>
    /// <returns>Their paths in the data folder.</returns>
    IReadOnlyList<string> List(string name);
}

/// <inheritdoc />
/// <param name="options">How the worker was started.</param>
internal sealed class DataFiles(WorkerOptions options) : IDataFiles
{
    /// <inheritdoc />
    public T? Read<T>(string name)
        where T : class
    {
        string path = Path.Combine(options.Data, name);

        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllBytes(path), DevJson.Options) : null;
        }
        catch (Exception exception) when (exception is JsonException or IOException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public async Task Write<T>(string name, T content, CancellationToken cancellation = default)
    {
        string path = Path.Combine(options.Data, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string partial = $"{path}.{Guid.NewGuid():N}.partial";
        FileStreamOptions mode = new() { Mode = FileMode.Create, Access = FileAccess.Write };

        if (OperatingSystem.IsLinux())
        {
            mode.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        await using (FileStream stream = new(partial, mode))
        {
            await JsonSerializer.SerializeAsync(stream, content, DevJson.Options, cancellation);
        }

        File.Move(partial, path, true);
    }

    /// <inheritdoc />
    public void Delete(string name)
        => File.Delete(Path.Combine(options.Data, name));

    /// <inheritdoc />
    public void DeleteFolder(string name)
    {
        string path = Path.Combine(options.Data, name);

        if (Directory.Exists(path))
        {
            Directory.Delete(path, true);
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string> List(string name)
    {
        string path = Path.Combine(options.Data, name);
        return Directory.Exists(path) ? [.. Directory.GetFiles(path, "*.json").Select(file => Path.GetRelativePath(options.Data, file))] : [];
    }
}
