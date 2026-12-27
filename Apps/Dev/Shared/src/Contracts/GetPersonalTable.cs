namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Who may use the viewer's local engines.
/// </summary>
public sealed record GetPersonalTable : IRequest<PermissionTable>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }
}
