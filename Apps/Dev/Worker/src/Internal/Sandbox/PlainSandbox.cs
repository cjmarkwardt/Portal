namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The server's: suites are plain folders, and nothing of a product runs.
/// </summary>
/// <param name="disk">The suites' folders.</param>
/// <param name="tools">Says whether what the folders are worked on with is installed.</param>
internal sealed class PlainSandbox(ISuiteDisk disk, IHostTools tools) : ISandbox
{
    /// <inheritdoc />
    public bool IsIsolated => false;

    /// <inheritdoc />
    public async Task<SuiteSpace> Open(SuiteRef suite, CancellationToken cancellation = default)
    {
        await tools.Require(cancellation);
        SuiteSpace space = disk.Space(suite);
        Directory.CreateDirectory(Path.Combine(space.Root, "repos"));
        Directory.CreateDirectory(Path.Combine(space.Root, "index"));
        return space;
    }

    /// <inheritdoc />
    public Task<IWorkEnvironment> Enter(EnvironmentSpec spec, CancellationToken cancellation = default)
        => throw Refused();

    /// <inheritdoc />
    public Task<IWorkEnvironment> Browse(SuiteSpace space, string key, IReadOnlyList<UsedFolder> folders, CancellationToken cancellation = default)
        => throw Refused();

    /// <inheritdoc />
    public Task<CommandResult> Run(ActionRun run, CancellationToken cancellation = default)
        => throw Refused();

    /// <inheritdoc />
    public Task<double> Fill(SuiteSpace space, CancellationToken cancellation = default)
        => Task.FromResult(0d);

    /// <inheritdoc />
    public Task Tidy(SuiteSpace space, IReadOnlyList<SetupUse> uses, CancellationToken cancellation = default)
        => Task.CompletedTask;

    /// <inheritdoc />
    public Task Remove(SuiteSpace space, string changeId, CancellationToken cancellation = default)
        => Task.CompletedTask;

    /// <inheritdoc />
    public Task RemoveProduct(SuiteSpace space, string productId, CancellationToken cancellation = default)
        => Task.CompletedTask;

    /// <inheritdoc />
    public Task Delete(SuiteRef suite, CancellationToken cancellation = default)
        => disk.Delete(suite, cancellation);

    /// <inheritdoc />
    public Task<long> DiskUsed(SuiteRef suite, CancellationToken cancellation = default)
        => disk.Used(suite, cancellation);

    /// <inheritdoc />
    public Task<ResourceUse> Measure(SuiteRef suite, CancellationToken cancellation = default)
        => disk.Measure(suite, cancellation);

    /// <inheritdoc />
    public ValueTask DisposeAsync()
        => ValueTask.CompletedTask;

    private WorkerException Refused()
        => new("The server runs nothing of a product.");
}
