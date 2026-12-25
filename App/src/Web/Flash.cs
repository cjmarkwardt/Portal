namespace Markwardt.Portal;

/// <summary>
/// A message shown once on the next page a session sees.
/// </summary>
internal interface IFlash
{
    /// <summary>Leaves a message.</summary>
    void Set(HttpContext context, string text, bool error = false);

    /// <summary>Takes the message left for a session.</summary>
    (string Text, bool IsError)? Take(HttpContext context);
}

/// <inheritdoc />
internal sealed class Flash : IFlash
{
    private readonly ConcurrentDictionary<string, (string Text, bool IsError)> messages = new();

    /// <inheritdoc />
    public void Set(HttpContext context, string text, bool error = false)
    {
        if (Viewer.Of(context) is { } viewer)
        {
            messages[Key(viewer)] = (text, error);
        }
    }

    /// <inheritdoc />
    public (string Text, bool IsError)? Take(HttpContext context)
        => Viewer.Of(context) is { } viewer && messages.TryRemove(Key(viewer), out (string Text, bool IsError) message) ? message : null;

    // Local administration has no session; session ids are hashes, so none is ever this.
    private string Key(Viewer viewer)
        => viewer.Session?.Id ?? "local";
}
