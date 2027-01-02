namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Live AI's program that searches, lists and copies files, which ships beside the worker and runs where the files are.
/// </summary>
internal interface IFileProgram
{
    /// <summary>Gets the command line Live AI is given for it, by which a request to start it is told from a command of the AI.</summary>
    string Command { get; }

    /// <summary>Gets the program's file.</summary>
    string Name { get; }

    /// <summary>Gets the folder of this computer it is in.</summary>
    string Folder { get; }

    /// <summary>Gets what tells this version of it from others.</summary>
    string Version { get; }

    /// <summary>Starts it on this computer.</summary>
    /// <param name="workspace">The folder it works in.</param>
    /// <param name="temp">The session's temporary folder, or null for none.</param>
    /// <returns>The process.</returns>
    Process Start(string workspace, string? temp);
}

/// <inheritdoc />
internal sealed class FileProgram : IFileProgram
{
    private readonly Lazy<string> version;

    /// <summary>Makes the program.</summary>
    public FileProgram()
    {
        version = new(() =>
        {
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (string file in Directory.GetFiles(Folder).Order(StringComparer.Ordinal))
            {
                hash.AppendData(Encoding.UTF8.GetBytes(Path.GetFileName(file)));
                hash.AppendData(File.ReadAllBytes(file));
            }

            return Convert.ToHexStringLower(hash.GetHashAndReset())[..16];
        });
    }

    /// <inheritdoc />
    public string Command => $"dotnet '{Path.Combine(Folder, Name)}'";

    /// <inheritdoc />
    public string Name => "Markwardt.LiveAi.Files.dll";

    /// <inheritdoc />
    public string Folder { get; } = Path.Combine(AppContext.BaseDirectory, "liveai-files");

    /// <inheritdoc />
    public string Version => version.Value;

    /// <inheritdoc />
    public Process Start(string workspace, string? temp)
    {
        // The worker runs on a dotnet that need not be on the PATH.
        string dotnet = Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet" ? Environment.ProcessPath! : "dotnet";
        ProcessStartInfo start = new(dotnet, [Path.Combine(Folder, Name)]) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = workspace };
        start.Environment["DOTNET_EnableDiagnostics"] = "0";
        start.Environment["LIVEAI_TEMP"] = temp;
        return Process.Start(start) ?? throw new InvalidOperationException("The program for files could not be started.");
    }
}
