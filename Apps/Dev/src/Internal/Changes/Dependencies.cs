namespace Markwardt.Portal.Dev;

/// <summary>What changes wait on; only within <see cref="IStore.Run{T}" />.</summary>
internal interface IDependencies
{
    /// <summary>Gets what a change still waits for: the dependencies not merged, or merged but not in its files.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    /// <returns>Each dependency with the change depended on, none once the change is over.</returns>
    IReadOnlyList<(DependencyData Dependency, ChangeData On)> Unmet(SuiteState suite, ChangeData change);

    /// <summary>Whether no work is done on a change for now.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    /// <returns>Whether a strict dependency is unmet.</returns>
    bool IsHeld(SuiteState suite, ChangeData change);

    /// <summary>Gets what a change is called where another waits on it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="on">The change depended on.</param>
    /// <param name="from">The change that waits.</param>
    /// <returns>Its number, with its product where that differs.</returns>
    string Name(SuiteState suite, ChangeData on, ChangeData from);

    /// <summary>Refuses a change the other cannot depend on, for one not yet made.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="productId">The product of the change to be.</param>
    /// <param name="lineId">Its line, if chosen.</param>
    /// <param name="on">The change to depend on.</param>
    void Check(SuiteState suite, string productId, string? lineId, ChangeData on);

    /// <summary>Refuses a dependency a change cannot have.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    /// <param name="on">The change to depend on.</param>
    void Check(SuiteState suite, ChangeData change, ChangeData on);

    /// <summary>Refuses a line that would part a change from those it depends on, or that depend on it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    /// <param name="lineId">The line it is to have.</param>
    void CheckLine(SuiteState suite, ChangeData change, string? lineId);

    /// <summary>Gets the changes that depend directly on one.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="changeId">The change depended on.</param>
    /// <returns>Them, in the order they were made.</returns>
    IReadOnlyList<ChangeData> Dependents(SuiteState suite, string changeId);

    /// <summary>Records that a change landed on its line, so that no other counts as having it before it is updated.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="merged">The change that was merged.</param>
    void Landed(SuiteState suite, ChangeData merged);
}

/// <inheritdoc />
internal sealed class Dependencies : IDependencies
{
    /// <inheritdoc />
    public IReadOnlyList<(DependencyData Dependency, ChangeData On)> Unmet(SuiteState suite, ChangeData change)
    {
        if (change.State is ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled)
        {
            return [];
        }

        List<(DependencyData, ChangeData)> unmet = [];
        foreach (DependencyData dependency in change.Dependencies)
        {
            if (suite.Changes.Find(dependency.ChangeId) is { } on && (!IsMerged(on) || change.Missing.Contains(on.Id)))
            {
                unmet.Add((dependency, on));
            }
        }

        return unmet;
    }

    /// <inheritdoc />
    public bool IsHeld(SuiteState suite, ChangeData change)
        => Unmet(suite, change).Any(item => item.Dependency.Strict);

    /// <inheritdoc />
    public string Name(SuiteState suite, ChangeData on, ChangeData from)
        => on.ProductId == from.ProductId ? $"#{on.Number}" : $"{suite.Products.Find(on.ProductId)?.Name} #{on.Number}";

    /// <inheritdoc />
    public void Check(SuiteState suite, string productId, string? lineId, ChangeData on)
    {
        if (on.State == ChangeState.Cancelled)
        {
            throw new DevException("A cancelled change is never merged, so nothing can depend on it.");
        }

        if (on.ProductId == productId && Parted(on.LineId, lineId))
        {
            throw new DevException("A change depends only on changes of its own line within a product.");
        }
    }

    /// <inheritdoc />
    public void Check(SuiteState suite, ChangeData change, ChangeData on)
    {
        if (change.Id == on.Id)
        {
            throw new DevException("A change cannot depend on itself.");
        }

        if (change.State is ChangeState.Merging or ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled)
        {
            throw new DevException("It can no longer depend on other changes.");
        }

        Check(suite, change.ProductId, change.LineId, on);
        if (Reaches(suite, on, change.Id))
        {
            throw new DevException("Those changes would wait on each other.");
        }
    }

    /// <inheritdoc />
    public void CheckLine(SuiteState suite, ChangeData change, string? lineId)
    {
        IEnumerable<ChangeData> linked = change.Dependencies.Select(dependency => suite.Changes.Find(dependency.ChangeId)).OfType<ChangeData>().Concat(Dependents(suite, change.Id));
        if (linked.FirstOrDefault(other => other.State != ChangeState.Cancelled && other.ProductId == change.ProductId && Parted(other.LineId, lineId)) is { } apart)
        {
            throw new DevException($"It is linked by a dependency to #{apart.Number}, which is on another line.");
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<ChangeData> Dependents(SuiteState suite, string changeId)
        => [.. suite.Changes.Where(change => change.Dependencies.Any(dependency => dependency.ChangeId == changeId)).OrderBy(change => change.Created)];

    /// <inheritdoc />
    public void Landed(SuiteState suite, ChangeData merged)
    {
        foreach (ChangeData change in suite.Changes.Where(change => (change.WorkedOn || change.IsPinned) && change.ProductId == merged.ProductId && change.LineId == merged.LineId
            && change.Id != merged.Id && change.State is not (ChangeState.Merged or ChangeState.Released) && !change.Missing.Contains(merged.Id)))
        {
            change.Missing.Add(merged.Id);
        }
    }

    private bool IsMerged(ChangeData change)
        => change.State is ChangeState.Merged or ChangeState.Released;

    private bool Parted(string? one, string? other)
        => one is not null && other is not null && one != other;

    // Whether a change depends on another, directly or through others.
    private bool Reaches(SuiteState suite, ChangeData from, string changeId)
    {
        HashSet<string> seen = [];
        Stack<ChangeData> left = new([from]);
        while (left.TryPop(out ChangeData? change))
        {
            foreach (DependencyData dependency in change.Dependencies)
            {
                if (dependency.ChangeId == changeId)
                {
                    return true;
                }

                if (seen.Add(dependency.ChangeId) && suite.Changes.Find(dependency.ChangeId) is { } next)
                {
                    left.Push(next);
                }
            }
        }

        return false;
    }
}
