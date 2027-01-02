namespace Markwardt.Portal.Dev;

/// <summary>
/// Numbers that say when something last changed, by topics such as a suite's settings or one change, so that an open
/// page loads again only when what it shows changed.
/// </summary>
internal interface IVersions
{
    /// <summary>The number of the last change of anything.</summary>
    long Current { get; }

    /// <summary>Gives topics the next number, and wakes who waits.</summary>
    /// <param name="topics">The topics, or null for every topic there is.</param>
    void Raise(IReadOnlyCollection<string>? topics = null);

    /// <summary>Waits until one of several groups of topics changed after a number, or a while.</summary>
    /// <param name="after">The number seen.</param>
    /// <param name="groups">The topics of each group.</param>
    /// <param name="wait">How long at most.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The number now, and the places of the groups that changed.</returns>
    Task<(long Version, IReadOnlyList<int> Changed)> Wait(long after, IReadOnlyList<IReadOnlyCollection<string>> groups, TimeSpan wait, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="time">The clock, so that numbers go on rising after a restart.</param>
internal sealed class Versions(TimeProvider time) : IVersions
{
    private readonly object gate = new();
    private readonly Dictionary<string, long> topics = [];
    private TaskCompletionSource raised = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private long current = time.GetUtcNow().ToUnixTimeMilliseconds();

    // What changed before the start, or with everything, is not known by topic.
    private long all = time.GetUtcNow().ToUnixTimeMilliseconds();

    /// <inheritdoc />
    public long Current
    {
        get
        {
            lock (gate)
            {
                return current;
            }
        }
    }

    /// <inheritdoc />
    public void Raise(IReadOnlyCollection<string>? topics = null)
    {
        TaskCompletionSource previous;
        lock (gate)
        {
            current++;
            if (topics is null)
            {
                all = current;
                this.topics.Clear();
            }
            else
            {
                foreach (string topic in topics)
                {
                    this.topics[topic] = current;
                }
            }

            previous = raised;
            raised = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        previous.SetResult();
    }

    /// <inheritdoc />
    public async Task<(long Version, IReadOnlyList<int> Changed)> Wait(long after, IReadOnlyList<IReadOnlyCollection<string>> groups, TimeSpan wait, CancellationToken cancellation = default)
    {
        Task over = Task.Delay(wait, cancellation);
        while (true)
        {
            Task next;
            lock (gate)
            {
                next = raised.Task;
                List<int> changed = [.. Enumerable.Range(0, groups.Count).Where(index => all > after || groups[index].Any(topic => topics.GetValueOrDefault(topic) > after))];
                if (changed.Count > 0 || over.IsCompleted)
                {
                    cancellation.ThrowIfCancellationRequested();
                    return (current, changed);
                }
            }

            await Task.WhenAny(next, over);
        }
    }
}
