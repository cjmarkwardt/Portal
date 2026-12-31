namespace Markwardt.Portal.Dev;

/// <summary>
/// Has the worker record the commit of its line each change starts from; only within <see cref="IStore.Run{T}" />.
/// </summary>
internal interface IPins
{
    /// <summary>Records the newest commit of a change's line, replacing what was recorded for a line before.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change, which may have no line yet.</param>
    void Pin(SuiteState suite, ChangeData change);

    /// <summary>Records it for the changes that have none, such as those from before it was recorded.</summary>
    /// <param name="suite">The suite.</param>
    void Fill(SuiteState suite);
}

/// <inheritdoc />
/// <param name="outbox">The requests to the worker.</param>
internal sealed class Pins(IOutbox outbox) : IPins
{
    /// <inheritdoc />
    public void Pin(SuiteState suite, ChangeData change)
    {
        if (change.LineId is null)
        {
            return;
        }

        outbox.Add(new PinChange { Suite = suite.Ref, ProductId = change.ProductId, LineId = change.LineId, ChangeId = change.Id, Moves = change.IsPinned });
        change.IsPinned = true;
    }

    /// <inheritdoc />
    public void Fill(SuiteState suite)
    {
        foreach (ChangeData change in suite.Changes.Where(change => !change.IsPinned && !change.IsUnopened && change.LineId is not null && change.State is not (ChangeState.Merged or ChangeState.Released)).ToList())
        {
            Pin(suite, change);
        }
    }
}
