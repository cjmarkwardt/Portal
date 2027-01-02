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

    /// <summary>Gets the command by which its user tells the runner what only this computer may set.</summary>
    public string Command => Path.Combine(Root, "dev-runner");

    /// <summary>Gets the file with the commands that start model servers.</summary>
    public string ModelServers => Path.Combine(Root, "model-servers.json");

    /// <summary>Gets the folder of what is kept for each registration.</summary>
    public string Accounts => Path.Combine(Root, "accounts");

    /// <summary>Gets the folder of the copies.</summary>
    public string Copies => Path.Combine(Root, "copies");

    /// <summary>Gets the folder of the products' repositories actions are run from.</summary>
    public string Repositories => Path.Combine(Root, "repositories");

    /// <summary>Gets the folder of files handed back by release scripts, by checksum.</summary>
    public string Contents => Path.Combine(Root, "contents");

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

    /// <summary>Makes the downloads folder and gives a path in it that nothing has yet, so that nothing there is replaced.</summary>
    /// <param name="name">The name a file would have there.</param>
    /// <returns>The full path.</returns>
    public string Download(string name)
    {
        Directory.CreateDirectory(Downloads);
        string target = Path.Combine(Downloads, name);
        for (int number = 2; File.Exists(target) || Directory.Exists(target); number++)
        {
            target = Path.Combine(Downloads, $"{Path.GetFileNameWithoutExtension(name)} ({number}){Path.GetExtension(name)}");
        }

        return target;
    }

    /// <summary>Gives the folder of one registration.</summary>
    /// <param name="registrationId">The registration.</param>
    /// <returns>The folder.</returns>
    public string Account(string registrationId)
        => Within(Accounts, registrationId);

    /// <summary>Gives a suite of one registration, as the local worker knows it. Each account's are apart, so that no account's work sees another's files.</summary>
    /// <param name="registrationId">The registration.</param>
    /// <param name="suiteId">The suite.</param>
    /// <returns>The suite.</returns>
    public SuiteRef Suite(string registrationId, string suiteId)
        => new() { Id = suiteId, Location = Within(Path.Combine(Suites, registrationId), suiteId) };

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
