namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Deletes a change's copy and conversations.
/// </summary>
public sealed record DeleteCopy : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>A line made for this change alone, whose branch goes too.</summary>
    public string? LineId { get; init; }
}
