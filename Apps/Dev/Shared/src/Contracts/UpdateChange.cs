namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Brings a change up to date with its line, the AI resolving whatever does not fit.
/// </summary>
public sealed record UpdateChange : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }
}
