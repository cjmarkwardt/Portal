namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A suite's settings.
/// </summary>
public sealed record SuiteSettings
{
    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>The lowest role that gets the source of products.</summary>
    public Role SourceRole { get; init; } = Role.Developer;

    /// <summary>Whether everyone gets the releases of products.</summary>
    public bool IsPublic { get; init; } = false;

    /// <summary>Whether any signed-in user acts as a Reporter on products that say nothing else.</summary>
    public bool IsOpen { get; init; } = false;

    /// <summary>How often the AI reports status.</summary>
    public int StatusMinutes { get; init; } = 5;

    /// <summary>Where the suite is stored.</summary>
    public required string Location { get; init; }

    /// <summary>Where backups go.</summary>
    public required string BackupLocation { get; init; }

    /// <summary>Hours between backups.</summary>
    public int BackupHours { get; init; } = 24;

    /// <summary>When the last good backup was made.</summary>
    public DateTimeOffset? LastBackup { get; init; }

    /// <summary>What the last backup failed with.</summary>
    public string? BackupError { get; init; }

    /// <summary>The backups there are, newest first.</summary>
    public IReadOnlyList<string> Backups { get; init; } = [];
}
