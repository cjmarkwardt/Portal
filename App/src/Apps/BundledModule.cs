namespace Markwardt.Portal;

/// <summary>
/// A module that comes with a release of the portal.
/// </summary>
internal sealed record BundledModule
{
    /// <summary>Gets the identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name to show.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the file of the release that is the module.</summary>
    public string Asset => $"{Id}.dll";
}
