namespace Markwardt.Portal.Dev.Runner;

/// <summary>A JSON file only the computer's user can read.</summary>
/// <param name="path">The file.</param>
internal sealed class SecretFile(string path)
{
    /// <summary>Reads it.</summary>
    /// <typeparam name="T">What it holds.</typeparam>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Its content, or nothing where there is none.</returns>
    public async Task<T?> Read<T>(CancellationToken cancellation = default)
        where T : class
        => File.Exists(path) ? JsonSerializer.Deserialize<T>(await File.ReadAllTextAsync(path, cancellation), DevJson.Options) : null;

    /// <summary>Replaces it, so that a stop partway leaves the old one.</summary>
    /// <typeparam name="T">What it holds.</typeparam>
    /// <param name="content">The content.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Once written.</returns>
    public async Task Write<T>(T content, CancellationToken cancellation = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string partial = $"{path}.part";
        File.Delete(partial);
        FileStreamOptions options = new() { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        await using (FileStream stream = new(partial, options))
        {
            await JsonSerializer.SerializeAsync(stream, content, DevJson.Options, cancellation);
        }

        File.Move(partial, path, true);
    }
}
