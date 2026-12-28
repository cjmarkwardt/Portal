namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Asks an engine one question that belongs to no change, and waits for the answer. The AI gets no files, commands or
/// web, and nothing of the conversation is kept.
/// </summary>
public sealed record AskEngine : IRequest<EngineAnswer>
{
    /// <summary>The engine.</summary>
    public required EngineSpec Engine { get; init; }

    /// <summary>The question.</summary>
    public required string Prompt { get; init; }

    /// <summary>How it is to be answered.</summary>
    public required string Instructions { get; init; }
}
