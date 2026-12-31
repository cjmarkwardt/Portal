namespace Markwardt.Portal;

/// <summary>
/// A module the portal comes with.
/// </summary>
internal sealed record BuiltInModule
{
    /// <summary>Gets the manifest packed into the module.</summary>
    public required PortalManifest Manifest { get; init; }

    /// <summary>Gets the class that is the module.</summary>
    public required Type Type { get; init; }

    /// <summary>Gets the identifier.</summary>
    public string Id => Manifest.Id;

    /// <summary>Gets the assembly of the module, which its files are packed into.</summary>
    public Assembly Assembly => Type.Assembly;

    /// <summary>Reads the module of an assembly.</summary>
    /// <param name="assembly">An assembly with one module and its manifest packed into it.</param>
    /// <returns>The module.</returns>
    /// <exception cref="PortalException">The assembly is not a module.</exception>
    public static BuiltInModule Read(Assembly assembly)
    {
        Type[] found = [.. assembly.GetTypes().Where(type => type is { IsAbstract: false, IsClass: true } && typeof(IPortalModule).IsAssignableFrom(type))];
        using Stream? manifest = assembly.GetManifestResourceStream($"{ModuleFiles.Prefix}files/{PortalProtocol.ManifestFile}");
        if (found.Length != 1 || manifest is null)
        {
            throw new PortalException($"{assembly.GetName().Name} needs exactly one class implementing {nameof(IPortalModule)} and a {PortalProtocol.ManifestFile} packed into it.");
        }

        using StreamReader reader = new(manifest);
        return new BuiltInModule { Type = found[0], Manifest = PortalManifest.Parse(reader.ReadToEnd()) };
    }
}
