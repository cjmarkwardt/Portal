namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Sets or cancels resuming by itself; all null cancels.
/// </summary>
public sealed record SetAutoResume : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>At a time.</summary>
    public DateTimeOffset? At { get; init; }

    /// <summary>After a length of time.</summary>
    public int? AfterMinutes { get; init; }

    /// <summary>Once usage is below this percent.</summary>
    public double? BelowUsage { get; init; }
}
