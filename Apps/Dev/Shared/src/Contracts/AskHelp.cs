namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Asks the suite's help chat a question, which is answered later.
/// </summary>
public sealed record AskHelp : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The question.</summary>
    public required string Text { get; init; }
}
