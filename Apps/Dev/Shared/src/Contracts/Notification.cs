namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Something that happened.
/// </summary>
public sealed record Notification
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The title.</summary>
    public required string Title { get; init; }

    /// <summary>The text.</summary>
    public required string Text { get; init; }

    /// <summary>Where it leads, within the web app.</summary>
    public required string Url { get; init; }

    /// <summary>When.</summary>
    public required DateTimeOffset Time { get; init; }

    /// <summary>Whether seen.</summary>
    public bool IsRead { get; init; } = false;
}
