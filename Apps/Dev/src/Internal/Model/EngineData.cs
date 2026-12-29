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

    /// <summary>The registered runner it is on.</summary>
    public string? ComputerId { get; set; }

    /// <summary>Whether its runner keeps an API key for a local engine, which the server does not.</summary>
    public bool HasKey { get; set; }

    /// <summary>The models last read from a local engine's provider, to choose from while its runner is away.</summary>
    public List<ModelOption> Offered { get; set; } = [];

    /// <summary>The API key of a server engine.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Whether it ran on an API key that a backup left out, to be given again before it works.</summary>
    public bool NeedsKey { get; set; }

    /// <summary>The sign-in of its subscription, or null for the server's own.</summary>
    public string? SignInId { get; set; }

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

    /// <summary>Recent token use.</summary>
    public List<TokenUse> Uses { get; set; } = [];

    /// <summary>Provider usage windows.</summary>
    public List<UsageWindow> Windows { get; set; } = [];

    /// <summary>When a reached provider limit resets.</summary>
    public DateTimeOffset? BlockedUntil { get; set; }
}
