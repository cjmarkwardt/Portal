namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A suite's members.
/// </summary>
public sealed record GetMembers : IRequest<MembersView>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }
}
