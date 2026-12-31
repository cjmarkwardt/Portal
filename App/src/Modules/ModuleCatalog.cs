namespace Markwardt.Portal;

/// <summary>
/// The modules the portal comes with.
/// </summary>
internal interface IModuleCatalog
{
    /// <summary>Gets the modules.</summary>
    IReadOnlyList<BuiltInModule> Modules { get; }

    /// <summary>Finds a module.</summary>
    BuiltInModule? Find(string id);
}

/// <inheritdoc />
internal sealed class ModuleCatalog(IReadOnlyList<BuiltInModule> modules) : IModuleCatalog
{
    /// <inheritdoc />
    public IReadOnlyList<BuiltInModule> Modules => modules;

    /// <summary>Gets the names of the module assemblies the portal refers to.</summary>
    public static IReadOnlyList<string> Assemblies { get; } = ["Markwardt.Portal.Dev"];

    /// <summary>Reads the modules the portal refers to.</summary>
    public static ModuleCatalog BuiltIn()
        => new([.. Assemblies.Select(name => BuiltInModule.Read(Assembly.Load(new AssemblyName(name))))]);

    /// <inheritdoc />
    public BuiltInModule? Find(string id)
        => modules.FirstOrDefault(module => module.Id == id);
}
