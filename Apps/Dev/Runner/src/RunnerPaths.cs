namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Where the runner keeps what is its own, which its user neither picks nor opens.
/// </summary>
/// <param name="home">The folder to use, or null for the user's application data.</param>
internal sealed class RunnerPaths(string? home)
{
    /// <summary>Gets the runner's folder.</summary>
    public string Root { get; } = Path.GetFullPath(string.IsNullOrEmpty(home) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "dev-runner") : home);

    /// <summary>Gets the file with the server and registrations.</summary>
    public string Config => Path.Combine(Root, "config.json");

    /// <summary>Gets the folder of what is kept for each registration.</summary>
    public string Accounts => Path.Combine(Root, "accounts");

    /// <summary>Gets the folder of the copies.</summary>
    public string Copies => Path.Combine(Root, "copies");

    /// <summary>Gets the folder of contents by checksum.</summary>
    public string Blobs => Path.Combine(Root, "blobs");

    /// <summary>Gets the folder of the program's versions.</summary>
    public string App => Path.Combine(Root, "app");

    /// <summary>Gets the data folder of the local worker.</summary>
    public string Worker => Path.Combine(Root, "worker");

    /// <summary>Gets the folder of the local worker's suites.</summary>
    public string Suites => Path.Combine(Root, "suites");

    /// <summary>Gets the folder for files that live only as long as a job.</summary>
    public string Temporary => Path.Combine(Root, "temp");

    /// <summary>Gets the user's downloads folder, where files handed back by actions go.</summary>
    public string Downloads { get; init; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    /// <summary>Gives the folder of one registration.</summary>
    /// <param name="registrationId">The registration.</param>
    /// <returns>The folder.</returns>
    public string Account(string registrationId)
        => Within(Accounts, registrationId);

    /// <summary>Makes the runner's folder, readable by its user alone.</summary>
    public void Create()
    {
        Directory.CreateDirectory(Root);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>Gives a path inside a folder, refusing one that leads out of it.</summary>
    /// <param name="folder">The folder.</param>
    /// <param name="relative">The path within it, with forward slashes.</param>
    /// <returns>The full path.</returns>
    /// <exception cref="InvalidDataException">The path leads out.</exception>
    public string Within(string folder, string relative)
    {
        string full = Path.GetFullPath(Path.Combine(folder, relative));
        return full.StartsWith(Path.GetFullPath(folder) + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? full
            : throw new InvalidDataException($"The path '{relative}' leads out of its folder.");
    }
}
