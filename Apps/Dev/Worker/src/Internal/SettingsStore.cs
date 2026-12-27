namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// How the worker runs, as last set.
/// </summary>
internal interface ISettingsStore
{
    /// <summary>Is raised when the settings change.</summary>
    event Action? Changed;

    /// <summary>Gets the settings.</summary>
    WorkerSettings Current { get; }

    /// <summary>Stores new settings.</summary>
    /// <param name="settings">The settings.</param>
    /// <param name="cancellation">Cancels the write.</param>
    /// <returns>A task that completes once they are stored.</returns>
    Task Set(WorkerSettings settings, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="files">Keeps the data.</param>
internal sealed class SettingsStore(IDataFiles files) : ISettingsStore
{
    private WorkerSettings current = files.Read<WorkerSettings>("settings.json") ?? new WorkerSettings();

    /// <inheritdoc />
    public event Action? Changed;

    /// <inheritdoc />
    public WorkerSettings Current => current;

    /// <inheritdoc />
    public async Task Set(WorkerSettings settings, CancellationToken cancellation = default)
    {
        await files.Write("settings.json", settings, cancellation);
        current = settings;
        Changed?.Invoke();
    }
}
