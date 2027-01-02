namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Cuts what a program writes at separators and hands out the text between them, holding no more than one at a time.
/// </summary>
/// <param name="separators">What ends the first part, the second and so on, over and over.</param>
/// <param name="longest">How many bytes of a part are kept. The rest of a longer one is dropped.</param>
/// <param name="take">Takes a part, and says whether more is wanted.</param>
internal sealed class PartStream(string separators, int longest, Func<string, bool> take) : SinkStream
{
    private readonly ArrayBufferWriter<byte> held = new();

    private int next;

    /// <inheritdoc />
    protected override ValueTask<bool> Take(ReadOnlyMemory<byte> bytes, CancellationToken cancellation)
    {
        ReadOnlySpan<byte> left = bytes.Span;

        while (true)
        {
            int end = left.IndexOf((byte)separators[next]);
            ReadOnlySpan<byte> part = end < 0 ? left : left[..end];
            held.Write(part[..Math.Min(part.Length, longest - held.WrittenCount)]);

            if (end < 0)
            {
                return ValueTask.FromResult(true);
            }

            string text = Encoding.UTF8.GetString(held.WrittenSpan);
            held.ResetWrittenCount();
            next = (next + 1) % separators.Length;
            left = left[(end + 1)..];

            if (!take(text))
            {
                return ValueTask.FromResult(false);
            }
        }
    }
}
