namespace Markwardt.Portal.Dev;

/// <summary>Usage of engines against their limits: their owner's, and the shared one for work for others.</summary>
internal interface IEngineLimits
{
    /// <summary>Notes what work used.</summary>
    /// <param name="engine">The engine.</param>
    /// <param name="tokens">Tokens used.</param>
    /// <param name="windows">The provider's windows, when reported.</param>
    /// <param name="isWhole">Whether these are all the windows there are, rather than the ones work hears of.</param>
    void Record(EngineData engine, long tokens, IReadOnlyList<UsageWindow> windows, bool isWhole = false);

    /// <summary>Notes the model that ran for a general choice, whose limits then hold for it.</summary>
    /// <param name="engine">The engine.</param>
    /// <param name="model">What the work names, or null for the provider's own choice.</param>
    /// <param name="ran">The model that ran, or null when that is not known.</param>
    void Came(EngineData engine, string? model, string? ran);

    /// <summary>Notes images made.</summary>
    /// <param name="engine">The image engine.</param>
    /// <param name="images">How many.</param>
    void Record(ImageEngineData engine, int images);

    /// <summary>The usage as the engine's owner sets limits by it: the provider's own figures.</summary>
    /// <param name="engine">The engine.</param>
    /// <returns>The windows.</returns>
    IReadOnlyList<UsageWindow> Windows(EngineData engine);

    /// <summary>The usage as shown to someone: how much of what the limit that holds for them allows is used.</summary>
    /// <param name="engine">The engine.</param>
    /// <param name="isOwn">Whether it is for the engine's owner.</param>
    /// <returns>The windows.</returns>
    IReadOnlyList<UsageWindow> View(EngineData engine, bool isOwn);

    /// <summary>What an image engine with a limit has used of it.</summary>
    /// <param name="engine">The image engine.</param>
    /// <param name="isOwn">Whether it is for the engine's owner.</param>
    /// <returns>The window, or null without a limit.</returns>
    UsageWindow? View(ImageEngineData engine, bool isOwn);

    /// <summary>The images made in the period.</summary>
    /// <param name="engine">The image engine.</param>
    /// <returns>How many.</returns>
    int Made(ImageEngineData engine);

    /// <summary>Whether a window limits work with a model: one on all use does, a secondary one only for its own.</summary>
    /// <param name="engine">The engine.</param>
    /// <param name="window">The window.</param>
    /// <param name="model">The model the work names, or null for the provider's own choice.</param>
    /// <returns>Whether it does.</returns>
    bool Covers(EngineData engine, UsageWindow window, string? model);

    /// <summary>Notes that the provider refused work at a limit, for its model alone where only that one's is full.</summary>
    /// <param name="engine">The engine.</param>
    /// <param name="model">The model of the work.</param>
    /// <param name="resets">When the provider said there is room again.</param>
    void Refused(EngineData engine, string? model, DateTimeOffset? resets);

    /// <summary>Whether work must wait.</summary>
    /// <param name="engine">The engine.</param>
    /// <param name="isOwn">Whether it is work of the engine's owner.</param>
    /// <param name="model">The model of the work, or null for the provider's own choice.</param>
    /// <returns>Whether a limit is reached.</returns>
    bool IsOver(EngineData engine, bool isOwn, string? model = null);

    /// <summary>The secondary limit that alone makes work with a model wait.</summary>
    /// <param name="engine">The engine.</param>
    /// <param name="isOwn">Whether it is work of the engine's owner.</param>
    /// <param name="model">The model of the work.</param>
    /// <returns>Its scope, or null when the work need not wait or a primary limit holds it too.</returns>
    string? Holding(EngineData engine, bool isOwn, string? model);

    /// <summary>Whether an image engine makes no more images just now.</summary>
    /// <param name="engine">The image engine.</param>
    /// <param name="isOwn">Whether it is work of the engine's owner.</param>
    /// <returns>Whether the limit is reached.</returns>
    bool IsOver(ImageEngineData engine, bool isOwn);

    /// <summary>When there may be room again.</summary>
    /// <param name="engine">The engine.</param>
    /// <param name="isOwn">Whether it is work of the engine's owner.</param>
    /// <param name="model">The model of the work, or null for the provider's own choice.</param>
    /// <returns>The time, or null when there is room or it is unknown.</returns>
    DateTimeOffset? RoomAt(EngineData engine, bool isOwn, string? model = null);
}

