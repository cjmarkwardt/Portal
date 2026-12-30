namespace Markwardt.Portal.Dev;

/// <summary>A product.</summary>
internal sealed record ProductData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The name.</summary>
    public string Name { get; set; } = "";

    /// <summary>
    /// The folder its files are in wherever they are used, set once; empty for a product from before names could
    /// change, whose folder is its name.
    /// </summary>
    public string Folder { get; set; } = "";

    /// <summary>The folder its files are in.</summary>
    [JsonIgnore]
    public string FolderName => Folder.Length > 0 ? Folder : Name;

    /// <summary>The kind.</summary>
    public ProductKind Kind { get; set; }

    /// <summary>What the product's address names it by.</summary>
    public string UrlId { get; set; } = "";

    /// <summary>The number of the newest change, so that none is used twice.</summary>
    public int NextNumber { get; set; }

    /// <summary>Whether in use.</summary>
    public LifeState State { get; set; }

    /// <summary>The lowest role that gets the source, or null for the suite's.</summary>
    public Role? SourceRole { get; set; }

    /// <summary>Whether everyone gets the releases, or null for the suite's.</summary>
    public bool? IsPublic { get; set; }

    /// <summary>Gets or sets whether any signed-in user acts as a Reporter on it, or null for the suite's.</summary>
    public bool? IsOpen { get; set; }

    /// <summary>The product's table from before roles were fixed, only read to carry the suite over.</summary>
    public Dictionary<string, string> Cells { get; set; } = new();

    /// <summary>What the product adds to the suite's instructions of each kind of work.</summary>
    public Dictionary<InstructionKind, string> Guides { get; set; } = new();

    /// <summary>Gets or sets the approved Deploy script of each line.</summary>
    public Dictionary<string, DeployApproval> Approvals { get; set; } = new();

    /// <summary>Secrets.</summary>
    public List<SecretData> Secrets { get; set; } = [];

    /// <summary>Download tokens.</summary>
    public List<TokenData> Tokens { get; set; } = [];

    /// <summary>Change cycles.</summary>
    public List<CycleData> Cycles { get; set; } = [];

    /// <summary>Gets or sets its own default agent and level.</summary>
    public AgentPick? DefaultAgent { get; set; }
}
