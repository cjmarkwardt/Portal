namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Reopens a cancelled change.
/// </summary>
public sealed record ReopenChange : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }
}
