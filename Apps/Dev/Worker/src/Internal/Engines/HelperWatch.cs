namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Follows the helpers of a session: tells what each used of the engine it runs on, and leaves out those of an engine that
/// is at its limit or cannot be used. It closes the session, since helpers still tell what they used while it ends.
/// </summary>
internal interface IHelperWatch : IAsyncDisposable
{
    /// <summary>Gets what the helpers on the model of the work itself used and last reported.</summary>
    (long Tokens, IReadOnlyList<UsageWindow> Windows) Own { get; }

    /// <summary>Gets what the other helpers used, each told apart by its name.</summary>
    IReadOnlyList<HelperUse> Uses { get; }
}

/// <inheritdoc />
internal sealed class HelperWatch : IHelperWatch
{
    private readonly IPromptSession session;

    private readonly IReadOnlyList<HelperSpec> helpers;

    private readonly Func<EngineSpec, CancellationToken, Task<IReadOnlyList<UsageWindow>?>> reread;

    private readonly IEngineSink? sink;

    private readonly Task following;

    private readonly Lock gate = new();

    private readonly HashSet<string> dropped = [];

    private readonly List<HelperUse> uses = [];

    private (long Tokens, IReadOnlyList<UsageWindow> Windows) own = (0, []);

    private bool isClosing;

    /// <summary>Begins following.</summary>
    /// <param name="session">The session, which it closes.</param>
    /// <param name="helpers">The helpers the session has.</param>
    /// <param name="reread">Reads every limit of an engine's subscription anew, where it has any.</param>
    /// <param name="sink">Is told of each use as it comes, or null for what only counts it.</param>
    public HelperWatch(IPromptSession session, IReadOnlyList<HelperSpec> helpers, Func<EngineSpec, CancellationToken, Task<IReadOnlyList<UsageWindow>?>> reread, IEngineSink? sink = null)
    {
        this.session = session;
        this.helpers = helpers;
        this.reread = reread;
        this.sink = sink;

        // Unlike with a watcher, all of it has been read once the reading ends, which it does with the session.
        following = Follow(session.Events());
    }

    /// <inheritdoc />
    public (long Tokens, IReadOnlyList<UsageWindow> Windows) Own
    {
        get
        {
            lock (gate)
            {
                return own;
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<HelperUse> Uses
    {
        get
        {
            lock (gate)
            {
                return [.. uses];
            }
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        // The session is kept with its settings, and the keys of other engines have no place in it once it ends.
        lock (gate)
        {
            if (helpers.Count > 0 && !isClosing)
            {
                session.Configuration.Helpers = [];
            }

            isClosing = true;
        }

        await session.DisposeAsync();
        await following;
    }

    private async Task Follow(IAsyncEnumerable<PromptEvent> events)
    {
        await foreach (PromptHelperEvent told in events.OfType<PromptHelperEvent>())
        {
            (long tokens, IReadOnlyList<UsageWindow> windows) = told.Happened switch
            {
                PromptUsageEvent used => (used.Usage.InputTokens + used.Usage.OutputTokens, (IReadOnlyList<UsageWindow>)[]),
                PromptWindowsEvent reported => (0, LiveAiEngine.Windows(reported.Windows)),
                _ => (0, []),
            };
            if (told.Helper is null)
            {
                Count(tokens, windows);
            }
            else if (helpers.FirstOrDefault(helper => helper.Name == told.Helper) is { } helper)
            {
                await Tell(helper, tokens, windows, (told.Happened as PromptFailureEvent)?.Failure);
            }
        }
    }

    private void Count(long tokens, IReadOnlyList<UsageWindow> windows)
    {
        lock (gate)
        {
            own = (own.Tokens + tokens, windows.Count > 0 ? windows : own.Windows);
        }

        sink?.Usage(tokens, windows);
    }

    // What is told late finds a session that is closed, which takes no settings any more.
    private void LeaveOut()
    {
        lock (gate)
        {
            if (!isClosing)
            {
                session.Configuration.Helpers = [.. session.Configuration.Helpers.Where(held => helpers.All(other => other.Name != held.Name || !dropped.Contains(other.Engine.EngineId)))];
            }
        }
    }

    private async Task Tell(HelperSpec helper, long tokens, IReadOnlyList<UsageWindow> windows, PromptFailure? failure)
    {
        HelperUse use = new() { Name = helper.Name, Tokens = tokens, Windows = windows };
        if (failure is { IsLimit: true } or { IsUnavailable: true })
        {
            if (!dropped.Add(helper.Engine.EngineId))
            {
                return;
            }

            // Live AI goes by this from the next prompt on; one under way keeps offering them, where they fail again.
            LeaveOut();
            IReadOnlyList<UsageWindow> fresh = failure.IsLimit ? await reread(helper.Engine, CancellationToken.None) ?? [] : [];
            use = use with
            {
                Windows = fresh,
                IsLimit = failure.IsLimit,
                ResetsAt = failure.IsLimit ? failure.ResetsAt ?? fresh.FirstOrDefault(window => window.Percent >= 100)?.Resets : null,
                IsUnavailable = failure.IsUnavailable,
            };
        }

        if (use is { Tokens: 0, Windows.Count: 0, IsLimit: false, IsUnavailable: false })
        {
            return;
        }

        lock (gate)
        {
            uses.Add(use);
        }

        sink?.Helped(use);
    }
}
