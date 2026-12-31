namespace Markwardt.Portal.Api;

/// <summary>
/// Which Space data goes to.
/// </summary>
public sealed record AssignRequest
{
    /// <summary>Gets the module, or the portal's own name.</summary>
    public required string Module { get; init; }

    /// <summary>Gets the groups.</summary>
    public required IReadOnlyList<string> Groups { get; init; }

    /// <summary>Gets the item, or empty for the groups as a whole.</summary>
    public string Item { get; init; } = string.Empty;

    /// <summary>Gets the Space, or empty for none, or for an item that of its group.</summary>
    public string Space { get; init; } = string.Empty;
}
