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
            messages[viewer.Session.Id] = (text, error);
        }
    }

    /// <inheritdoc />
    public (string Text, bool IsError)? Take(HttpContext context)
        => Viewer.Of(context) is { } viewer && messages.TryRemove(viewer.Session.Id, out (string Text, bool IsError) message) ? message : null;
}
