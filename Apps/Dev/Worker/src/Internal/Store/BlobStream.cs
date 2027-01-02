namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Reads what <c>git cat-file --batch</c> writes: for each blob asked for, a line with its size, its content and a line
/// break, or a line that says it is missing.
/// </summary>
/// <param name="begin">Is told of a blob: its identifier, and its size or null when it is missing.</param>
/// <param name="content">Takes some of its content.</param>
/// <param name="end">Is told that it was whole.</param>
internal sealed class BlobStream(Func<string, long?, CancellationToken, ValueTask> begin, Func<ReadOnlyMemory<byte>, CancellationToken, ValueTask> content, Func<CancellationToken, ValueTask> end) : SinkStream
{
    private readonly ArrayBufferWriter<byte> header = new();

    // What is left of the content with the line break after it, or nothing between two blobs.
    private long left;

    /// <inheritdoc />
    protected override async ValueTask<bool> Take(ReadOnlyMemory<byte> bytes, CancellationToken cancellation)
    {
        while (bytes.Length > 0)
        {
            if (left > 0)
            {
                int count = (int)Math.Min(left, bytes.Length);
                int own = (int)Math.Min(left - 1, count);

                if (own > 0)
                {
                    await content(bytes[..own], cancellation);
                }

                left -= count;
                bytes = bytes[count..];

                if (left == 0)
                {
                    await end(cancellation);
                }

                continue;
            }

            int line = bytes.Span.IndexOf((byte)'\n');
            header.Write(bytes.Span[..(line < 0 ? bytes.Length : line)]);

            if (line < 0)
            {
                break;
            }

            string[] parts = Encoding.UTF8.GetString(header.WrittenSpan).Split(' ');
            header.ResetWrittenCount();
            bytes = bytes[(line + 1)..];

            if (parts.Length == 3)
            {
                long size = long.Parse(parts[2], CultureInfo.InvariantCulture);
                await begin(parts[0], size, cancellation);
                left = size + 1;
            }
            else
            {
                await begin(parts[0], null, cancellation);
            }
        }

        return true;
    }
}
