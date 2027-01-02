namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Keeps the start of what a program writes.
/// </summary>
/// <param name="limit">How many bytes.</param>
internal sealed class LimitStream(int limit) : SinkStream
{
    private readonly ArrayBufferWriter<byte> kept = new();

    /// <summary>Gets what was kept as text, without a character cut at its end.</summary>
    public string Text
    {
        get
        {
            string text = Encoding.UTF8.GetString(kept.WrittenSpan);
            return IsCut ? text.TrimEnd('\uFFFD') : text;
        }
    }

    /// <summary>Gets whether there may be more than was kept.</summary>
    public bool IsCut => kept.WrittenCount == limit;

    /// <inheritdoc />
    protected override ValueTask<bool> Take(ReadOnlyMemory<byte> bytes, CancellationToken cancellation)
    {
        kept.Write(bytes.Span[..Math.Min(bytes.Length, limit - kept.WrittenCount)]);
        return ValueTask.FromResult(kept.WrittenCount < limit);
    }
}
