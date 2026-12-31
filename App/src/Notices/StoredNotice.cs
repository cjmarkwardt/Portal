namespace Markwardt.Portal;

/// <summary>
/// A notice of an account.
/// </summary>
internal sealed record StoredNotice
{
    /// <summary>Gets the identifier, which is zero until it is kept.</summary>
    public long Id { get; init; }

    /// <summary>Gets whose it is.</summary>
    public required string UserId { get; init; }

    /// <summary>Gets the module it is of, empty for the portal.</summary>
    public required string Module { get; init; }

    /// <summary>Gets its kind.</summary>
    public required string Kind { get; init; }

    /// <summary>Gets what it is about.</summary>
    public required string Thing { get; init; }

    /// <summary>Gets what it belongs to.</summary>
    public string Scope { get; init; } = string.Empty;

    /// <summary>Gets the title.</summary>
    public required string Title { get; init; }

    /// <summary>Gets the text.</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>Gets where it leads, within its module's address or the portal's.</summary>
    public required string Path { get; init; }

    /// <summary>Gets the accounts it names.</summary>
    public IReadOnlyList<string> Names { get; init; } = [];

    /// <summary>Gets when it was told.</summary>
    public DateTimeOffset Time { get; init; }

    /// <summary>Gets a value indicating whether it was read.</summary>
    public bool IsRead { get; init; }
}
