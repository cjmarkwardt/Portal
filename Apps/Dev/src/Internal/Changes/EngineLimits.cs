namespace Markwardt.Portal.Dev;

/// <summary>Usage of engines against their limits.</summary>
internal interface IEngineLimits
{
    /// <summary>Notes what work used.</summary>
    /// <param name="engine">The engine.</param>
    /// <param name="tokens">Tokens used.</param>
    /// <param name="windows">The provider's windows, when reported.</param>
    void Record(EngineData engine, long tokens, IReadOnlyList<UsageWindow> windows);

    /// <summary>The usage to show.</summary>
    /// <param name="engine">The engine.</param>
    /// <returns>The windows.</returns>
    IReadOnlyList<UsageWindow> Windows(EngineData engine);

    /// <summary>The largest share used.</summary>
    /// <param name="engine">The engine.</param>
    /// <returns>A percentage.</returns>
    double Share(EngineData engine);

    /// <summary>Whether work must wait.</summary>
    /// <param name="engine">The engine.</param>
    /// <returns>Whether the limit is reached.</returns>
    bool IsOver(EngineData engine);

    /// <summary>When there may be room again.</summary>
    /// <param name="engine">The engine.</param>
    /// <returns>The time, or null when there is room or it is unknown.</returns>
    DateTimeOffset? RoomAt(EngineData engine);
}

/// <inheritdoc />
/// <param name="time">The clock.</param>
internal sealed class EngineLimits(TimeProvider time) : IEngineLimits
{
    /// <inheritdoc />
    public void Record(EngineData engine, long tokens, IReadOnlyList<UsageWindow> windows)
    {
        DateTimeOffset now = time.GetUtcNow();
        engine.Uses.RemoveAll(use => use.Time <= now - Period(engine));
        if (tokens > 0)
        {
            engine.Uses.Add(new() { Time = now, Tokens = tokens });
        }

        if (windows.Count > 0)
        {
            engine.Windows = [.. windows];
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<UsageWindow> Windows(EngineData engine)
    {
        List<UsageWindow> windows = [.. Current(engine)];
        if (engine.LimitTokens is > 0 and long limit)
        {
            IReadOnlyList<TokenUse> recent = Recent(engine);
            windows.Add(new()
            {
                Name = $"Tokens per {engine.LimitPeriodHours} hours",
                Percent = Math.Round(100d * recent.Sum(use => use.Tokens) / limit, 1),
                Resets = recent.Count > 0 ? recent[0].Time + Period(engine) : null,
                Length = Period(engine),
            });
        }

        return windows;
    }

    /// <inheritdoc />
    public double Share(EngineData engine)
        => Windows(engine).Select(window => window.Percent).DefaultIfEmpty(0).Max();

    /// <inheritdoc />
    public bool IsOver(EngineData engine)
        => engine.BlockedUntil > time.GetUtcNow()
            || (engine.LimitTokens is > 0 and long tokens && Recent(engine).Sum(use => use.Tokens) >= tokens)
            || (engine.LimitPercent is > 0 and double percent && Current(engine).Any(window => window.Percent >= percent));

    /// <inheritdoc />
    public DateTimeOffset? RoomAt(EngineData engine)
    {
        if (!IsOver(engine))
        {
            return null;
        }

        List<DateTimeOffset> times = [];
        if (engine.BlockedUntil > time.GetUtcNow())
        {
            times.Add(engine.BlockedUntil.Value);
        }

        if (engine.LimitPercent is > 0 and double percent)
        {
            times.AddRange(Current(engine).Where(window => window.Percent >= percent && window.Resets is not null).Select(window => window.Resets!.Value));
        }

        if (engine.LimitTokens is > 0 and long limit)
        {
            long used = Recent(engine).Sum(use => use.Tokens);
            foreach (TokenUse use in Recent(engine))
            {
                if (used < limit)
                {
                    break;
                }

                used -= use.Tokens;
                if (used < limit)
                {
                    times.Add(use.Time + Period(engine));
                }
            }
        }

        return times.Count > 0 ? times.Max() : null;
    }

    private TimeSpan Period(EngineData engine)
        => TimeSpan.FromHours(Math.Max(1, engine.LimitPeriodHours));

    private IReadOnlyList<TokenUse> Recent(EngineData engine)
        => [.. engine.Uses.Where(use => use.Time > time.GetUtcNow() - Period(engine)).OrderBy(use => use.Time)];

    private IEnumerable<UsageWindow> Current(EngineData engine)
        => engine.Windows.Where(window => window.Resets is null || window.Resets > time.GetUtcNow());
}
