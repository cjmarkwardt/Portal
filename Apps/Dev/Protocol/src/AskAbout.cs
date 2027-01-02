namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Asks an engine a question about a change or a line and waits for the answer. The AI reads its files as they are in the
/// state named, and what they use, but can alter nothing and run no commands; the chat's conversation is kept.
/// </summary>
public sealed record AskAbout : IRequest<EngineAnswer>
{
    /// <summary>The job, under which the worker reports that it waits for the model and what the AI asks of journals.</summary>
    public string JobId { get; init; } = "";

    /// <summary>What the AI may do with journals, which are asked for with <see cref="WorkerEventKind.Journal" />.</summary>
    public JournalAccess Journals { get; init; }

    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The change, or null for a line, whose files are read from the copy all of its readers share.</summary>
    public string? ChangeId { get; init; }

    /// <summary>What the conversation is kept under.</summary>
    public required string SessionId { get; init; }

    /// <summary>The states to read, that of the change or line first.</summary>
    public required IReadOnlyList<ProductSource> Products { get; init; }

    /// <summary>The engine.</summary>
    public required EngineSpec Engine { get; init; }

    /// <summary>The helpers the AI may hand tasks to by name, which may do what it may itself.</summary>
    public IReadOnlyList<HelperSpec> Helpers { get; init; } = [];

    /// <summary>Whether the AI may also hand tasks to helpers on its own model.</summary>
    public bool HelpsItself { get; init; } = false;

    /// <summary>The question.</summary>
    public required string Prompt { get; init; }

    /// <summary>How it is to be answered.</summary>
    public required string Instructions { get; init; }

    /// <summary>The shape its answer must have, or null for words.</summary>
    public AnswerShape? Shape { get; init; }

    /// <summary>What was said before, for an engine that has no conversation of the chat.</summary>
    public string? History { get; init; }

    /// <summary>What was said elsewhere since, for one that has.</summary>
    public string? Missed { get; init; }

    /// <summary>Everything said and done on the change, which the AI can look up.</summary>
    public string? Record { get; init; }

    /// <summary>Whether the conversation is for this question alone, and forgotten once it is answered.</summary>
    public bool IsOnce { get; init; } = false;
}
