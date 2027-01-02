namespace Markwardt.Portal.Dev.Tests;

/// <summary>How long an answer to git may go on.</summary>
public sealed class GitPaceTests
{
    private readonly Clock time = new();

    [Fact]
    public async Task AnAnswerGoesOnForHoursWhileItIsTakenFastEnough()
    {
        using GitPace pace = new(time);

        // 11 KB a second, in writes of 80 KB.
        await pace.Send(Content(4L * 60 * 60 * 11 * 1024), Taking(bytes => time.Pass(TimeSpan.FromSeconds(bytes / (11 * 1024.0)))));

        Assert.False(pace.IsOver);
        Assert.True(time.GetUtcNow() - Clock.Start > TimeSpan.FromHours(3.9));
    }

    [Fact]
    public async Task OneThatTricklesIsCutAfterFiveMinutes()
    {
        using GitPace pace = new(time);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pace.Send(Content(1L << 30), Taking(bytes => time.Pass(TimeSpan.FromSeconds(bytes / (9 * 1024.0))))));

        Assert.True(pace.IsOver);
        Assert.InRange(time.GetUtcNow() - Clock.Start, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5.5));
    }

    [Fact]
    public async Task OneThatSlowsDownAfterAFastStartIsCutWithinAWindow()
    {
        using GitPace pace = new(time);
        long taken = 0;
        DateTimeOffset slowed = default;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pace.Send(Content(1L << 30), Taking(bytes =>
        {
            taken += bytes;
            if (taken < 100 * 1024 * 1024)
            {
                time.Pass(TimeSpan.FromMilliseconds(50));
                return;
            }

            slowed = slowed == default ? time.GetUtcNow() : slowed;
            time.Pass(TimeSpan.FromMinutes(1));
        })));

        Assert.InRange(time.GetUtcNow() - slowed, TimeSpan.FromMinutes(4), TimeSpan.FromMinutes(6));
    }

    [Fact]
    public async Task PreparingHasALimitOfItsOwnAndDoesNotCountAgainstTheSpeed()
    {
        using GitPace pace = new(time);

        // Nine minutes before every 4 MB, which then go at once.
        await pace.Send(Content(40L * 1024 * 1024, () => time.Pass(TimeSpan.FromMinutes(9)), 4 * 1024 * 1024), Stream.Null);

        Assert.False(pace.IsOver);
        time.Pass(TimeSpan.FromMinutes(11));
        Assert.True(pace.IsOver);
        Assert.True(pace.Token.IsCancellationRequested);
    }

    [Fact]
    public async Task AFewBytesNowAndThenGiveNoNewTimeToPrepare()
    {
        using GitPace pace = new(time);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pace.Send(Content(1L << 20, () => time.Pass(TimeSpan.FromMinutes(1)), 100), Stream.Null));

        Assert.InRange(time.GetUtcNow() - Clock.Start, TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(11));
    }

    [Fact]
    public async Task ItEndsWithItsRequestAndLessThanWasPromisedIsAnError()
    {
        using CancellationTokenSource request = new();
        using GitPace pace = new(time, request.Token);
        using MemoryStream target = new();

        await pace.Send(Content(10), target, 4);
        await Assert.ThrowsAsync<EndOfStreamException>(() => pace.Send(Content(10), target, 11));
        await request.CancelAsync();

        Assert.Equal(14, target.Length);
        Assert.Equal((true, false), (pace.Token.IsCancellationRequested, pace.IsOver));
    }

    // Zeros, with something that happens before each so many of them.
    private static Stream Content(long length, Action? before = null, int every = int.MaxValue)
    {
        long given = 0;
        long until = 0;
        Mock<Stream> content = new();
        content.Setup(stream => stream.ReadAsync(It.IsAny<Memory<byte>>(), It.IsAny<CancellationToken>())).Returns((Memory<byte> buffer, CancellationToken cancellation) =>
        {
            if (given == until && given < length)
            {
                before?.Invoke();
                until += every;
            }

            cancellation.ThrowIfCancellationRequested();
            int read = (int)Math.Min(buffer.Length, Math.Min(until, length) - given);
            given += read;
            return ValueTask.FromResult(read);
        });
        return content.Object;
    }

    private static Stream Taking(Action<int> take)
    {
        Mock<Stream> target = new();
        target.Setup(stream => stream.WriteAsync(It.IsAny<ReadOnlyMemory<byte>>(), It.IsAny<CancellationToken>())).Returns((ReadOnlyMemory<byte> bytes, CancellationToken cancellation) =>
        {
            take(bytes.Length);
            cancellation.ThrowIfCancellationRequested();
            return ValueTask.CompletedTask;
        });
        return target.Object;
    }

    // A clock moved by hand, whose timers go off as it passes their time.
    private sealed class Clock : TimeProvider
    {
        private readonly List<Alarm> alarms = [];
        private DateTimeOffset now = Start;

        public static DateTimeOffset Start { get; } = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override DateTimeOffset GetUtcNow()
            => now;

        public override long GetTimestamp()
            => now.Ticks;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Alarm alarm = new(this, () => callback(state));
            alarm.Change(dueTime, period);
            alarms.Add(alarm);
            return alarm;
        }

        public void Pass(TimeSpan span)
        {
            now += span;
            foreach (Alarm alarm in alarms.Where(alarm => alarm.Due <= now).ToList())
            {
                alarm.Due = null;
                alarm.Ring();
            }
        }

        private sealed class Alarm(Clock clock, Action ring) : ITimer
        {
            public DateTimeOffset? Due { get; set; }

            public void Ring()
                => ring();

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                Due = dueTime == Timeout.InfiniteTimeSpan ? null : clock.now + dueTime;
                return true;
            }

            public void Dispose()
                => Due = null;

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
