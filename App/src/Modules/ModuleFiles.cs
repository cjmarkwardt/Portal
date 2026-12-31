namespace Markwardt.Portal;

/// <summary>
/// Puts the files packed into a module where they can be served and run from.
/// </summary>
internal interface IModuleFiles
{
    /// <summary>Writes a module's files into a folder, unless that was done before, and returns where they are.</summary>
    /// <param name="module">The module.</param>
    /// <param name="folder">The folder that gets one of its own for each build of the module.</param>
    /// <param name="cancellation">Cancels the writing.</param>
    /// <exception cref="PortalException">They could not be written.</exception>
    Task<LoadedModule> Extract(BuiltInModule module, string folder, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class ModuleFiles(PortalInstallation installation) : IModuleFiles
{
    /// <summary>Gets what starts the name of everything a module has packed.</summary>
    public static string Prefix { get; } = "portal/";

    /// <inheritdoc />
    public async Task<LoadedModule> Extract(BuiltInModule module, string folder, CancellationToken cancellation = default)
    {
        // The version names the folder for people; the build's own identifier keeps two builds of a version apart.
        string target = Path.Combine(folder, $"{installation.Version}-{module.Assembly.ManifestModule.ModuleVersionId.ToString("N")[..8]}");
        LoadedModule loaded = new() { Module = module, Folder = target };
        if (Directory.Exists(target))
        {
            return loaded;
        }

        string working = $"{target}.{Guid.NewGuid():N}";
        try
        {
            Directory.CreateDirectory(Path.Combine(working, "files", "wwwroot"));
            Directory.CreateDirectory(Path.Combine(working, "worker"));
            foreach (string resource in module.Assembly.GetManifestResourceNames().Where(name => name.StartsWith(Prefix, StringComparison.Ordinal)))
            {
                // Names of nested files may carry the separators of the machine that built the module.
                string relative = resource[Prefix.Length..].Replace('\\', '/');
                if (relative.StartsWith("wwwroot/", StringComparison.Ordinal))
                {
                    relative = $"files/{relative}";
                }

                string path = Path.GetFullPath(Path.Combine(working, relative));
                if (!path.StartsWith(Path.GetFullPath(working) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                {
                    throw new PortalException("The module would write outside its folder.");
                }

                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await using Stream content = module.Assembly.GetManifestResourceStream(resource)!;
                await using FileStream file = File.Create(path);
                await content.CopyToAsync(file, cancellation);
            }

            try
            {
                Directory.Move(working, target);
            }
            catch (IOException) when (Directory.Exists(target))
            {
                // Written by somebody else in the meantime.
            }

            return loaded;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new PortalException($"The module's files could not be written: {exception.Message}", exception);
        }
        finally
        {
            if (Directory.Exists(working))
            {
                Directory.Delete(working, true);
            }
        }
    }
}
