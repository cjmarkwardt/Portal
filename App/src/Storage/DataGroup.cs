namespace Markwardt.Portal;

/// <summary>
/// A kind of large data, of the portal or of a module.
/// </summary>
internal sealed record DataGroup
{
    /// <summary>Gets the module, or the portal's own name.</summary>
    public required string App { get; init; }

    /// <summary>Gets the identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name of the module or the portal.</summary>
    public required string AppName { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets a value indicating whether it has no Space until an admin gives it one.</summary>
    public bool IsOptional { get; init; }
}
