namespace Markwardt.Portal;

/// <summary>
/// A kind of notice, of the portal or of a module.
/// </summary>
internal sealed record NoticeKind
{
    /// <summary>Gets the module it is of, empty for the portal.</summary>
    public required string Module { get; init; }

    /// <summary>Gets its identifier within the module.</summary>
    public required string Id { get; init; }

    /// <summary>Gets its name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets a value indicating whether it is on until turned off.</summary>
    public bool StartsOn { get; init; }
}
