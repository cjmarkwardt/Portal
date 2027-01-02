namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Where states fetched from Dev are kept: a suite in the virtual machine, or this computer's own repositories.
/// </summary>
internal interface IStatePlace
{
    /// <summary>Says what there is of a state.</summary>
    /// <param name="state">The state.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>What there is.</returns>
    Task<StateFound> Find(SourceState state, CancellationToken cancellation = default);

    /// <summary>Takes a state in.</summary>
    /// <param name="state">The state.</param>
    /// <param name="pack">What was not there of it.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is there.</returns>
    Task Take(SourceState state, Stream pack, CancellationToken cancellation = default);

    /// <summary>Takes in the rest of a large file.</summary>
    /// <param name="state">The state naming it.</param>
    /// <param name="content">The file.</param>
    /// <param name="offset">Where the bytes start, which is where what there is of it ends.</param>
    /// <param name="bytes">The bytes.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once they are kept.</returns>
    Task Take(SourceState state, LfsFile content, long offset, Stream bytes, CancellationToken cancellation = default);
}

/// <summary>
/// A suite in the virtual machine, which the local worker reaches.
/// </summary>
/// <param name="worker">The local worker.</param>
/// <param name="suite">The suite.</param>
internal sealed class SuitePlace(ILocalWorker worker, SuiteRef suite) : IStatePlace
{
    /// <inheritdoc />
    public Task<StateFound> Find(SourceState state, CancellationToken cancellation = default)
        => worker.Send(new FindState { Suite = suite, ProductId = state.ProductId, Commit = state.Commit }, cancellation);

    /// <inheritdoc />
    public Task Take(SourceState state, Stream pack, CancellationToken cancellation = default)
        => worker.Give(WorkerEnvironment.State, new TakeState { Suite = suite, ProductId = state.ProductId, Commit = state.Commit }, pack, cancellation);

    /// <inheritdoc />
    public Task Take(SourceState state, LfsFile content, long offset, Stream bytes, CancellationToken cancellation = default)
        => worker.Give(WorkerEnvironment.Lfs, new TakeLfs { Suite = suite, ProductId = state.ProductId, Content = content, Offset = offset }, bytes, cancellation);
}
