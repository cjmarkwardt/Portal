namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A permission.
/// </summary>
public sealed record TableRow
{
    /// <summary>The key.</summary>
    public required string Key { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>What it allows, in more detail.</summary>
    public required string Tooltip { get; init; }

    /// <summary>Whether only owners ever have it.</summary>
    public bool OwnerOnly { get; init; } = false;
}
