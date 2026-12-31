namespace Markwardt.Portal.Api;

/// <summary>A notice as listed.</summary>
public sealed record NoticeRow
{
    /// <summary>Gets the identifier.</summary>
    public required long Id { get; init; }

    /// <summary>Gets the title.</summary>
    public required string Title { get; init; }

    /// <summary>Gets the text.</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>Gets where it leads: an address, or the query of a dialog of the portal, starting with <c>?</c>.</summary>
    public required string Url { get; init; }

    /// <summary>Gets when it was told.</summary>
    public required DateTimeOffset Time { get; init; }

    /// <summary>Gets a value indicating whether it was read.</summary>
    public bool IsRead { get; init; }
}
