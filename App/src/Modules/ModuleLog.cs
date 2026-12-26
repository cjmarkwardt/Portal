namespace Markwardt.Portal;

/// <summary>
/// The log file of one module, which is moved aside when it grows large.
/// </summary>
internal sealed class ModuleLog(string file, TimeProvider time) : ILoggerProvider
{
    private readonly long largest = 5 * 1024 * 1024;

    private readonly Lock writing = new();

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName)
        => new Logger(this, categoryName);

    /// <summary>Writes a line about the module.</summary>
    public void Write(string level, string category, string message)
    {
        lock (writing)
        {
            try
            {
                if (File.Exists(file) && new FileInfo(file).Length > largest)
                {
                    File.Move(file, $"{file}.1", true);
                }

                File.AppendAllText(file, $"{time.GetUtcNow():u} {level}: {category}: {message}\n");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Logging never gets in the way of what is logged about, such as when the app was just deleted.
            }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
    }

    private sealed class Logger(ModuleLog log, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        public bool IsEnabled(LogLevel logLevel)
            => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                log.Write(logLevel.ToString().ToLowerInvariant(), category, exception is null ? formatter(state, exception) : $"{formatter(state, exception)}\n{exception}");
            }
        }
    }
}
