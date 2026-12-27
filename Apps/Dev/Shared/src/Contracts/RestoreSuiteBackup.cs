namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Puts a suite back as a backup had it.
/// </summary>
public sealed record RestoreSuiteBackup : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The backup.</summary>
    public required string Backup { get; init; }
}
