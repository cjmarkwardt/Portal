namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Folders an AI only reads, without anything to run commands in.
/// </summary>
/// <param name="folder">Where they are on this computer.</param>
/// <param name="inside">Where they are where they are kept.</param>
/// <param name="closed">Lets go of them.</param>
/// <param name="files">Starts the program for files where they are kept, or null where that is this computer.</param>
internal sealed class BrowsedFolder(string folder, string inside, Func<Task> closed, Func<Process>? files = null) : IWorkEnvironment
{
    private int isDisposed;

    /// <inheritdoc />
    public string Folder => folder;

    /// <inheritdoc />
    public string Inside => inside;

    /// <inheritdoc />
    public string? TempFolder => null;

    /// <inheritdoc />
    public string? SetupProblem => null;

    /// <inheritdoc />
    public Process Start(string workingFolder, string command, string? temp = null)
        => throw new InvalidOperationException("Commands are not available here.");

    /// <inheritdoc />
    public Process? StartFiles()
        => files?.Invoke();

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref isDisposed, 1) == 0)
        {
            await closed();
        }
    }
}
