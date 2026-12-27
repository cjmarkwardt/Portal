namespace Markwardt.Portal.Api;

/// <summary>
/// What a role grants.
/// </summary>
public sealed record GrantsRequest
{
    /// <summary>Gets the grants.</summary>
    public IReadOnlyList<GrantView> Grants { get; init; } = [];
}
