namespace Markwardt.Portal.Dev.Shared;

/// <summary>An engine: a provider and the way to it, which lives on a registered runner.</summary>
public sealed record EngineInfo
{
    /// <summary>Its identifier, or empty for a new one.</summary>
    public required string Id { get; init; }

    /// <summary>Its name.</summary>
    public required string Name { get; init; }

    /// <summary>Who provides the AI.</summary>
    public required ProviderKind Provider { get; init; }

    /// <summary>The runner it is on.</summary>
    public string? RunnerName { get; init; }

    /// <summary>Whether its runner is there and ready for it.</summary>
    public bool IsOnline { get; init; } = false;

    /// <summary>Whether it uses an API key rather than a subscription.</summary>
    public bool UsesApiKey { get; init; } = false;

    /// <summary>A new API key, empty to remove the one kept, or null to leave it. Never given out.</summary>
    public string? ApiKey { get; init; }

    /// <summary>Whether its runner says it is signed out or lacks its key.</summary>
    public bool NeedsSignIn { get; init; } = false;

    /// <summary>The engine whose sign-in it shares, empty for one of its own, or null to leave it.</summary>
    public string? SignInOf { get; init; }

    /// <summary>The address of the local model server.</summary>
    public string? Server { get; init; }

    /// <summary>Gets how many pieces of work may run at once on the engine, or null for any number.</summary>
    public int? MaxSessions { get; init; }

    /// <summary>The share of the subscription's usage windows its owner's work stops at.</summary>
    public double? LimitPercent { get; init; }

    /// <summary>The share work for others stops at, or null for the same as the owner's.</summary>
    public double? SharedPercent { get; init; }

    /// <summary>The tokens per period its owner's work stops at.</summary>
    public long? LimitTokens { get; init; }

    /// <summary>The tokens per period work for others stops at, or null for the same as the owner's.</summary>
    public long? SharedTokens { get; init; }

    /// <summary>The period of the token limits.</summary>
    public int LimitPeriodHours { get; init; } = 24;

    /// <summary>What was last read of its usage, as the provider and the token count give it.</summary>
    public IReadOnlyList<UsageWindow> Usage { get; init; } = [];

    /// <summary>Whether its usage can be asked for.</summary>
    public bool ReadsUsage { get; init; } = false;
}
