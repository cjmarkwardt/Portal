namespace Markwardt.Portal.Dev.Tests;

/// <summary>A clock a test moves by hand.</summary>
internal sealed class ManualTime : TimeProvider
{
    private DateTimeOffset now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Gets or sets how much sooner than asked its timers end, which the clock itself does not move.</summary>
    public int Speed { get; set; } = 1;

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow()
        => now;

    /// <inheritdoc />
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        => new QuickTime(Speed).CreateTimer(callback, state, dueTime, period);

    /// <summary>Moves the clock on.</summary>
    public void Pass(TimeSpan span)
        => now += span;
}
