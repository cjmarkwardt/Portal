namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// What an engine is opened for.
/// </summary>
internal sealed record EngineTask
{
    /// <summary>What it does.</summary>
    public required EngineTaskKind Kind { get; init; }

    /// <summary>What the conversation belongs to: a change, or the job of work outside one.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The engine.</summary>
    public required EngineSpec Engine { get; init; }

    /// <summary>Where the AI works, or nothing for work that alters nothing.</summary>
    public IWorkEnvironment? Environment { get; init; }

    /// <summary>The name of the product edited.</summary>
    public string Product { get; init; } = "";

    /// <summary>The instructions for the AI.</summary>
    public string Instructions { get; init; } = "";

    /// <summary>A summary of the earlier conversation, for an engine that has none.</summary>
    public string? History { get; init; }

    /// <summary>What went on elsewhere since the conversation was last used, for one that goes on.</summary>
    public string? Missed { get; init; }

    /// <summary>Whether images can be made for it.</summary>
    public bool MakesImages { get; init; } = false;

    /// <summary>Whether interrupted work goes on.</summary>
    public bool Continue { get; init; } = false;

    /// <summary>Whether the change's own conversation is left alone.</summary>
    public bool IsAside { get; init; } = false;

    /// <summary>Whether it only writes something: it gets no tool to do anything with.</summary>
    public bool IsQuiet => Kind is EngineTaskKind.Title or EngineTaskKind.Highlights or EngineTaskKind.Summary or EngineTaskKind.Question;

    /// <summary>Whether it may run commands, which only work in an environment does.</summary>
    public bool MayRunCommands => !IsQuiet && Kind != EngineTaskKind.Help && Environment is not null;

    /// <summary>Whether it may read and search the web.</summary>
    public bool MayUseWeb => !IsQuiet;

    /// <summary>Whether it may make images.</summary>
    public bool MayMakeImages => MakesImages && !IsQuiet && Kind != EngineTaskKind.Help;
}
