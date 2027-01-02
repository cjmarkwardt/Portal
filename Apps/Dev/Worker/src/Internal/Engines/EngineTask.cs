namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// What an engine is opened for.
/// </summary>
internal sealed record EngineTask
{
    /// <summary>What it does.</summary>
    public required EngineTaskKind Kind { get; init; }

    /// <summary>What the conversation belongs to: a change, a chat, or nothing for a question that keeps none.</summary>
    public string ChangeId { get; init; } = "";

    /// <summary>The engine.</summary>
    public required EngineSpec Engine { get; init; }

    /// <summary>The helpers the AI may hand tasks to by name.</summary>
    public IReadOnlyList<HelperSpec> Helpers { get; init; } = [];

    /// <summary>Whether the AI may also hand tasks to helpers on its own model.</summary>
    public bool HelpsItself { get; init; } = false;

    /// <summary>Where the AI works, or nothing for work that alters nothing.</summary>
    public IWorkEnvironment? Environment { get; init; }

    /// <summary>The instructions for the AI.</summary>
    public string Instructions { get; init; } = "";

    /// <summary>A summary of the earlier conversation, for an engine that has none.</summary>
    public string? History { get; init; }

    /// <summary>What went on elsewhere since the conversation was last used, for one that goes on.</summary>
    public string? Missed { get; init; }

    /// <summary>What else the AI is told beside the prompt.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    /// <summary>The tools for journals, or null for work that has none.</summary>
    public JournalTools? Journals { get; init; }

    /// <summary>About how often the AI reports what it is at, or null for never.</summary>
    public TimeSpan? StatusInterval { get; init; }

    /// <summary>Whether the AI first says what it understood of a prompt.</summary>
    public bool ConfirmsPrompts { get; init; } = false;

    /// <summary>What the work is to say of itself when it ends.</summary>
    public WorkAsks Asks { get; init; } = new();

    /// <summary>What can be done with images for it, or null for nothing.</summary>
    public ImageOffer? Images { get; init; }

    /// <summary>Whether it may run commands and alter files, which only work in an environment does.</summary>
    public bool MayRunCommands => Kind == EngineTaskKind.Work && Environment is not null;

    /// <summary>Whether it may read and search the web.</summary>
    public bool MayUseWeb => Kind != EngineTaskKind.Question;

    /// <summary>Whether it may make images.</summary>
    public bool MayMakeImages => Images is not null && Kind == EngineTaskKind.Work;
}
