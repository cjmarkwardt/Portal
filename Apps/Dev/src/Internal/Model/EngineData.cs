namespace Markwardt.Portal.Dev;

/// <summary>An engine.</summary>
internal sealed record EngineData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The name.</summary>
    public string Name { get; set; } = "";

    /// <summary>The provider.</summary>
    public ProviderKind Provider { get; set; }

    /// <summary>Whether on a user's computer.</summary>
    public bool IsLocal { get; set; }

    /// <summary>Whose local engine it is.</summary>
    public string? OwnerId { get; set; }

    /// <summary>Its computer.</summary>
    public string? ComputerId { get; set; }

    /// <summary>The API key.</summary>
    public string? ApiKey { get; set; }

    /// <summary>The model server.</summary>
    public string? Server { get; set; }

    /// <summary>Allowed models.</summary>
    public List<ModelOption> Models { get; set; } = [];

    /// <summary>The model it runs when none is named.</summary>
    public string? DefaultModel { get; set; }

    /// <summary>The effort it runs at when none is named.</summary>
    public string? DefaultEffort { get; set; }

    /// <summary>Share of subscription windows.</summary>
    public double? LimitPercent { get; set; }

    /// <summary>Tokens per period.</summary>
    public long? LimitTokens { get; set; }

    /// <summary>The period.</summary>
    public int LimitPeriodHours { get; set; }

    /// <summary>Whether developers may use this local engine besides its owner.</summary>
    public bool IsShared { get; set; }

    /// <summary>The roles from before roles were fixed that it was ticked for, only read to carry the suite over.</summary>
    public HashSet<string> RoleIds { get; set; } = [];

    /// <summary>Recent token use.</summary>
    public List<TokenUse> Uses { get; set; } = [];

    /// <summary>Provider usage windows.</summary>
    public List<UsageWindow> Windows { get; set; } = [];

    /// <summary>When a reached provider limit resets.</summary>
    public DateTimeOffset? BlockedUntil { get; set; }
}
