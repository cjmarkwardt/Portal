namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Asks what removing a role would take with it.
/// </summary>
public sealed record PreviewRemoveRole : IRequest<RoleRemoval>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The role.</summary>
    public required string RoleId { get; init; }
}
