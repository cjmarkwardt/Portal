namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Asks an engine one question that belongs to no change, and waits for the answer. The AI gets no files of anything
/// and no commands, the web only when asked for, and nothing of the conversation is kept.
/// </summary>
public sealed record AskEngine : IRequest<EngineAnswer>
{
    /// <summary>The engine.</summary>
    public required EngineSpec Engine { get; init; }

    /// <summary>The question.</summary>
    public required string Prompt { get; init; }

    /// <summary>How it is to be answered.</summary>
    public required string Instructions { get; init; }

    /// <summary>The shape of the answer, which is then given as JSON, or null for plain text.</summary>
    public AnswerShape? Shape { get; init; }

    /// <summary>What to report it as while it waits for the model and once it no longer does, or null to report nothing.</summary>
    public string? JobId { get; init; }

    /// <summary>Whether the AI can read and search the web to answer.</summary>
    public bool AllowsWeb { get; init; }
}
