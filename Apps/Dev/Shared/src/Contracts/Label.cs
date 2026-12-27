namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A label of changes.
/// </summary>
public sealed record Label
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>A CSS color.</summary>
    public required string Color { get; init; }

    /// <summary>The product it belongs to, or null for the whole suite.</summary>
    public string? ProductId { get; init; }
}