/// <inheritdoc />
/// <param name="time">The clock.</param>
internal sealed class EngineLimits(TimeProvider time) : IEngineLimits
{
    /// <inheritdoc />
    public void Record(EngineData engine, long tokens, IReadOnlyList<UsageWindow> windows, bool isWhole = false)
    {
        Add(engine.Uses, Period(engine.LimitPeriodHours), tokens);
        if (windows.Count == 0)
        {
            return;
        }

        if (isWhole)
        {
            engine.Windows = [.. windows];
            return;
        }

        foreach (UsageWindow window in windows)
        {
            int at = engine.Windows.FindIndex(kept => kept.Name == window.Name);
            if (at < 0)
            {
                engine.Windows.Add(window);
            }
            else
            {
                engine.Windows[at] = window with { Resets = window.Resets ?? engine.Windows[at].Resets };
            }
        }
    }

    /// <inheritdoc />
    public void Came(EngineData engine, string? model, string? ran)
    {
        string choice = model ?? GeneralChoice.DefaultModel;
        if (GeneralChoice.Models.Contains(choice) && ran is { Length: > 0 and <= 200 } && !ran.IsGeneral)
        {
            engine.General[choice] = ran;
        }
    }

    /// <inheritdoc />
    public void Record(ImageEngineData engine, int images)
        => Add(engine.Uses, Period(engine.LimitPeriodHours), images);

    /// <inheritdoc />
    public IReadOnlyList<UsageWindow> Windows(EngineData engine)
    {
        List<UsageWindow> windows = [.. Current(engine)];
        if (engine.LimitTokens is > 0 and long limit)
        {
            windows.Add(Tokens(engine, limit));
        }

        return windows;
    }

    /// <inheritdoc />
    public IReadOnlyList<UsageWindow> View(EngineData engine, bool isOwn)
    {
        double? percent = Percent(engine, isOwn);
        List<UsageWindow> windows = [.. Current(engine).Select(window => window with { Percent = Math.Floor(Math.Min(100, percent is > 0 and double limit ? window.Percent / limit * 100 : window.Percent)) })];
        if (TokenLimit(engine, isOwn) is > 0 and long tokens)
        {
            UsageWindow window = Tokens(engine, tokens);
            windows.Add(window with { Percent = Math.Floor(Math.Min(100, window.Percent)) });
        }

        return windows;
    }

    /// <inheritdoc />
    public UsageWindow? View(ImageEngineData engine, bool isOwn)
    {
        if (ImageLimit(engine, isOwn) is not (> 0 and int limit))
        {
            return null;
        }

        TimeSpan period = Period(engine.LimitPeriodHours);
        IReadOnlyList<TokenUse> recent = Recent(engine.Uses, period);
        return new()
        {
            Name = "Images",
            Percent = Math.Floor(Math.Min(100, 100d * recent.Sum(use => use.Tokens) / limit)),
            Resets = recent.Count > 0 ? recent[0].Time + period : null,
            Length = period,
        };
    }

    /// <inheritdoc />
    public int Made(ImageEngineData engine)
        => (int)Recent(engine.Uses, Period(engine.LimitPeriodHours)).Sum(use => use.Tokens);

    /// <inheritdoc />
    public bool Covers(EngineData engine, UsageWindow window, string? model)
        => window.Scope is null || Names(engine, window.Scope, model);

    /// <inheritdoc />
    public void Refused(EngineData engine, string? model, DateTimeOffset? resets)
    {
        DateTimeOffset now = time.GetUtcNow();
        DateTimeOffset until = resets > now ? resets.Value : now.AddHours(1);
        engine.BlockedModels.RemoveAll(block => block.Until <= now);

        List<UsageWindow> full = [.. Current(engine).Where(window => window.Percent >= 100 && Covers(engine, window, model))];
        if (full.Count == 0 || full.Any(window => window.Scope is null))
        {
            engine.BlockedUntil = full.Where(window => window.Scope is null).Max(window => window.Resets) ?? until;
            return;
        }

        foreach (UsageWindow window in full)
        {
            engine.BlockedModels.RemoveAll(block => block.Scope == window.Scope);
            engine.BlockedModels.Add(new() { Scope = window.Scope!, Until = window.Resets ?? until });
        }
    }

    /// <inheritdoc />
    public bool IsOver(EngineData engine, bool isOwn, string? model = null)
        => engine.BlockedUntil > time.GetUtcNow()
            || Blocks(engine, model).Any()
            || (TokenLimit(engine, isOwn) is > 0 and long tokens && Recent(engine.Uses, Period(engine.LimitPeriodHours)).Sum(use => use.Tokens) >= tokens)
            || (Percent(engine, isOwn) is > 0 and double percent && Current(engine).Any(window => window.Percent >= percent && Covers(engine, window, model)));

    /// <inheritdoc />
    public string? Holding(EngineData engine, bool isOwn, string? model)
        => !IsOver(engine, isOwn, model) || IsOver(engine, isOwn) ? null
            : Blocks(engine, model).FirstOrDefault()?.Scope
                ?? Current(engine).FirstOrDefault(window => window.Scope is not null && window.Percent >= Percent(engine, isOwn) && Covers(engine, window, model))?.Scope;

