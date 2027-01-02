namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// The pack within git's answer to a fetch, which comes in pieces marked as pack, as progress or as what went wrong.
/// </summary>
/// <param name="answer">The answer.</param>
internal sealed class PackStream(Stream answer) : Stream
{
    private readonly byte[] piece = new byte[65536];

    private int start;

    private int end;

    private bool isOver;

    /// <inheritdoc />
    public override bool CanRead => true;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc />
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <summary>Reads up to the first piece of the pack.</summary>
    /// <param name="cancellation">Cancels the reading.</param>
    /// <returns>A task that completes once it is there.</returns>
    /// <exception cref="IOException">There is no pack.</exception>
    public Task Begin(CancellationToken cancellation = default)
        => Next(false, cancellation);

    /// <inheritdoc />
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        while (start == end && !isOver)
        {
            await Next(true, cancellationToken);
        }

        int count = Math.Min(buffer.Length, end - start);
        piece.AsMemory(start, count).CopyTo(buffer);
        start += count;
        return count;
    }

    /// <inheritdoc />
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count)
        => throw new NotSupportedException();

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin)
        => throw new NotSupportedException();

    /// <inheritdoc />
    public override void SetLength(long value)
        => throw new NotSupportedException();

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count)
        => throw new NotSupportedException();

    // Ahead of the pack come lines saying where history ends and what is shared, the first of them ended by an empty one.
    private async Task Next(bool isBegun, CancellationToken cancellation)
    {
        while (true)
        {
            byte[] head = new byte[4];
            await answer.ReadExactlyAsync(head, cancellation);
            if (!int.TryParse(Encoding.ASCII.GetString(head), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int length) || length is > 0 and < 5 || length > piece.Length)
            {
                throw new IOException("Dev did not answer as git does.");
            }

            if (length == 0)
            {
                if (isBegun)
                {
                    isOver = true;
                    return;
                }

                continue;
            }

            await answer.ReadExactlyAsync(piece.AsMemory(0, length - 4), cancellation);
            switch (piece[0])
            {
                case 1:
                    (start, end) = (1, length - 4);
                    return;
                case 2:
                    break;
                case 3:
                    throw new IOException($"Dev could not send the files: {Encoding.UTF8.GetString(piece, 1, length - 5).Trim()}");
                default:
                    string line = Encoding.UTF8.GetString(piece, 0, length - 4).Trim();
                    if (isBegun || line.StartsWith("ERR ", StringComparison.Ordinal))
                    {
                        throw new IOException($"Dev could not send the files: {line}");
                    }

                    break;
            }
        }
    }
}
