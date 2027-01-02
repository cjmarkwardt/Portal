namespace Markwardt.Portal.Dev;

/// <summary>What an engine is held to.</summary>
internal interface IEngineRules
{
    /// <summary>Whether a provider says which models it has and is signed in; a local model server does neither.</summary>
    /// <param name="provider">The provider.</param>
    /// <returns>Whether it does.</returns>
    bool IsListed(ProviderKind provider);

    /// <summary>Whether an engine uses a subscription, which is signed in and can say what is used of it.</summary>
    /// <param name="engine">The engine.</param>
    /// <returns>Whether it does.</returns>
    bool SignsIn(EngineData engine);

    /// <summary>Whether an engine can use services linked to its account, which takes a sign-in of a provider that has them.</summary>
    /// <param name="engine">The engine.</param>
    /// <returns>Whether it can.</returns>
    bool HasConnectors(EngineData engine);

    /// <summary>Checks and takes over the name, addresses, linked services and limits of an engine.</summary>
    /// <param name="engine">The engine.</param>
    /// <param name="info">The engine as it is to be.</param>
    /// <exception cref="DevException">Something of it is not allowed.</exception>
    void Apply(EngineData engine, EngineInfo info);

    /// <summary>The sign-in of another engine, to be shared with it.</summary>
    /// <param name="siblings">The engines it may share with.</param>
    /// <param name="engineId">The one named.</param>
    /// <param name="provider">The provider.</param>
    /// <returns>Its sign-in.</returns>
    /// <exception cref="DevException">It is not one that signs in with that provider.</exception>
    string? SignInOf(IEnumerable<EngineData> siblings, string engineId, ProviderKind provider);

    /// <summary>
    /// Gives an engine its sign-in: one of its own unless it is told to share one, and none where a key takes its place.
    /// </summary>
    /// <param name="engine">The engine, its key already set.</param>
    /// <param name="siblings">The engines it may share with, it among them.</param>
    /// <param name="of">The engine to share with, empty for one of its own, or null to keep what it has.</param>
    /// <param name="signedIn">Whether it had a subscription before.</param>
    void SignIn(EngineData engine, IReadOnlyList<EngineData> siblings, string? of, bool signedIn);
}

/// <inheritdoc />
internal sealed class EngineRules : IEngineRules
{
    private readonly int mostConnectors = 50;

    private readonly int longestText = 500;

    /// <inheritdoc />
    public bool IsListed(ProviderKind provider)
        => provider is not ProviderKind.Local;

    /// <inheritdoc />
    public bool SignsIn(EngineData engine)
        => !engine.HasKey && IsListed(engine.Provider);

    /// <inheritdoc />
    public bool HasConnectors(EngineData engine)
        => SignsIn(engine) && TakesAddress(engine.Provider);

    /// <inheritdoc />
    public void Apply(EngineData engine, EngineInfo info)
    {
        string name = info.Name.Trim();
        if (name.Length is 0 or > 40 || info.LimitPercent is <= 0 or > 100 || info.SharedPercent is <= 0 or > 100
            || info.MaxSessions is <= 0 or > 100 || info.LimitTokens <= 0 || info.SharedTokens <= 0 || info.LimitPeriodHours is < 0 or > 24 * 31)
        {
            throw new DevException("A text engine needs a name of up to 40 characters and limits above zero.");
        }

        if (info.SharedPercent > (info.LimitPercent ?? 100) || (info.LimitTokens is { } own && info.SharedTokens > own))
        {
            throw new DevException("The shared limit can be no higher than your own.");
        }

        if (info.ContextTokens is < 1_024 or > 10_000_000)
        {
            throw new DevException("A context is from 1,024 to 10,000,000 tokens, or left empty.");
        }

        string? address = Address(engine, info.Address);
        List<EngineConnector>? connectors = info.Connectors is { } given ? Connectors(engine, given) : null;
        engine.Name = name;
        engine.Address = address;
        engine.Connectors = connectors ?? engine.Connectors;
        engine.ContextTokens = engine.Provider == ProviderKind.Local ? info.ContextTokens : null;
        engine.Server = string.IsNullOrWhiteSpace(info.Server) ? null : info.Server.Trim();
        engine.IsOnePromptAtATime = info.IsOnePromptAtATime;
        engine.MaxSessions = info.MaxSessions;
        engine.LimitPercent = info.LimitPercent;
        engine.SharedPercent = info.SharedPercent;
        engine.LimitTokens = info.LimitTokens;
        engine.SharedTokens = info.SharedTokens;
        engine.LimitPeriodHours = info.LimitPeriodHours > 0 ? info.LimitPeriodHours : 24;
    }

    /// <inheritdoc />
    public string? SignInOf(IEnumerable<EngineData> siblings, string engineId, ProviderKind provider)
        => siblings.FirstOrDefault(item => item.Id == engineId && item.Provider == provider && SignsIn(item)) is { } other
            ? other.SignInId
            : throw new DevException("Choose a text engine of the same provider that logs in.");

    /// <inheritdoc />
    public void SignIn(EngineData engine, IReadOnlyList<EngineData> siblings, string? of, bool signedIn)
    {
        if (!SignsIn(engine))
        {
            engine.SignInId = null;
        }
        else if (of is { Length: > 0 })
        {
            engine.SignInId = of == engine.Id ? engine.SignInId : SignInOf(siblings, of, engine.Provider);
        }
        else if (!signedIn || (of is not null && (engine.SignInId is null || siblings.Any(other => other.Id != engine.Id && other.SignInId == engine.SignInId))))
        {
            engine.SignInId = Ids.New();
        }
    }

    // Live AI takes another address for these two alone, which are also those whose accounts have services linked to them.
    private bool TakesAddress(ProviderKind provider)
        => provider is ProviderKind.Claude or ProviderKind.Codex;

    private string? Address(EngineData engine, string? given)
    {
        string address = given?.Trim() ?? "";
        if (address.Length == 0)
        {
            return null;
        }

        if (!TakesAddress(engine.Provider))
        {
            throw new DevException("Only Claude and Codex can be reached at another address.");
        }

        // Anyone who sees the engine's settings would see a name or password in it.
        return address.Length <= longestText && Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) && uri.Scheme is "http" or "https"
            && uri is { Host.Length: > 0, UserInfo.Length: 0, Query.Length: 0, Fragment.Length: 0 }
                ? address
                : throw new DevException("The address needs to begin with http:// or https:// and has no user name, query or fragment.");
    }

    private List<EngineConnector> Connectors(EngineData engine, IReadOnlyList<EngineConnector> given)
    {
        if (given.Count > 0 && !HasConnectors(engine))
        {
            throw new DevException("Connectors take a Claude or Codex engine that logs in.");
        }

        return given.Count <= mostConnectors && given.All(connector => Named(connector.Id) && Named(connector.Name))
            ? [.. given.DistinctBy(connector => connector.Id)]
            : throw new DevException("Those connectors are not ones there are.");
    }

    private bool Named(string text)
        => text.Trim().Length > 0 && text.Length <= longestText && !text.Any(char.IsControl);
}
