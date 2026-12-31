namespace Markwardt.Portal;

/// <summary>
/// Puts what is logged about a module into the module's own log: whatever its own classes log, and whatever is logged
/// while the portal is doing something for it.
/// </summary>
internal interface IModuleLogs : ILoggerProvider
{
    /// <summary>Gets the log of a module.</summary>
    /// <param name="id">The module.</param>
    /// <returns>The log.</returns>
    IModuleLog Of(string id);

    /// <summary>Has everything logged from here on, in this flow of execution, also go to a module's log.</summary>
    /// <param name="id">The module.</param>
    /// <returns>What ends it.</returns>
    IDisposable Enter(string id);
}

/// <inheritdoc />
internal sealed class ModuleLogs(IModuleCatalog catalog, IAppFolders folders, TimeProvider time) : IModuleLogs
{
    private readonly AsyncLocal<string?> current = new();
    private readonly ConcurrentDictionary<string, ModuleLog> logs = new();

    /// <inheritdoc />
    public IModuleLog Of(string id)
        => logs.GetOrAdd(id, _ => new ModuleLog(folders.Log(id), time));

    /// <inheritdoc />
    public IDisposable Enter(string id)
    {
        string? before = current.Value;
        current.Value = id;
        return new Entered(current, before);
    }

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName)
        => new Logger(this, categoryName, catalog.Modules.FirstOrDefault(module => module.Instance.GetType().Namespace is { } own && categoryName.StartsWith($"{own}.", StringComparison.Ordinal))?.Id);

    /// <inheritdoc />
    public void Dispose()
    {
    }

    private sealed class Entered(AsyncLocal<string?> current, string? before) : IDisposable
    {
        public void Dispose()
            => current.Value = before;
    }

    private sealed class Logger(ModuleLogs logs, string category, string? own) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        public bool IsEnabled(LogLevel logLevel)
            => logLevel != LogLevel.None && (own ?? logs.current.Value) is not null;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel != LogLevel.None && (own ?? logs.current.Value) is { } id)
            {
                logs.Of(id).Write(logLevel.ToString().ToLowerInvariant(), category, exception is null ? formatter(state, exception) : $"{formatter(state, exception)}\n{exception}");
            }
        }
    }
}
