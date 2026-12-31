namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The backups of all suites.
/// </summary>
public sealed record BackupsView
{
    /// <summary>Whether backups have somewhere to go.</summary>
    public required bool IsAvailable { get; init; }

    /// <summary>Hours between backups.</summary>
    public required int Hours { get; init; }

    /// <summary>The suites there are.</summary>
    public IReadOnlyList<SuiteBackups> Suites { get; init; } = [];

    /// <summary>The deleted suites whose backups are still kept.</summary>
    public IReadOnlyList<DeletedBackups> Deleted { get; init; } = [];
}
