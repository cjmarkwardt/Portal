namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Backs a suite up at once.
/// </summary>
public sealed record BackupNow : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }
}
