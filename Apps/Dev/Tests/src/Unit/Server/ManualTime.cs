namespace Markwardt.Portal.Dev.Tests;

/// <summary>A clock a test moves by hand.</summary>
internal sealed class ManualTime : TimeProvider
{
    private DateTimeOffset now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow()
        => now;

    /// <summary>Moves the clock on.</summary>
    public void Pass(TimeSpan span)
        => now += span;
}
