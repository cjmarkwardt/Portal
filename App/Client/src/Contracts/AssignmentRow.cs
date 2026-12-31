namespace Markwardt.Portal.Api;

/// <summary>
/// Large data and the Space it is in: a group of the portal or a module, or one item of a module.
/// </summary>
public sealed record AssignmentRow
{
    /// <summary>Gets the module, or the portal's own name.</summary>
    public required string Module { get; init; }

    /// <summary>Gets the name of the module or the portal.</summary>
    public required string ModuleName { get; init; }

    /// <summary>Gets the item, or empty for a group.</summary>
    public string Item { get; init; } = string.Empty;

    /// <summary>Gets the name of the item.</summary>
    public string ItemName { get; init; } = string.Empty;

    /// <summary>Gets the name of the data.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the groups that are assigned together.</summary>
    public required IReadOnlyList<string> Groups { get; init; }

    /// <summary>Gets the Space chosen, or empty for none, or for an item that of its group.</summary>
    public string Choice { get; init; } = string.Empty;

    /// <summary>Gets the name of the Space it is in.</summary>
    public string? SpaceName { get; init; }

    /// <summary>Gets a value indicating whether it can have no Space.</summary>
    public bool IsOptional { get; init; }

    /// <summary>Gets what is wrong with its Space.</summary>
    public string? Warning { get; init; }
}
