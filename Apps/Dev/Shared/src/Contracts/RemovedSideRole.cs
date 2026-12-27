namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A side role that is deleted with the role it branches off.
/// </summary>
public sealed record RemovedSideRole
{
    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>The name of the product it belongs to, or null.</summary>
    public string? ProductName { get; init; }

    /// <summary>How many members have it.</summary>
    public required int Holders { get; init; }
}
