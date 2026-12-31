namespace Markwardt.Portal;

/// <summary>
/// Who asks for something the portal answers on every host under its reserved path.
/// </summary>
internal sealed record PortalCaller
{
    /// <summary>Gets the signed-in user, or <see langword="null" /> for a visitor and for local administration.</summary>
    public User? User { get; init; }

    /// <summary>Gets what the caller may do.</summary>
    public Access Access { get; init; } = new();

    /// <summary>Gets the origin of the host asked, which a change has to come from.</summary>
    public required string Origin { get; init; }

    /// <summary>Gets a value indicating whether the host is a module's rather than the portal's.</summary>
    public bool OnModule { get; init; }

    /// <summary>Gets a value indicating whether this is local administration.</summary>
    public bool IsLocal { get; init; }
}
