namespace Markwardt.Portal;

/// <summary>
/// The assemblies and native libraries of one module, kept apart from those of the portal and of other modules.
/// It is never unloaded: a new version of a module takes effect when the portal restarts.
/// </summary>
internal sealed class ModuleContext : AssemblyLoadContext
{
    private readonly Dictionary<string, string> managed = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> native = new(StringComparer.OrdinalIgnoreCase);

    // The assemblies of .NET and ASP.NET Core, among those the portal runs with.
    private readonly Dictionary<string, string> runtime = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? string.Empty)
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Where(path => path.Contains("Microsoft.NETCore.App", StringComparison.Ordinal) || path.Contains("Microsoft.AspNetCore.App", StringComparison.Ordinal))
        .DistinctBy(path => Path.GetFileNameWithoutExtension(path), StringComparer.OrdinalIgnoreCase)
        .ToDictionary(path => Path.GetFileNameWithoutExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Initializes a new instance of the <see cref="ModuleContext" /> class.
    /// </summary>
    /// <param name="id">The identifier of the module.</param>
    /// <param name="folder">The folder of the unpacked libraries.</param>
    public ModuleContext(string id, string folder)
        : base($"module-{id}")
    {
        Id = id;

        // Ordered so that the build for this platform wins over the general one.
        foreach (string path in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).OrderBy(path => Rank(Path.GetRelativePath(folder, path))))
        {
            string[] parts = Path.GetRelativePath(folder, path).Split(Path.DirectorySeparatorChar);
            if (path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                string culture = parts.Length == 2 ? parts[0] : string.Empty;
                managed[$"{culture}/{Path.GetFileNameWithoutExtension(path)}"] = path;
            }
            else
            {
                native[Path.GetFileName(path)] = path;
            }
        }
    }

    /// <summary>Gets the identifier of the module.</summary>
    public string Id { get; }

    /// <inheritdoc />
    protected override Assembly? Load(AssemblyName assemblyName)
    {
        // The module library is where the module and the portal meet, so there is only the portal's.
        if (assemblyName.Name == typeof(IPortalModule).Assembly.GetName().Name || IsOfRuntime(assemblyName))
        {
            return null;
        }

        return managed.TryGetValue($"{assemblyName.CultureName}/{assemblyName.Name}", out string? path) ? LoadFromAssemblyPath(path) : null;
    }

    /// <inheritdoc />
    protected override nint LoadUnmanagedDll(string unmanagedDllName)
    {
        foreach (string name in (string[])[unmanagedDllName, $"{unmanagedDllName}.so", $"lib{unmanagedDllName}.so", $"lib{unmanagedDllName}"])
        {
            if (native.TryGetValue(name, out string? path))
            {
                return LoadUnmanagedDllFromPath(path);
            }
        }

        return 0;
    }

    private int Rank(string relative)
    {
        string[] parts = relative.Split(Path.DirectorySeparatorChar);
        return parts is ["runtimes", var platform, ..] ? platform switch { "linux-x64" => 3, "linux" => 2, _ => 1 } : 0;
    }

    // .NET and ASP.NET Core are shared, unless a module brings a newer version of one of their assemblies.
    private bool IsOfRuntime(AssemblyName assemblyName)
        => runtime.TryGetValue(assemblyName.Name!, out string? path)
            && (assemblyName.Version is null || System.Reflection.AssemblyName.GetAssemblyName(path).Version >= assemblyName.Version);
}
