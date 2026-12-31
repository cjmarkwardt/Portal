namespace Markwardt.Portal.Api;

/// <summary>
/// The Spaces, what is in them and the portal's backups.
/// </summary>
public sealed record StorageView
{
    /// <summary>Gets the Spaces.</summary>
    public required IReadOnlyList<SpaceRow> Spaces { get; init; }

    /// <summary>Gets the large data and where each of it is.</summary>
    public required IReadOnlyList<AssignmentRow> Assignments { get; init; }

    /// <summary>Gets the portal backups, the newest first.</summary>
    public required IReadOnlyList<BackupRow> Backups { get; init; }

    /// <summary>Gets a value indicating whether portal backups have a Space.</summary>
    public bool HasBackupSpace { get; init; }

    /// <summary>Gets when the last portal backup was made.</summary>
    public DateTimeOffset? LastBackup { get; init; }

    /// <summary>Gets what is wrong with the backups.</summary>
    public string? BackupProblem { get; init; }

    /// <summary>Gets the minimum free room of a Space, in gigabytes.</summary>
    public int MinimumGigabytes { get; init; }

    /// <summary>Gets a value indicating whether maintenance mode is on.</summary>
    public bool InMaintenance { get; init; }

    /// <summary>Gets a value indicating whether data is moving.</summary>
    public bool IsMoving { get; init; }

    /// <summary>Gets why the last move did not go through, or what it left.</summary>
    public string? MoveProblem { get; init; }
}
