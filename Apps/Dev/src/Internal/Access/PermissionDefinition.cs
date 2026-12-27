namespace Markwardt.Portal.Dev;

/// <summary>One permission of the tables.</summary>
internal sealed record PermissionDefinition
{
    /// <summary>The key.</summary>
    public required string Key { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>What it allows, in more detail.</summary>
    public required string Tooltip { get; init; }

    /// <summary>The lowest starting role that is ticked: 1 Reporter, 2 Developer, 3 Manager, 0 none.</summary>
    public int Start { get; init; }

    /// <summary>Whether product tables hold it too.</summary>
    public bool IsProduct { get; init; }

    /// <summary>Whether only owners ever have it.</summary>
    public bool OwnerOnly { get; init; }
}
