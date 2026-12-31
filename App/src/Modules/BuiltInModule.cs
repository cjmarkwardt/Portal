namespace Markwardt.Portal;

/// <summary>
/// A module the portal comes with.
/// </summary>
internal sealed record BuiltInModule
{
    /// <summary>Gets the module.</summary>
    public required IPortalModule Instance { get; init; }

    /// <summary>Gets what the module says about itself.</summary>
    public PortalManifest Manifest => Instance.Manifest;

    /// <summary>Gets the module's permanent identifier.</summary>
    public string Id => Manifest.Id;

    /// <summary>Gets the assembly the module is in.</summary>
    public Assembly Assembly => Instance.GetType().Assembly;

    /// <summary>Makes the module of an assembly.</summary>
    /// <param name="assembly">The assembly.</param>
    /// <returns>The module.</returns>
    /// <exception cref="PortalException">The assembly does not hold exactly one module.</exception>
    /// <exception cref="FormatException">The module's manifest does not make sense.</exception>
    public static BuiltInModule Read(Assembly assembly)
    {
        Type[] found = [.. assembly.GetTypes().Where(type => type is { IsAbstract: false, IsClass: true } && typeof(IPortalModule).IsAssignableFrom(type))];
        if (found.Length != 1)
        {
            throw new PortalException($"{assembly.GetName().Name} needs exactly one class implementing {nameof(IPortalModule)}.");
        }

        IPortalModule instance = (IPortalModule)Activator.CreateInstance(found[0], nonPublic: true)!;
        instance.Manifest.Validate();
        return new BuiltInModule { Instance = instance };
    }
}
