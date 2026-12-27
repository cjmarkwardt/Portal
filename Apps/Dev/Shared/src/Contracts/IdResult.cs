namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The identifier of what was made.
/// </summary>
public sealed record IdResult
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }
}
