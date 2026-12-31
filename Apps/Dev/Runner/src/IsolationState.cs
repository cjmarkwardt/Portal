namespace Markwardt.Portal.Dev.Runner;

/// <summary>Whether local engines can run here.</summary>
internal sealed record IsolationReport
{
    /// <summary>Whether they can.</summary>
    public bool IsReady { get; init; }

    /// <summary>What is missing.</summary>
    public string? Problem { get; init; }

    /// <summary>A command the computer's user has to run once.</summary>
    public string? ManualCommand { get; init; }

    /// <summary>Whether the virtual machine is being prepared.</summary>
    public bool IsPreparing { get; init; } = false;
}

/// <summary>What isolates the work of local engines.</summary>
internal interface IIsolationState
{
    /// <summary>How it is, checked again when the last check is old.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>How it is.</returns>
    Task<IsolationReport> Current(CancellationToken cancellation = default);

    /// <summary>Sets up what can be without administrator rights.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>How far it got.</returns>
    /// <exception cref="InvalidOperationException">Local engines do not run on this platform.</exception>
    Task<IsolationSetup> SetUp(CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="worker">The local worker.</param>
internal sealed class IsolationState(ILocalWorker worker) : IIsolationState
{
    private readonly TimeSpan checkedEvery = TimeSpan.FromMinutes(5);

    private readonly TimeSpan followedEvery = TimeSpan.FromSeconds(2);

    private readonly string unsupported = "Local text engines run on Linux only.";

    private readonly SemaphoreSlim gate = new(1, 1);

    private readonly Stopwatch age = new();

    private IsolationReport report = new();

    /// <inheritdoc />
    public async Task<IsolationReport> Current(CancellationToken cancellation = default)
    {
        if (OperatingSystem.IsWindows())
        {
            return new() { Problem = unsupported };
        }

        await gate.WaitAsync(cancellation);
        try
        {
            if (!age.IsRunning || age.Elapsed > (report.IsPreparing ? followedEvery : checkedEvery))
            {
                report = await Check(cancellation);
                age.Restart();
            }

            return report;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<IsolationSetup> SetUp(CancellationToken cancellation = default)
    {
        if (OperatingSystem.IsWindows())
        {
            throw new InvalidOperationException(unsupported);
        }

        IsolationSetup setup = await worker.Send(new SetUpIsolation(), cancellation);
        await gate.WaitAsync(cancellation);
        try
        {
            report = Report(setup);
            age.Restart();
        }
        finally
        {
            gate.Release();
        }

        return setup;
    }

    private async Task<IsolationReport> Check(CancellationToken cancellation = default)
    {
        try
        {
            return Report(await worker.Send(new CheckIsolation(), cancellation));
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or System.ComponentModel.Win32Exception)
        {
            return new() { Problem = exception.Message };
        }
    }

    private IsolationReport Report(IsolationSetup setup)
    {
        string unmet = string.Join(" ", setup.Checks.Where(check => !check.IsMet).Select(check => $"{check.Name}: {check.Detail}"));
        return new()
        {
            IsReady = setup.IsReady,
            Problem = setup.IsReady ? null : setup.IsBusy ? setup.Progress ?? "Preparing the virtual machine" : unmet.Length > 0 ? unmet : setup.Output,
            ManualCommand = setup.IsReady ? null : setup.ManualCommand,
            IsPreparing = setup.IsBusy,
        };
    }
}
