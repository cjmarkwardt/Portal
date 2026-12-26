namespace Markwardt.Portal;

/// <summary>
/// What a module's assembly says about itself, read without running any of it.
/// </summary>
internal sealed record ModuleInfo
{
    /// <summary>Gets the manifest packed into the module.</summary>
    public required PortalManifest Manifest { get; init; }

    /// <summary>Gets the name of the assembly.</summary>
    public required string AssemblyName { get; init; }

    /// <summary>Gets the version of the module library it was built with, which is the oldest portal it runs in.</summary>
    public required Version Library { get; init; }
}
