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

    /// <summary>Whether it does nothing for a rolling product, whose table leaves it out.</summary>
    public bool IsMaintainedOnly { get; init; }

    /// <summary>The name in a rolling product's table, where it differs.</summary>
    public string? RollingName { get; init; }

    /// <summary>What it allows on a rolling product, which has no lines to speak of, where that reads differently.</summary>
    public string? RollingTooltip { get; init; }
}
