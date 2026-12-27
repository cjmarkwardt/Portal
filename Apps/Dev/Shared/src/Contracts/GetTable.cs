namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A suite's or product's permission table.
/// </summary>
public sealed record GetTable : IRequest<PermissionTable>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The product, or null for the suite's table.</summary>
    public string? ProductId { get; init; }
}
