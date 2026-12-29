namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// A Setup script a product's image may be made from, or no script for a product that only has to be looked over.
/// </summary>
internal sealed record SetupUse
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The script's content.</summary>
    public string? Script { get; init; }

    /// <summary>The change whose own script it is, or null for a line's.</summary>
    public string? ChangeId { get; init; }
}
