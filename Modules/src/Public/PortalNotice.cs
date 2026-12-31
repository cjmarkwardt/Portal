namespace Markwardt.Portal.Modules;

/// <summary>
/// Something a module tells its users. A user has one unread notice of each thing: a newer one replaces it, on their
/// devices too.
/// </summary>
public sealed record PortalNotice
{
    /// <summary>Gets the identifier of its kind in the manifest.</summary>
    public required string Kind { get; init; }

    /// <summary>Gets what it is about, such as <c>change:ID</c>. None is added for what a user has on screen.</summary>
    public required string Thing { get; init; }

    /// <summary>Gets the title, in plain text.</summary>
    public required string Title { get; init; }

    /// <summary>Gets the text, in plain text.</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>Gets where opening it leads, within the module's address, without a leading slash.</summary>
    public required string Path { get; init; }

    /// <summary>Gets what it belongs to, so that it can be withdrawn with all else of that.</summary>
    public string Scope { get; init; } = string.Empty;

    /// <summary>Gets the accounts it names, the deletion of any of which removes it.</summary>
    public IReadOnlyList<string> Names { get; init; } = [];

    /// <summary>Gets a value indicating whether the user asked for it, as by following, so that it is sent even where its kind is off.</summary>
    public bool IsAsked { get; init; }
}
