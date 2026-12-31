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

    /// <summary>Checks and takes over the name, address and limits of an engine.</summary>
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
    /// <inheritdoc />
    public bool IsListed(ProviderKind provider)
        => provider is ProviderKind.Claude or ProviderKind.Codex;

    /// <inheritdoc />
    public bool SignsIn(EngineData engine)
        => !engine.HasKey && IsListed(engine.Provider);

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

        engine.Name = name;
        engine.Server = string.IsNullOrWhiteSpace(info.Server) ? null : info.Server.Trim();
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
            : throw new DevException("Choose a text engine of the same provider that signs in.");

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
}
