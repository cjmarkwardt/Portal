namespace Markwardt.Portal;

/// <summary>
/// A module whose assembly is loaded.
/// </summary>
internal sealed record LoadedModule
{
    /// <summary>Gets the context its assemblies are in.</summary>
    public required ModuleContext Context { get; init; }

    /// <summary>Gets the assembly of the module.</summary>
    public required Assembly Assembly { get; init; }

    /// <summary>Gets the class that is the module.</summary>
    public required Type Type { get; init; }

    /// <summary>Gets the folder of its files, such as settings and static files.</summary>
    public required string Files { get; init; }

    /// <summary>Gets the folder of its worker's program, when it has one.</summary>
    public required string Worker { get; init; }
}
