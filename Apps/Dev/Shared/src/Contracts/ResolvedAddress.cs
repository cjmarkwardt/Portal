namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What an address names.
/// </summary>
public sealed record ResolvedAddress
{
    /// <summary>The kind of thing.</summary>
    public required AddressKind Kind { get; init; }

    /// <summary>Its identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The suite it is in.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The product it is or is in.</summary>
    public string? ProductId { get; init; }

    /// <summary>The readable path of the same, to show in its place.</summary>
    public required string Path { get; init; }

    /// <summary>Whether the address is of the thing's files.</summary>
    public bool IsFiles { get; init; } = false;
}
