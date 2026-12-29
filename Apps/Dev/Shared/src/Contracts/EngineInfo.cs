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

    /// <summary>Whether any developer of the suite can put a change on this local engine, rather than only its person.</summary>
    public bool IsShared { get; init; } = false;

    /// <summary>Whose local engine it is.</summary>
    public Person? Owner { get; init; }

    /// <summary>The name of the computer of a local engine.</summary>
    public string? RunnerName { get; init; }

    /// <summary>Whether the computer of a local engine is connected.</summary>
    public bool IsOnline { get; init; } = false;

    /// <summary>Whether the viewer may take a local engine out of the suite.</summary>
    public bool CanRemove { get; init; } = false;

    /// <summary>Whether it has an API key rather than a subscription.</summary>
    public bool UsesApiKey { get; init; } = false;

    /// <summary>Whether its API key is to be given again, a backup having left it out.</summary>
    public bool NeedsKey { get; init; } = false;

    /// <summary>A new API key; null keeps the saved one; never sent out.</summary>
    public string? ApiKey { get; init; }

    /// <summary>
    /// The engine whose sign-in it uses, or empty for one of its own. Saving null keeps what it has, and gives a new
    /// engine its own.
    /// </summary>
    public string? SignInOf { get; init; }

    /// <summary>Whether it uses the server's own sign-in, which it was added with before engines had their own.</summary>
    public bool UsesServerSignIn { get; init; } = false;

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
