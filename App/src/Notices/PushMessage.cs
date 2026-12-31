namespace Markwardt.Portal;

/// <summary>
/// What an account's browsers are to show.
/// </summary>
internal sealed record PushMessage
{
    /// <summary>Gets whose browsers.</summary>
    public required string UserId { get; init; }

    /// <summary>Gets the title.</summary>
    public required string Title { get; init; }

    /// <summary>Gets the text.</summary>
    public required string Body { get; init; }

    /// <summary>Gets the address opening it goes to.</summary>
    public required string Url { get; init; }

    /// <summary>Gets what it replaces on a device, without sounding again.</summary>
    public required string Tag { get; init; }

    /// <summary>Gets the notice that opening it marks as read.</summary>
    public long? Notice { get; init; }
}
