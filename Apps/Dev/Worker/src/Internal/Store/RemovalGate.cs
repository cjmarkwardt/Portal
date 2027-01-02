namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Keeps what removes files of a suite's repositories and what copies them as they stand from running at once. It is
/// taken before <see cref="SuiteSpace.Gate" />, which work goes on taking while a copy is made.
/// </summary>
internal interface IRemovalGate
{
    /// <summary>Waits until nothing else holds the suite's, and holds it until what is returned is disposed.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="cancellation">Cancels the wait.</param>
    /// <returns>What releases it.</returns>
    Task<IDisposable> Hold(SuiteSpace space, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class RemovalGate : IRemovalGate
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> gates = new();

    /// <inheritdoc />
    public async Task<IDisposable> Hold(SuiteSpace space, CancellationToken cancellation = default)
    {
        SemaphoreSlim gate = gates.GetOrAdd(space.Suite.Id, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellation);
        return new Releaser(gate);
    }
}
