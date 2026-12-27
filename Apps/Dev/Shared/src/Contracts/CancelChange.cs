namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Cancels a change.
/// </summary>
public sealed record CancelChange : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>Why.</summary>
    public string? Reason { get; init; }

    /// <summary>The change of the same product that already covers it, when it is a duplicate.</summary>
    public string? DuplicateOfId { get; init; }
}
