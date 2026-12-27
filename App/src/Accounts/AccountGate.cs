namespace Markwardt.Portal;

/// <summary>
/// Lets one change to the accounts be made at a time, so that what a rule checked still holds when it is saved.
/// </summary>
internal interface IAccountGate
{
    /// <summary>Waits to be let through; disposing the result lets the next one in.</summary>
    Task<IDisposable> Enter(CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class AccountGate : IAccountGate
{
    private readonly SemaphoreSlim changing = new(1, 1);

    /// <inheritdoc />
    public async Task<IDisposable> Enter(CancellationToken cancellation = default)
    {
        await changing.WaitAsync(cancellation);
        return new Pass(changing);
    }

    private sealed class Pass(SemaphoreSlim changing) : IDisposable
    {
        public void Dispose()
            => changing.Release();
    }
}
