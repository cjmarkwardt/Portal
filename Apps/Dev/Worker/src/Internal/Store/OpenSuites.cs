namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Suites opened once, for requests that come by the hundred.
/// </summary>
internal interface IOpenSuites
{
    /// <summary>Gets a suite's storage.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="isAgain">Whether to open it again, as after reading from it failed.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>Where its files are.</returns>
    Task<SuiteSpace> Open(SuiteRef suite, bool isAgain, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class OpenSuites(ISandbox sandbox) : IOpenSuites
{
    private readonly ConcurrentDictionary<string, SuiteSpace> spaces = new();

    private readonly SemaphoreSlim gate = new(1, 1);

    /// <inheritdoc />
    public async Task<SuiteSpace> Open(SuiteRef suite, bool isAgain, CancellationToken cancellation = default)
    {
        string key = $"{suite.Id}\n{suite.Location}";

        if (!isAgain && spaces.TryGetValue(key, out SuiteSpace? found))
        {
            return found;
        }

        await gate.WaitAsync(cancellation);

        try
        {
            return !isAgain && spaces.TryGetValue(key, out SuiteSpace? opened) ? opened : spaces[key] = await sandbox.Open(suite, cancellation);
        }
        finally
        {
            gate.Release();
        }
    }
}
