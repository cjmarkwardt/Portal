namespace Markwardt.Portal;

/// <summary>
/// Lets one thing at a time change where data is or what it holds: moving, backing up, restoring and maintenance.
/// </summary>
internal interface IStorageGate
{
    /// <summary>Gets what is under way, or <see langword="null" />.</summary>
    string? Busy { get; }

    /// <summary>Takes the turn, or returns <see langword="null" /> when something else has it.</summary>
    IDisposable? TryEnter(string what);

    /// <summary>Waits for the turn.</summary>
    Task<IDisposable> Enter(string what, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class StorageGate : IStorageGate
{
    private readonly SemaphoreSlim turn = new(1, 1);

    /// <inheritdoc />
    public string? Busy { get; private set; }

    /// <inheritdoc />
    public IDisposable? TryEnter(string what)
    {
        if (!turn.Wait(0))
        {
            return null;
        }

        Busy = what;
        return new Turn(this);
    }

    /// <inheritdoc />
    public async Task<IDisposable> Enter(string what, CancellationToken cancellation = default)
    {
        await turn.WaitAsync(cancellation);
        Busy = what;
        return new Turn(this);
    }

    private sealed class Turn(StorageGate gate) : IDisposable
    {
        private bool done;

        public void Dispose()
        {
            if (!done)
            {
                done = true;
                gate.Busy = null;
                gate.turn.Release();
            }
        }
    }
}
