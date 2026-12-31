namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Marks a change to be kept whole rather than compacted once it has been merged or cancelled for a while.
/// </summary>
public sealed record SetKeepWhole : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>Whether to keep it whole.</summary>
    public required bool Keep { get; init; }
}
