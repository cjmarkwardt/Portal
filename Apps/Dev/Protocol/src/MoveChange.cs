namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Brings a change with no file edits to its line's newest state, which needs no AI. One with edits, or with work
/// under way, is left as it is.
/// </summary>
public sealed record MoveChange : IRequest<ChangeMoved>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The line.</summary>
    public required string LineId { get; init; }

    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }
}
