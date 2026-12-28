namespace Markwardt.Portal.Dev;

/// <summary>
/// A role from before roles were fixed, only read to carry a suite over.
/// </summary>
internal sealed record RoleData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The name.</summary>
    public string Name { get; set; } = "";

    /// <summary>Whether it was a side role.</summary>
    public bool IsSide { get; set; }
}
