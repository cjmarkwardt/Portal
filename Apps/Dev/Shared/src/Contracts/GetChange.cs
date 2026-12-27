namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A change's page.
/// </summary>
public sealed record GetChange : IRequest<ChangeView>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }
}