    /// <inheritdoc />
    public bool IsOver(ImageEngineData engine, bool isOwn)
        => ImageLimit(engine, isOwn) is { } limit && Made(engine) >= limit;

    /// <inheritdoc />
    public DateTimeOffset? RoomAt(EngineData engine, bool isOwn, string? model = null)
    {
        if (!IsOver(engine, isOwn, model))
        {
            return null;
        }

        List<DateTimeOffset> times = [];
        if (engine.BlockedUntil > time.GetUtcNow())
        {
            times.Add(engine.BlockedUntil.Value);
        }

        times.AddRange(Blocks(engine, model).Select(block => block.Until));

        if (Percent(engine, isOwn) is > 0 and double percent)
        {
            times.AddRange(Current(engine).Where(window => window.Percent >= percent && window.Resets is not null && Covers(engine, window, model)).Select(window => window.Resets!.Value));
        }

        if (TokenLimit(engine, isOwn) is > 0 and long limit)
        {
            TimeSpan period = Period(engine.LimitPeriodHours);
            IReadOnlyList<TokenUse> recent = Recent(engine.Uses, period);
            long used = recent.Sum(use => use.Tokens);
            foreach (TokenUse use in recent)
            {
                if (used < limit)
                {
                    break;
                }

                used -= use.Tokens;
                if (used < limit)
                {
                    times.Add(use.Time + period);
                }
            }
        }

        return times.Count > 0 ? times.Max() : null;
    }

    private double? Percent(EngineData engine, bool isOwn)
        => isOwn ? engine.LimitPercent : engine.SharedPercent ?? engine.LimitPercent;

    private long? TokenLimit(EngineData engine, bool isOwn)
        => isOwn ? engine.LimitTokens : engine.SharedTokens ?? engine.LimitTokens;

    private int? ImageLimit(ImageEngineData engine, bool isOwn)
        => isOwn ? engine.LimitImages : engine.SharedImages ?? engine.LimitImages;

    private UsageWindow Tokens(EngineData engine, long limit)
    {
        TimeSpan period = Period(engine.LimitPeriodHours);
        IReadOnlyList<TokenUse> recent = Recent(engine.Uses, period);
        return new()
        {
            Name = $"Tokens per {engine.LimitPeriodHours} hours",
            Percent = Math.Round(100d * recent.Sum(use => use.Tokens) / limit, 1),
            Resets = recent.Count > 0 ? recent[0].Time + period : null,
            Length = period,
        };
    }

    private void Add(List<TokenUse> uses, TimeSpan period, long amount)
    {
        DateTimeOffset now = time.GetUtcNow();
        uses.RemoveAll(use => use.Time <= now - period);
        if (amount > 0)
        {
            uses.Add(new() { Time = now, Tokens = amount });
        }
    }

    private TimeSpan Period(int hours)
        => TimeSpan.FromHours(Math.Max(1, hours));

    private IReadOnlyList<TokenUse> Recent(List<TokenUse> uses, TimeSpan period)
        => [.. uses.Where(use => use.Time > time.GetUtcNow() - period).OrderBy(use => use.Time)];

    private IEnumerable<UsageWindow> Current(EngineData engine)
        => engine.Windows.Where(window => window.Resets is null || window.Resets > time.GetUtcNow());

    private IEnumerable<ModelBlock> Blocks(EngineData engine, string? model)
        => engine.BlockedModels.Where(block => block.Until > time.GetUtcNow() && Names(engine, block.Scope, model));

    // A provider names a limit's model its own way (Fable, GPT-5.3-Codex-Spark), an agent by family and perhaps version.
    // The newest version of a family is listed without its number too, ahead of the numbered ones. A general choice is the
    // model it comes to, and so is none at all.
    private bool Names(EngineData engine, string scope, string? model)
    {
        if (model is null || model.IsGeneral)
        {
            model = engine.General.GetValueOrDefault(model ?? GeneralChoice.DefaultModel);
        }

        if (model is null)
        {
            return false;
        }

        ModelOption named = new() { Name = model };
        string family = named.Family;
        string? version = named.Version ?? engine.Offered.FirstOrDefault(option => option.Family == family && option.Version is not null)?.Version;
        string wanted = Plain(scope);
        return wanted == Plain(model) || wanted == Plain(family)
            || (version is not null && (wanted == Plain(family + version) || wanted.EndsWith(Plain(version + family), StringComparison.Ordinal)));
    }

    // Letters and digits alone, without a note such as [1m] that follows some names.
    private string Plain(string name)
        => new([.. name.TakeWhile(letter => letter != '[').Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant)]);
}
