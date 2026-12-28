namespace Markwardt.Portal.Dev;

/// <summary>A product.</summary>
internal sealed record ProductData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The name.</summary>
    public string Name { get; set; } = "";

    /// <summary>The kind.</summary>
    public ProductKind Kind { get; set; }

    /// <summary>What the product's address names it by.</summary>
    public string UrlId { get; set; } = "";

    /// <summary>The number of the newest change, so that none is used twice.</summary>
    public int NextNumber { get; set; }

    /// <summary>Whether in use.</summary>
    public LifeState State { get; set; }

    /// <summary>The product's table: role and permission joined by a bar.</summary>
    public Dictionary<string, CellState> Cells { get; set; } = new();

    /// <summary>Default engine.</summary>
    public string? DefaultEngineId { get; set; }

    /// <summary>Default model.</summary>
    public string? DefaultModel { get; set; }

    /// <summary>Default effort.</summary>
    public string? DefaultEffort { get; set; }

    /// <summary>Actions.</summary>
    public List<ActionData> Actions { get; set; } = [];

    /// <summary>Secrets.</summary>
    public List<SecretData> Secrets { get; set; } = [];

    /// <summary>Download tokens.</summary>
    public List<TokenData> Tokens { get; set; } = [];

    /// <summary>Change cycles.</summary>
    public List<CycleData> Cycles { get; set; } = [];
}
