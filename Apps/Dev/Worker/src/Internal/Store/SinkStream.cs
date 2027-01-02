namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Takes what a program writes as it arrives, and has the program ended once enough was taken or taking it failed.
/// </summary>
internal abstract class SinkStream : Stream
{
    private CancellationTokenSource? stop;

    private ExceptionDispatchInfo? failure;

    /// <summary>Gets whether nothing more is taken.</summary>
    public bool IsOver { get; private set; }

    /// <inheritdoc />
    public override bool CanRead => false;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => true;

    /// <inheritdoc />
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc />
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <summary>Runs a program that writes here.</summary>
    /// <param name="run">Runs it, stopped by what it is given.</param>
    /// <param name="cancellation">Stops it from outside.</param>
    /// <returns>How it ended, which is well when it was ended for enough was taken.</returns>
    public async Task<CommandResult> Run(Func<CancellationToken, Task<CommandResult>> run, CancellationToken cancellation = default)
    {
        using CancellationTokenSource stopping = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        stop = stopping;
        CommandResult result;

        try
        {
            result = await run(stopping.Token);
        }
        catch (OperationCanceledException) when (IsOver && !cancellation.IsCancellationRequested)
        {
            result = new CommandResult { ExitCode = 0 };
        }
        finally
        {
            stop = null;
        }

        failure?.Throw();
        return result;
    }

    /// <inheritdoc />
    public sealed override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (IsOver)
        {
            return;
        }

        try
        {
            IsOver = !await Take(buffer, cancellationToken);
        }
        catch (Exception exception)
        {
            // Kept for whoever runs the program, which would otherwise wait for its output to be read.
            failure = ExceptionDispatchInfo.Capture(exception);
            IsOver = true;
        }

        if (IsOver && stop is { } stopping)
        {
            await stopping.CancelAsync();
        }
    }

    /// <inheritdoc />
    public sealed override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc />
    public sealed override void Write(byte[] buffer, int offset, int count)
        => throw new NotSupportedException();

    /// <inheritdoc />
    public sealed override void Flush()
    {
    }

    /// <inheritdoc />
    public sealed override int Read(byte[] buffer, int offset, int count)
        => throw new NotSupportedException();

    /// <inheritdoc />
    public sealed override long Seek(long offset, SeekOrigin origin)
        => throw new NotSupportedException();

    /// <inheritdoc />
    public sealed override void SetLength(long value)
        => throw new NotSupportedException();

    /// <summary>Takes some of what is written.</summary>
    /// <param name="bytes">The bytes, only until this completes.</param>
    /// <param name="cancellation">Stops it.</param>
    /// <returns>Whether more is wanted.</returns>
    protected abstract ValueTask<bool> Take(ReadOnlyMemory<byte> bytes, CancellationToken cancellation);
}
