namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// What a run's Setup image is made from.
/// </summary>
internal sealed record SetupSource
{
    /// <summary>The script, or null when there is none to run.</summary>
    public string? Script { get; init; }

    /// <summary>The script's content.</summary>
    public string Content { get; init; } = "";

    /// <summary>The folder with the product's files the script runs on, unless <see cref="Commit" /> says which they are.</summary>
    public string Folder { get; init; } = "";

    /// <summary>The state of the line whose files the script runs on, which are put in place only when it does.</summary>
    public string? Commit { get; init; }

    /// <summary>The change whose own image it is, or null for one shared by all with the same script.</summary>
    public string? ChangeId { get; init; }

    /// <summary>Why there is no script to run when there should be.</summary>
    public string? Problem { get; init; }
}

/// <summary>
/// Chooses what Setup runs on: the line's merged files, unless the change alters the script.
/// </summary>
internal interface ISetupSources
{
    /// <summary>Finds a run's Setup source.</summary>
    /// <param name="run">The run.</param>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>The source.</returns>
    Task<SetupSource> Find(ActionRun run, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="reader">Reads actions.</param>
/// <param name="git">Runs git.</param>
/// <param name="repositories">The repositories.</param>
internal sealed class SetupSources(IActionsReader reader, IGit git, IRepositoryStore repositories) : ISetupSources
{
    /// <inheritdoc />
    public async Task<SetupSource> Find(ActionRun run, CancellationToken cancellation = default)
    {
        IMachine machine = run.Space.Machine;
        string folder = $"{run.Folder}/{run.Name}";
        (string? script, string? content, string? problem) = await Read(machine, folder, cancellation);

        if (script is null || content is null)
        {
            return new SetupSource { Problem = problem };
        }

        SetupSource own = new() { Script = script, Content = content, Folder = folder };

        if (run.ChangeId is null)
        {
            return own;
        }

        // Without a line there is nothing merged to compare with, so what unmerged files set up is theirs alone.
        if (run.LineId is null || await repositories.Find(run.Space, run.ProductId, $"refs/heads/lines/{run.LineId.AsId()}", cancellation) is not { } merged
            || (await reader.Read(run.Space, run.ProductId, merged, cancellation)).Setup is not { } theirs)
        {
            return own with { ChangeId = run.ChangeId };
        }

        CommandResult shared = await git.Try(run.Space, new GitCall { Directory = run.Space.Repository(run.ProductId), Arguments = ["cat-file", "blob", $"{merged}:{theirs.AsRelativePath()}"] }, cancellation);
        return shared.IsSuccess && shared.Output == content
            ? new SetupSource { Script = theirs, Content = content, Commit = merged }
            : own with { ChangeId = run.ChangeId };
    }

    private async Task<(string? Script, string? Content, string? Problem)> Read(IMachine machine, string folder, CancellationToken cancellation)
    {
        ActionsFile actions = await reader.Read(machine, folder, cancellation);

        if (actions.Setup is not { } script)
        {
            return (null, null, actions.Problem is { } wrong ? $"actions.json: {wrong}" : null);
        }

        CommandResult content = await machine.Run(new MachineCommand { Arguments = ["cat", $"{folder}/{script.AsRelativePath()}"], IsWhole = true }, cancellation);
        return (script, content.IsSuccess ? content.Output : null, null);
    }
}
