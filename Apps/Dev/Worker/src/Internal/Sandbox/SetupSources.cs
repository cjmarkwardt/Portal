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

    /// <summary>The folder with the product's files the script runs on.</summary>
    public string Folder { get; init; } = "";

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
internal sealed class SetupSources(IActionsReader reader, ICopyStore copies, IRepositoryStore repositories) : ISetupSources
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
        if (run.LineId is null)
        {
            return own with { ChangeId = run.ChangeId };
        }

        string merged;

        using (await run.Space.Lock(cancellation))
        {
            merged = await copies.Shared(run.Space, run.ProductId, await repositories.Head(run.Space, run.ProductId, run.LineId, cancellation), cancellation);
        }

        (string? theirs, string? shared, _) = await Read(machine, merged, cancellation);
        return theirs is not null && shared == content
            ? new SetupSource { Script = theirs, Content = content, Folder = merged }
            : own with { ChangeId = run.ChangeId };
    }

    private async Task<(string? Script, string? Content, string? Problem)> Read(IMachine machine, string folder, CancellationToken cancellation)
    {
        ActionsFile actions = await reader.Read(machine, folder, cancellation);

        if (actions.Setup is not { } script)
        {
            return (null, null, actions.Problem is { } wrong ? $"actions.json: {wrong}" : null);
        }

        CommandResult content = await machine.Run(new MachineCommand { Arguments = ["cat", $"{folder}/{script.AsRelativePath()}"] }, cancellation);
        return (script, content.IsSuccess ? content.Output : null, null);
    }
}
