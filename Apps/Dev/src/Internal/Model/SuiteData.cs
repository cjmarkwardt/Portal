namespace Markwardt.Portal.Dev;

/// <summary>A suite's own record: settings, roles, the suite's table, members and what belongs to no product.</summary>
internal sealed record SuiteData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The name.</summary>
    public string Name { get; set; } = "";

    /// <summary>Whether in use.</summary>
    public LifeState State { get; set; }

    /// <summary>Minutes between status updates.</summary>
    public int StatusMinutes { get; set; }

    /// <summary>Where backups go.</summary>
    public string BackupLocation { get; set; } = "";

    /// <summary>Hours between backups.</summary>
    public int BackupHours { get; set; }

    /// <summary>When the last good backup was made.</summary>
    public DateTimeOffset? LastBackup { get; set; }

    /// <summary>When a backup was last tried.</summary>
    public DateTimeOffset? LastBackupTry { get; set; }

    /// <summary>What the last backup failed with.</summary>
    public string? BackupError { get; set; }

    /// <summary>Added roles, lowest first, and side roles.</summary>
    public List<RoleData> Roles { get; set; } = [];

    /// <summary>The suite's table: role and permission joined by a bar.</summary>
    public HashSet<string> Ticks { get; set; } = [];

    /// <summary>Members by user.</summary>
    public Dictionary<string, MemberData> Members { get; set; } = new();

    /// <summary>Instructions.</summary>
    public List<InstructionData> Instructions { get; set; } = [];

    /// <summary>Labels of the suite and its products.</summary>
    public List<LabelData> Labels { get; set; } = [];

    /// <summary>Engines.</summary>
    public List<EngineData> Engines { get; set; } = [];

    /// <summary>Invite links made for this suite.</summary>
    public List<InviteData> Invites { get; set; } = [];

    /// <summary>The default engine.</summary>
    public string? DefaultEngineId { get; set; }

    /// <summary>The default model.</summary>
    public string? DefaultModel { get; set; }

    /// <summary>The default effort.</summary>
    public string? DefaultEffort { get; set; }

    /// <summary>What the suite's address names it by.</summary>
    public string UrlId { get; set; } = "";
}
