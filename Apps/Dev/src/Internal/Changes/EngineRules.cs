namespace Markwardt.Portal.Dev;

/// <summary>
/// What an engine is held to wherever it runs.
/// </summary>
internal interface IEngineRules
{
    /// <summary>Whether a provider says which models it has; those of a local model server are written by hand.</summary>
    /// <param name="provider">The provider.</param>
    /// <returns>Whether it does.</returns>
    bool IsListed(ProviderKind provider);

    /// <summary>Whether an engine uses a subscription, which is signed in and can say what is used of it.</summary>
    /// <param name="engine">The engine.</param>
    /// <returns>Whether it does.</returns>
    bool SignsIn(EngineData engine);

    /// <summary>Whether what is to be saved names a model or effort that is not saved yet, so that the provider is to be asked.</summary>
    /// <param name="saved">The engine as it is, or null for a new one.</param>
    /// <param name="info">The engine as it is to be.</param>
    /// <returns>Whether it does.</returns>
    bool AsksProvider(EngineData? saved, EngineInfo info);

    /// <summary>Checks and takes over everything of an engine that does not depend on where it runs.</summary>
    /// <param name="engine">The engine.</param>
    /// <param name="saved">The engine as it was, whose models are kept without asking, or null.</param>
    /// <param name="info">The engine as it is to be.</param>
    /// <param name="offered">What the provider offers, where it was asked.</param>
    /// <exception cref="DevException">Something of it is not allowed.</exception>
    void Apply(EngineData engine, EngineData? saved, EngineInfo info, ModelList offered);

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
        => engine.ApiKey is null && !engine.HasKey && !engine.NeedsKey && IsListed(engine.Provider);

    /// <inheritdoc />
    public bool AsksProvider(EngineData? saved, EngineInfo info)
        => IsListed(saved?.Provider ?? info.Provider) && info.Models.Any(model => Saved(saved, model) is null);

    /// <inheritdoc />
    public void Apply(EngineData engine, EngineData? saved, EngineInfo info, ModelList offered)
    {
        string name = info.Name.Trim();
        if (name.Length is 0 or > 40 || info.LimitPercent is <= 0 or > 100 || info.LimitTokens <= 0 || info.LimitPeriodHours is < 0 or > 24 * 31
            || info.Models.Any(model => string.IsNullOrWhiteSpace(model.Name)) || info.Models.DistinctBy(model => model.Name).Count() < info.Models.Count)
        {
            throw new DevException("An engine needs a name of up to 40 characters, models named once each, and limits above zero.");
        }

        IReadOnlyList<ModelOption> models = IsListed(engine.Provider)
            ? [.. info.Models.Select(model => Saved(saved, model) ?? Offered(engine.Provider, model, offered))]
            : info.Models;
        ModelOption? preferred = info.DefaultModel is null ? models.FirstOrDefault() : models.FirstOrDefault(model => model.Name == info.DefaultModel);
        if (info.DefaultModel is not null && preferred is null)
        {
            throw new DevException("The default model has to be one of the engine's.");
        }

        if (info.DefaultEffort is not null && preferred?.Efforts.Contains(info.DefaultEffort) != true)
        {
            throw new DevException("The default effort has to be one the default model allows.");
        }

        engine.Name = name;
        engine.DefaultModel = info.DefaultModel;
        engine.DefaultEffort = info.DefaultEffort;
        engine.Server = string.IsNullOrWhiteSpace(info.Server) ? null : info.Server.Trim();
        engine.Models = [.. models];
        engine.LimitPercent = info.LimitPercent;
        engine.LimitTokens = info.LimitTokens;
        engine.LimitPeriodHours = info.LimitPeriodHours > 0 ? info.LimitPeriodHours : 24;
    }

    /// <inheritdoc />
    public string? SignInOf(IEnumerable<EngineData> siblings, string engineId, ProviderKind provider)
        => siblings.FirstOrDefault(item => item.Id == engineId && item.Provider == provider && SignsIn(item)) is { } other
            ? other.SignInId
            : throw new DevException("Choose an engine of the same provider that signs in.");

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

    // What was saved stays as it is, even when the provider no longer offers it.
    private ModelOption? Saved(EngineData? engine, ModelOption model)
        => engine?.Models.FirstOrDefault(item => item.Name == model.Name && item.Efforts.Count == model.Efforts.Count && !item.Efforts.Except(model.Efforts).Any());

    private ModelOption Offered(ProviderKind provider, ModelOption model, ModelList offered)
    {
        ModelOption found = offered.Models.FirstOrDefault(item => item.Name == model.Name)
            ?? throw new DevException(offered.Models.Count == 0 ? offered.Problem ?? $"The models of {provider} could not be read." : $"{provider} does not offer the model {model.Name.Capitalized}.");
        if (model.Efforts.Except(found.Efforts).FirstOrDefault() is { } effort)
        {
            throw new DevException($"The model {model.Name.Capitalized} does not offer the effort {effort.Capitalized}.");
        }

        return model.Efforts.Count == 0 ? found : found with { Efforts = [.. found.Efforts.Where(model.Efforts.Contains)] };
    }
}
