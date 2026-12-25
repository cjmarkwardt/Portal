namespace Markwardt.Portal.Tests;

/// <summary>
/// A clock that moves only when told to.
/// </summary>
internal sealed class FakeTime : TimeProvider
{
    private DateTimeOffset now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow()
        => now;

    /// <summary>Moves the clock forward.</summary>
    public void Advance(TimeSpan by)
        => now += by;
}
