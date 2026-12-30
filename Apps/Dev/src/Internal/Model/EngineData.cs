namespace Markwardt.Portal.Dev;

/// <summary>A provider of AI and the way to it, on a runner of the person it belongs to.</summary>
internal sealed record EngineData
{
    /// <summary>Gets or sets its identifier.</summary>
    public required string Id { get; set; }

    /// <summary>Gets or sets its name.</summary>
    public string Name { get; set; } = "";

    /// <summary>Gets or sets who provides the AI.</summary>
    public ProviderKind Provider { get; set; }

    /// <summary>Gets or sets whose it is.</summary>
    public string? OwnerId { get; set; }

    /// <summary>Gets or sets the registered runner it is on.</summary>
    public string? ComputerId { get; set; }

    /// <summary>Gets or sets a value indicating whether its runner keeps an API key for it.</summary>
    public bool HasKey { get; set; }

    /// <summary>Gets or sets a value indicating whether its runner says it is signed out or lacks its key.</summary>
    public bool IsUnready { get; set; }

    /// <summary>Gets or sets what the provider listed when its runner last read it.</summary>
    public List<ModelOption> Offered { get; set; } = [];

    /// <summary>Gets or sets the sign-in it uses, which the runner keeps.</summary>
    public string? SignInId { get; set; }

    /// <summary>Gets or sets the address of the local model server.</summary>
    public string? Server { get; set; }

    public int? MaxSessions { get; set; }

    /// <summary>Gets or sets the share of the usage windows its owner's work stops at.</summary>
    public double? LimitPercent { get; set; }

    /// <summary>Gets or sets the share work for others stops at, or null for the same.</summary>
    public double? SharedPercent { get; set; }

    /// <summary>Gets or sets the tokens per period its owner's work stops at.</summary>
    public long? LimitTokens { get; set; }

    /// <summary>Gets or sets the tokens per period work for others stops at, or null for the same.</summary>
    public long? SharedTokens { get; set; }

    /// <summary>Gets or sets the period of the token limits.</summary>
    public int LimitPeriodHours { get; set; } = 24;

    /// <summary>Gets or sets the tokens recently taken.</summary>
    public List<TokenUse> Uses { get; set; } = [];

    /// <summary>Gets or sets the provider's usage windows as last read.</summary>
    public List<UsageWindow> Windows { get; set; } = [];

    /// <summary>Gets or sets until when the provider refuses work.</summary>
    public DateTimeOffset? BlockedUntil { get; set; }

    /// <summary>Gets or sets the models the provider refuses work with.</summary>
    public List<ModelBlock> BlockedModels { get; set; } = [];

    /// <summary>Gets or sets a value indicating whether its owner has been told that it is signed out or lacks its key.</summary>
    public bool IsOwnerTold { get; set; }
}
