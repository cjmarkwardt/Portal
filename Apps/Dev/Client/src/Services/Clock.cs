namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// The time, and when what is written about how long ago something was may have changed.
/// </summary>
internal interface IClock
{
    /// <summary>Is raised every few seconds.</summary>
    event Action? Ticked;

    /// <summary>Gets the time it is.</summary>
    DateTimeOffset Now { get; }
}

/// <inheritdoc />
internal sealed class Clock : IClock, IDisposable
{
    private readonly TimeProvider time;

    private readonly ITimer timer;

    /// <summary>Makes the clock.</summary>
    /// <param name="time">Says the time and keeps it ticking.</param>
    public Clock(TimeProvider time)
    {
        TimeSpan pace = TimeSpan.FromSeconds(10);
        this.time = time;
        timer = time.CreateTimer(_ => Ticked?.Invoke(), null, pace, pace);
    }

    /// <inheritdoc />
    public event Action? Ticked;

    /// <inheritdoc />
    public DateTimeOffset Now => time.GetUtcNow();

    /// <inheritdoc />
    public void Dispose()
        => timer.Dispose();
}
