namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Starts or queues AI work. A change keeps one copy and, for each engine, one conversation.
/// </summary>
public sealed record StartJob : IRequest<Done>
{
    /// <summary>The identifier, new for every job.</summary>
    public required string JobId { get; init; }

    /// <summary>What it is.</summary>
    public required JobKind Kind { get; init; }

    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The product to edit; its LineId is the change's line.</summary>
    public required ProductSource Product { get; init; }

    /// <summary>What its line uses, to read.</summary>
    public IReadOnlyList<ProductSource> Uses { get; init; } = [];

    /// <summary>The engine.</summary>
    public required EngineSpec Engine { get; init; }

    /// <summary>What to do.</summary>
    public required string Prompt { get; init; }

    /// <summary>The instructions for the AI.</summary>
    public required string Instructions { get; init; }

    /// <summary>Files given with the prompt.</summary>
    public IReadOnlyList<JobAttachment> Attachments { get; init; } = [];

    /// <summary>A summary of the earlier conversation, when the engine has none.</summary>
    public string? History { get; init; }

    /// <summary>What went on elsewhere since the change's conversation with this engine was last used.</summary>
    public string? Missed { get; init; }

    /// <summary>Everything said and done on the change, kept as a file the AI may read.</summary>
    public string? Record { get; init; }

    /// <summary>Whether the AI may make images, which are asked for with <see cref="WorkerEventKind.Image" />.</summary>
    public bool MakesImages { get; init; } = false;

    /// <summary>The change's title, for commit messages.</summary>
    public string Title { get; init; } = "";

    /// <summary>Who is credited.</summary>
    public IReadOnlyList<Contributor> Credits { get; init; } = [];

    /// <summary>Whether to continue interrupted work; the prompt then only says to go on.</summary>
    public bool Continue { get; init; } = false;

    /// <summary>Whether the change's own conversation is left alone, the job's being thrown away with it.</summary>
    public bool IsAside { get; init; } = false;

    /// <summary>What goes first when work waits: the lower.</summary>
    public int Priority { get; init; }
}
