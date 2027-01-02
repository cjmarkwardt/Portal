namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// A change's environment on this computer, which isolates nothing.
/// </summary>
/// <param name="path">The folder of the copy.</param>
/// <param name="problem">What setting up said when it failed.</param>
internal sealed class DirectEnvironment(string path, string? problem) : IWorkEnvironment
{
    /// <inheritdoc />
    public string Folder => path;

    /// <inheritdoc />
    public string Inside => path;

    /// <inheritdoc />
    public string? TempFolder => null;

    /// <inheritdoc />
    public string? SetupProblem => problem;

    /// <inheritdoc />
    public Process Start(string workingFolder, string command, string? temp = null)
    {
        ProcessStartInfo start = new("/bin/sh") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetFullPath(workingFolder, path) };

        start.Environment["LIVEAI_TEMP"] = temp;

        // The shell in between keeps the worker from being the command's parent, and setsid gives the command a group of its own, so that it cannot signal the worker.
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("setsid /bin/sh -c \"$1\"; exit $?");
        start.ArgumentList.Add("sh");
        start.ArgumentList.Add(command);
        return Process.Start(start) ?? throw new InvalidOperationException("The command could not be started.");
    }

    /// <inheritdoc />
    public Process? StartFiles()
        => null;

    /// <inheritdoc />
    public ValueTask DisposeAsync()
        => ValueTask.CompletedTask;
}
