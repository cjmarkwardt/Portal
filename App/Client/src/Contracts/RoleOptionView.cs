namespace Markwardt.Portal.Api;

/// <summary>
/// A role that can be given.
/// </summary>
public sealed record RoleOptionView
{
    /// <summary>Gets the identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets what it is for.</summary>
    public string Description { get; init; } = string.Empty;
}
