namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Where the worker keeps suites and runs what it does not trust.
/// </summary>
internal interface ISandbox : IAsyncDisposable
{
    /// <summary>Gets whether work is isolated from this computer.</summary>
    bool IsIsolated { get; }

    /// <summary>Gets a suite's storage, made ready when it is not.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>Where its files are.</returns>
    Task<SuiteSpace> Open(SuiteRef suite, CancellationToken cancellation = default);

    /// <summary>Prepares the environment a change's AI works in.</summary>
    /// <param name="spec">What it holds.</param>
    /// <param name="cancellation">Cancels the preparation.</param>
    /// <returns>The environment, to dispose when the job ends.</returns>
    Task<IWorkEnvironment> Enter(EnvironmentSpec spec, CancellationToken cancellation = default);

    /// <summary>Shows an AI folders it cannot alter, with nothing to run commands in.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="key">What it is for, which is shown in the same place each time.</param>
    /// <param name="folders">The folders.</param>
    /// <param name="cancellation">Cancels the preparation.</param>
    /// <returns>Where they are, to dispose when nothing reads them any more.</returns>
    Task<IWorkEnvironment> Browse(SuiteSpace space, string key, IReadOnlyList<UsedFolder> folders, CancellationToken cancellation = default);

    /// <summary>Runs a script in a fresh environment.</summary>
    /// <param name="run">What to run.</param>
    /// <param name="cancellation">Stops it.</param>
    /// <returns>How it ended.</returns>
    Task<CommandResult> Run(ActionRun run, CancellationToken cancellation = default);

    /// <summary>Removes the environment kept for a change.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="changeId">The change.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is gone.</returns>
    Task Remove(SuiteSpace space, string changeId, CancellationToken cancellation = default);

    /// <summary>Removes the images of a product.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once they are gone.</returns>
    Task RemoveProduct(SuiteSpace space, string productId, CancellationToken cancellation = default);

    /// <summary>Deletes everything kept of a suite.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is gone.</returns>
    Task Delete(SuiteRef suite, CancellationToken cancellation = default);

    /// <summary>Gets what a suite uses of the computer, without starting anything.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The use, without the counts of work.</returns>
    Task<ResourceUse> Measure(SuiteRef suite, CancellationToken cancellation = default);

    /// <summary>Gets the disk a suite takes, without starting anything.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The bytes.</returns>
    Task<long> DiskUsed(SuiteRef suite, CancellationToken cancellation = default);

    /// <summary>Gets how full a suite's disk is.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The share of it used, from nothing to one.</returns>
    Task<double> Fill(SuiteSpace space, CancellationToken cancellation = default);

    /// <summary>Removes images and caches no longer asked for and gives back the space freed on the suite's disk.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="uses">What the images of the suite's products may still be made from.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task.</returns>
    Task Tidy(SuiteSpace space, IReadOnlyList<SetupUse> uses, CancellationToken cancellation = default);
}
