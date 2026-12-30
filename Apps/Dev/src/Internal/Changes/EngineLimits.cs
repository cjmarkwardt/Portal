namespace Markwardt.Portal.Dev;

/// <summary>Usage of engines against their limits: their owner's, and the shared one for work for others.</summary>
internal interface IEngineLimits
{
    /// <summary>Notes what work used.</summary>
    /// <param name="engine">The engine.</param>
    /// <param name="tokens">Tokens used.</param>
    /// <param name="windows">The provider's windows, when reported.</param>
    void Record(EngineData engine, long tokens, IReadOnlyList<UsageWindow> windows);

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

    /// <summary>Whether work must wait.</summary>
    /// <param name="engine">The engine.</param>
    /// <param name="isOwn">Whether it is work of the engine's owner.</param>
    /// <returns>Whether the limit is reached.</returns>
    bool IsOver(EngineData engine, bool isOwn);

    /// <summary>Whether an image engine makes no more images just now.</summary>
    /// <param name="engine">The image engine.</param>
    /// <param name="isOwn">Whether it is work of the engine's owner.</param>
    /// <returns>Whether the limit is reached.</returns>
    bool IsOver(ImageEngineData engine, bool isOwn);

    /// <summary>When there may be room again.</summary>
    /// <param name="engine">The engine.</param>
    /// <param name="isOwn">Whether it is work of the engine's owner.</param>
    /// <returns>The time, or null when there is room or it is unknown.</returns>
    DateTimeOffset? RoomAt(EngineData engine, bool isOwn);
}

/// <inheritdoc />
/// <param name="time">The clock.</param>
internal sealed class EngineLimits(TimeProvider time) : IEngineLimits
{
    /// <inheritdoc />
    public void Record(EngineData engine, long tokens, IReadOnlyList<UsageWindow> windows)
    {
        Add(engine.Uses, Period(engine.LimitPeriodHours), tokens);
        if (windows.Count > 0)
        {
            engine.Windows = [.. windows];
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
    public bool IsOver(EngineData engine, bool isOwn)
        => engine.BlockedUntil > time.GetUtcNow()
            || (TokenLimit(engine, isOwn) is > 0 and long tokens && Recent(engine.Uses, Period(engine.LimitPeriodHours)).Sum(use => use.Tokens) >= tokens)
            || (Percent(engine, isOwn) is > 0 and double percent && Current(engine).Any(window => window.Percent >= percent));

    /// <inheritdoc />
    public bool IsOver(ImageEngineData engine, bool isOwn)
        => ImageLimit(engine, isOwn) is { } limit && Made(engine) >= limit;

    /// <inheritdoc />
    public DateTimeOffset? RoomAt(EngineData engine, bool isOwn)
    {
        if (!IsOver(engine, isOwn))
        {
            return null;
        }

        List<DateTimeOffset> times = [];
        if (engine.BlockedUntil > time.GetUtcNow())
        {
            times.Add(engine.BlockedUntil.Value);
        }

        if (Percent(engine, isOwn) is > 0 and double percent)
        {
            times.AddRange(Current(engine).Where(window => window.Percent >= percent && window.Resets is not null).Select(window => window.Resets!.Value));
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
}
