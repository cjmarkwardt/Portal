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

    /// <summary>Whether it shows only its one product, which shares its name and URL ID.</summary>
    public bool IsSingle { get; set; }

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

    /// <summary>The lowest role that gets the source of products that say nothing else.</summary>
    public Role SourceRole { get; set; } = Role.Developer;

    /// <summary>Whether everyone gets the releases of products that say nothing else.</summary>
    public bool IsPublic { get; set; }

    /// <summary>Gets or sets whether any signed-in user acts as a Reporter on products that say nothing else.</summary>
    public bool IsOpen { get; set; }

    /// <summary>Gets or sets the accounts banned from the suite.</summary>
    public HashSet<string> Banned { get; set; } = [];

    /// <summary>Gets or sets the addresses refused to those with no role, each with the account that used it.</summary>
    public Dictionary<string, string> BannedAddresses { get; set; } = new();

    /// <summary>Gets or sets the latest addresses each account used in the suite, and when, for a ban to refuse.</summary>
    public Dictionary<string, Dictionary<string, DateTimeOffset>> UsedAddresses { get; set; } = new();

    /// <summary>Which way of keeping access the suite is in: 0 for roles that could be edited.</summary>
    public int AccessVersion { get; set; }

    /// <summary>The roles from before roles were fixed, only read to carry the suite over.</summary>
    public List<RoleData> Roles { get; set; } = [];

    /// <summary>What those roles were ticked for, only read to carry the suite over.</summary>
    public HashSet<string> Ticks { get; set; } = [];

    /// <summary>Members by user.</summary>
    public Dictionary<string, MemberData> Members { get; set; } = new();

    /// <summary>The named items instructions were before they were by kind of work, kept for an earlier version.</summary>
    public List<InstructionData> Instructions { get; set; } = [];

    /// <summary>Whether what was switched on of the old items is in the instructions for work.</summary>
    public bool IsCarried { get; set; }

    /// <summary>The instructions of each kind of work.</summary>
    public Dictionary<InstructionKind, string> Guides { get; set; } = new();

    /// <summary>Labels of the suite and its products.</summary>
    public List<LabelData> Labels { get; set; } = [];

    /// <summary>Engines.</summary>
    public List<EngineData> Engines { get; set; } = [];

    /// <summary>Invite links made for this suite.</summary>
    public List<InviteData> Invites { get; set; } = [];

    /// <summary>What the suite's address names it by.</summary>
    public string UrlId { get; set; } = "";

    /// <summary>Gets or sets its suite agents.</summary>
    public List<AgentData> Agents { get; set; } = [];

    /// <summary>Gets or sets the personal agents added to it, by their identifiers.</summary>
    public Dictionary<string, AddedData> Added { get; set; } = new();

    /// <summary>Gets or sets its default agent and level.</summary>
    public AgentPick? DefaultAgent { get; set; }

    /// <summary>Gets or sets who does each suite job.</summary>
    public Dictionary<SuiteJobKind, List<List<AgentPick>>> JobPicks { get; set; } = new();

    /// <summary>Gets or sets whose turn it is in each group.</summary>
    public Dictionary<string, int> Turns { get; set; } = new();

    /// <summary>Gets or sets the waits Hosts have been told of.</summary>
    public HashSet<string> Notified { get; set; } = [];

    /// <summary>Gets or sets the version of its engines and agents, zero before there were agents.</summary>
    public int AgentsVersion { get; set; }
}
