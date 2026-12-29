namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What turning a suite into a single product suite changes.
/// </summary>
public sealed record SingleProductPreview
{
    /// <summary>The product's name now.</summary>
    public required string ProductName { get; init; }

    /// <summary>The name it takes, which is the suite's.</summary>
    public required string Name { get; init; }

    /// <summary>The product's address now.</summary>
    public required string Address { get; init; }

    /// <summary>The address it takes.</summary>
    public required string NewAddress { get; init; }

    /// <summary>Whose role changes.</summary>
    public IReadOnlyList<RoleChange> Roles { get; init; } = [];
}
