namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Shares a saved prompt with everyone who may edit prompts, for good, as whoever saved it may.
/// </summary>
public sealed record SharePrompt : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The prompt.</summary>
    public required string PromptId { get; init; }

    /// <summary>Whether it is to be shared, which is refused as false once it is.</summary>
    public required bool Shared { get; init; }
}
