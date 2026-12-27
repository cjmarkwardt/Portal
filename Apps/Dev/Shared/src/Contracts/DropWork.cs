namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Abandons paused work.
/// </summary>
public sealed record DropWork : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }
}
