namespace Markwardt.Portal.Dev;

/// <summary>A suite in the list of suites, which is kept apart from the suite's own records.</summary>
internal sealed record SuiteEntry
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The name, for where the suite itself cannot be read.</summary>
    public string Name { get; set; } = "";

    /// <summary>
    /// The folder of a suite made before suites were kept in Spaces, which is only there to be deleted; empty otherwise.
    /// </summary>
    public string Location { get; set; } = "";

    /// <summary>Where the backups of such a suite went, noted while it is being deleted.</summary>
    public string BackupLocation { get; set; } = "";

    /// <summary>Whether a portal admin leaves it out of backups.</summary>
    public bool IsLeftOut { get; set; }

    /// <summary>When the last good backup was made.</summary>
    public DateTimeOffset? LastBackup { get; set; }

    /// <summary>When a backup was last tried.</summary>
    public DateTimeOffset? LastBackupTry { get; set; }

    /// <summary>What the last backup failed with.</summary>
    public string? BackupError { get; set; }

    /// <summary>Whether it is from before Spaces, and waits to be deleted.</summary>
    [JsonIgnore]
    public bool IsOld => Location.Length > 0;
}
