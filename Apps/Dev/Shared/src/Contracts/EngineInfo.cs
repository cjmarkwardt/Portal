namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// An engine.
/// </summary>
public sealed record EngineInfo
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>The provider.</summary>
    public required ProviderKind Provider { get; init; }

    /// <summary>Whether it runs on a user's computer.</summary>
    public bool IsLocal { get; init; } = false;

    /// <summary>Whether developers may use this local engine besides its owner.</summary>
    public bool IsShared { get; init; } = false;

    /// <summary>Whose local engine it is.</summary>
    public Person? Owner { get; init; }

    /// <summary>The computer of a local engine.</summary>
    public string? ComputerId { get; init; }

    /// <summary>Whether it has an API key rather than a subscription.</summary>
    public bool UsesApiKey { get; init; } = false;

    /// <summary>A new API key; null keeps the saved one; never sent out.</summary>
    public string? ApiKey { get; init; }

    /// <summary>The model server of local models.</summary>
    public string? Server { get; init; }

    /// <summary>The models and efforts allowed.</summary>
    public IReadOnlyList<ModelOption> Models { get; init; } = [];

    /// <summary>The model it runs when none is named, or null for the first.</summary>
    public string? DefaultModel { get; init; }

    /// <summary>The effort it runs at when none is named, or null for medium.</summary>
    public string? DefaultEffort { get; init; }

    /// <summary>The largest share of a subscription's windows.</summary>
    public double? LimitPercent { get; init; }

    /// <summary>Tokens per period, for an API key.</summary>
    public long? LimitTokens { get; init; }

    /// <summary>The period.</summary>
    public int LimitPeriodHours { get; init; } = 24;

    /// <summary>Current usage.</summary>
    public IReadOnlyList<UsageWindow> Usage { get; init; } = [];

    /// <summary>Whether the viewer may have its usage read from the provider, which is asked for apart.</summary>
    public bool ReadsUsage { get; init; } = false;

    /// <summary>Whether the viewer may change it.</summary>
    public bool CanManage { get; init; } = false;
}
