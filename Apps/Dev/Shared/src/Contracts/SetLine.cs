namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Sets the line of a change not yet worked on.
/// </summary>
public sealed record SetLine : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The line.</summary>
    public string? LineId { get; init; }
}
