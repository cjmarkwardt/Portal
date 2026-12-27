namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Sets which lines of other products a line uses.
/// </summary>
public sealed record SetLineUses : IRequest<Done>
{
    /// <summary>The line.</summary>
    public required string LineId { get; init; }

    /// <summary>The lines.</summary>
    public IReadOnlyList<string> UsedLineIds { get; init; } = [];
}
