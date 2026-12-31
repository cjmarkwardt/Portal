namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Opens a change in Report for work.
/// </summary>
public sealed record OpenChange : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }
}
