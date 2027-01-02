namespace Markwardt.Portal.Dev.Tests;

/// <summary>A clock whose waits are over sooner, for what a test would wait minutes for.</summary>
/// <param name="speed">How many times sooner.</param>
internal sealed class QuickTime(int speed) : TimeProvider
{
    /// <inheritdoc />
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        => base.CreateTimer(callback, state, Sooner(dueTime), Sooner(period));

    private TimeSpan Sooner(TimeSpan time)
        => time == Timeout.InfiniteTimeSpan ? time : time / speed;
}
