namespace Markwardt.Portal.Dev;

/// <summary>
/// How long one answer to git may go on: for as long as it is taken at a usable speed. Time in which there is nothing
/// to send yet, as while git prepares, is held to a limit of its own.
/// </summary>
internal interface IGitPace : IDisposable
{
    /// <summary>Gets what is cancelled once the answer may not go on, or its request has ended.</summary>
    CancellationToken Token { get; }

    /// <summary>Gets a value indicating whether the answer was cut for taking too long.</summary>
    bool IsOver { get; }

    /// <summary>Sends what comes, as it comes. Only the time the receiver takes counts against the speed.</summary>
    /// <param name="content">What is sent.</param>
    /// <param name="target">Where to.</param>
    /// <param name="length">How much of it is sent, all of which has to come, or null for everything there is.</param>
    /// <returns>A task.</returns>
    /// <exception cref="EndOfStreamException">Less came than was to be sent.</exception>
    Task Send(Stream content, Stream target, long? length = null);
}

/// <inheritdoc />
internal sealed class GitPace : IGitPace
{
    private readonly TimeSpan window = TimeSpan.FromMinutes(5);
    private readonly TimeSpan preparation = TimeSpan.FromMinutes(10);
    private readonly TimeSpan grain = TimeSpan.FromSeconds(1);
    private readonly long least = 10L * 1024 * 5 * 60;

    private readonly TimeProvider time;
    private readonly CancellationTokenSource ending;
    private readonly ITimer timer;

    // What was sent lately, by how much time sending had taken by then. Older ones are dropped once those after them suffice.
    private readonly LinkedList<(TimeSpan At, long Bytes)> sent = [];
    private long recent;
    private TimeSpan sending;
    private TimeSpan preparing;
    private long sinceRenewed;
    private long started;
    private bool isSending;
    private volatile bool isOver;

    /// <summary>Starts with the preparation.</summary>
    /// <param name="time">The clock.</param>
    /// <param name="cancellation">Ends with the request.</param>
    public GitPace(TimeProvider time, CancellationToken cancellation = default)
    {
        this.time = time;
        ending = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        started = time.GetTimestamp();
        timer = time.CreateTimer(_ => End(), null, preparation, Timeout.InfiniteTimeSpan);
    }

    /// <inheritdoc />
    public CancellationToken Token => ending.Token;

    /// <inheritdoc />
    public bool IsOver => isOver;

    /// <inheritdoc />
    public async Task Send(Stream content, Stream target, long? length = null)
    {
        byte[] buffer = new byte[81920];
        long left = length ?? long.MaxValue;
        while (left > 0)
        {
            int read = await content.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, left)), Token);
            if (read == 0)
            {
                if (length is not null)
                {
                    throw new EndOfStreamException("Less came than there was to send.");
                }

                break;
            }

            left -= read;
            Turn(true);
            await target.WriteAsync(buffer.AsMemory(0, read), Token);
            Turn(false);
            Count(read);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        timer.Dispose();
        ending.Dispose();
    }

    private void End()
    {
        isOver = true;
        try
        {
            ending.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // It was done just before its time was up.
        }
    }

    // Goes from waiting for something to send to sending it, or back, and has the timer end what then takes too long.
    private void Turn(bool toSending)
    {
        long now = time.GetTimestamp();
        TimeSpan passed = time.GetElapsedTime(started, now);
        started = now;
        if (isSending)
        {
            sending += passed;
        }
        else
        {
            preparing += passed;
        }

        isSending = toSending;

        // Too slow is less than the least within a window, so the time is up once what makes up the least leaves it.
        TimeSpan left = toSending ? (recent >= least ? sent.First!.Value.At : TimeSpan.Zero) + window - sending : preparation - preparing;
        timer.Change(left > TimeSpan.Zero ? left : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }

    private void Count(int bytes)
    {
        recent += bytes;
        sinceRenewed += bytes;
        if (sent.Last is { } last && sending - last.Value.At < grain)
        {
            last.Value = (last.Value.At, last.Value.Bytes + bytes);
        }
        else
        {
            sent.AddLast((sending, bytes));
        }

        while (recent - sent.First!.Value.Bytes >= least)
        {
            recent -= sent.First.Value.Bytes;
            sent.RemoveFirst();
        }

        // Only as much as a window takes gives new time to prepare: a few bytes now and then would keep a slot for good.
        if (sinceRenewed >= least)
        {
            sinceRenewed = 0;
            preparing = TimeSpan.Zero;
        }
    }
}
