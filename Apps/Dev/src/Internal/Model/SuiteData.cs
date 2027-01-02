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

    /// <summary>Minutes between status updates from when the suite set them, only read for changes from then, and kept for an earlier version.</summary>
    public int StatusMinutes { get; set; }

    /// <summary>Where backups went before the portal had Spaces, only read to delete them.</summary>
    public string BackupLocation { get; set; } = "";

    /// <summary>When a backup was last made then, only read to tell a drive that is away from one with no backups.</summary>
    public DateTimeOffset? LastBackup { get; set; }

    /// <summary>Gets or sets who sees products that say nothing else.</summary>
    public Visibility Visibility { get; set; }

    /// <summary>Gets or sets who gets the source of products that say nothing else.</summary>
    public Source Source { get; set; }

    /// <summary>Gets or sets the reports a day by someone with no role, -1 for no limit.</summary>
    public int ReportLimit { get; set; } = 5;

    /// <summary>Gets or sets the comments a day by someone with no role, -1 for no limit.</summary>
    public int CommentLimit { get; set; } = 20;

    /// <summary>Gets or sets the reports and comments of the last day by those with no role, which the limits count.</summary>
    public List<PostData> Posts { get; set; } = [];

    /// <summary>Gets or sets the days after which a merged or cancelled change is compacted, 0 for never.</summary>
    public int CompactDays { get; set; } = 30;

    /// <summary>Gets or sets who tracks the suite.</summary>
    public HashSet<string> TrackerIds { get; set; } = [];

    /// <summary>The source role from before the settings, only read to carry the suite over.</summary>
    public Role SourceRole { get; set; } = Role.Developer;

    /// <summary>Whether releases were for everyone, only read to carry the suite over.</summary>
    public bool IsPublic { get; set; }

    /// <summary>Whether anyone could report, only read to carry the suite over.</summary>
    public bool IsOpen { get; set; }

    /// <summary>Gets or sets the accounts banned from the suite.</summary>
    public HashSet<string> Banned { get; set; } = [];

    /// <summary>Gets or sets the addresses refused to those with no role, by the hash kept of each.</summary>
    public Dictionary<string, AddressBanData> AddressBans { get; set; } = new();

    /// <summary>
    /// Gets or sets the hashes of the addresses each account used in the suite lately, and when, for a ban to refuse.
    /// </summary>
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

    /// <summary>Gets or sets its default agents, in groups that take turns and fall back, of the uses that have any.</summary>
    public Dictionary<DefaultUse, List<List<string>>> Defaults { get; set; } = new();

    /// <summary>Gets or sets its default agent and level from when agents had levels, only read to carry it over.</summary>
    public LevelPick? DefaultAgent { get; set; }

    /// <summary>Gets or sets who did each suite job when agents had levels, only read to carry them over.</summary>
    public Dictionary<SuiteJobKind, List<List<LevelPick>>> JobPicks { get; set; } = new();

    /// <summary>Gets or sets whose turn it is in each group.</summary>
    public Dictionary<string, int> Turns { get; set; } = new();

    /// <summary>Gets or sets the waits Hosts have been told of.</summary>
    public HashSet<string> Notified { get; set; } = [];

    /// <summary>Gets or sets the version of its engines and agents: zero before there were agents, one while they had levels.</summary>
    public int AgentsVersion { get; set; }

    /// <summary>Gets or sets the version of its cycles: zero while they had a prompt and an owner.</summary>
    public int CyclesVersion { get; set; }
}
