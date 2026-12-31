namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// One suite's backups.
/// </summary>
public sealed record SuiteBackups
{
    /// <summary>The suite.</summary>
    public required string Id { get; init; }

    /// <summary>The suite's name.</summary>
    public required string Name { get; init; }

    /// <summary>Whether it is left out of backups.</summary>
    public bool IsLeftOut { get; init; }

    /// <summary>When the last good backup was made.</summary>
    public DateTimeOffset? LastBackup { get; init; }

    /// <summary>What the last backup failed with.</summary>
    public string? Error { get; init; }

    /// <summary>Why its backups may be lost with the suite.</summary>
    public string? Warning { get; init; }

    /// <summary>The backups there are, newest first.</summary>
    public IReadOnlyList<string> Backups { get; init; } = [];
}
