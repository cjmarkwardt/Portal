namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A line's page.
/// </summary>
public sealed record GetLine : IRequest<LineView>
{
    /// <summary>The line.</summary>
    public required string LineId { get; init; }
}
