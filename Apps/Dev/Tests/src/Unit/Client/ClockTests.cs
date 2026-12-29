namespace Markwardt.Portal.Dev.Tests;

public sealed class ClockTests
{
    [Fact]
    public void ItTicksWhileItIsKept()
    {
        Mock<TimeProvider> time = new();
        Mock<ITimer> timer = new();
        TimerCallback? tick = null;
        time.Setup(item => item.CreateTimer(It.IsAny<TimerCallback>(), It.IsAny<object?>(), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10)))
            .Callback<TimerCallback, object?, TimeSpan, TimeSpan>((callback, _, _, _) => tick = callback)
            .Returns(timer.Object);
        int ticks = 0;

        using (Clock clock = new(time.Object))
        {
            clock.Ticked += () => ticks++;
            tick!(null);
            tick(null);
        }

        Assert.Equal(2, ticks);
        timer.Verify(item => item.Dispose(), Times.Once);
    }
}
