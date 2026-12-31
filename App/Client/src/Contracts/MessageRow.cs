namespace Markwardt.Portal.Api;

/// <summary>
/// A message of a conversation.
/// </summary>
public sealed record MessageRow
{
    /// <summary>Gets the identifier.</summary>
    public required long Id { get; init; }

    /// <summary>Gets a value indicating whether the viewer sent it.</summary>
    public bool Mine { get; init; }

    /// <summary>Gets the text, which may be empty when there are files.</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>Gets when it was sent.</summary>
    public DateTimeOffset Time { get; init; }

    /// <summary>Gets a value indicating whether the viewer reported it.</summary>
    public bool Reported { get; init; }

    /// <summary>Gets the files.</summary>
    public IReadOnlyList<MessageFileRow> Files { get; init; } = [];
}
