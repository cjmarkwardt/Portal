namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Starts what the AI's tools run in the environment of the work it does, which confines it.
/// </summary>
internal interface IWorkplaces : IToolProcessStarter
{
    /// <summary>Has the tools of a workspace run in an environment.</summary>
    /// <param name="environment">The environment, whose folder is the workspace.</param>
    /// <returns>Ends it when disposed.</returns>
    IDisposable Enter(IWorkEnvironment environment);
}

/// <inheritdoc />
/// <param name="program">Searches and copies files where they are.</param>
internal sealed class Workplaces(IFileProgram program) : IWorkplaces
{
    private readonly ConcurrentDictionary<string, IWorkEnvironment> environments = new();

    /// <inheritdoc />
    public IDisposable Enter(IWorkEnvironment environment)
    {
        environments[environment.Folder] = environment;
        return new Place(environments, environment);
    }

    /// <inheritdoc />
    public Process Start(PromptToolCommand command)
    {
        IWorkEnvironment? environment = environments.GetValueOrDefault(Path.TrimEndingDirectorySeparator(command.WorkspaceFolder));
        return command.Command == program.Command ? environment?.StartFiles() ?? program.Start(command.WorkspaceFolder, command.TempFolder)
            : environment is not null ? environment.Start(command.WorkingFolder, command.Command, command.TempFolder)
            : throw new InvalidOperationException("Commands are not available here.");
    }

    /// <inheritdoc />
    public bool Confines(string workspaceFolder)
        => true;

    private sealed class Place(ConcurrentDictionary<string, IWorkEnvironment> environments, IWorkEnvironment environment) : IDisposable
    {
        public void Dispose()
            => environments.TryRemove(new(environment.Folder, environment));
    }
}
