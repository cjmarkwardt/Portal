namespace Markwardt.Portal;

/// <summary>
/// Writes a module's worker, which is packed into its assembly, to where it runs from.
/// </summary>
internal interface IModuleFiles
{
    /// <summary>Writes the files of this build of the module, once.</summary>
    /// <param name="module">The module.</param>
    /// <param name="folder">Where the module's builds are kept.</param>
    /// <param name="cancellation">Cancels the writing.</param>
    /// <returns>The folder of the worker.</returns>
    /// <exception cref="PortalException">The files could not be written.</exception>
    Task<string> Extract(BuiltInModule module, string folder, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class ModuleFiles(PortalInstallation installation) : IModuleFiles
{
    /// <summary>Gets what the names of the packed files start with.</summary>
    public static string Prefix { get; } = "portal/worker/";

    /// <inheritdoc />
    public async Task<string> Extract(BuiltInModule module, string folder, CancellationToken cancellation = default)
    {
        // The version names the folder for people; the build's own identifier keeps two builds of a version apart.
        string target = Path.Combine(folder, $"{installation.Version}-{module.Assembly.ManifestModule.ModuleVersionId.ToString("N")[..8]}");
        string worker = Path.Combine(target, "worker");
        if (Directory.Exists(target))
        {
            return worker;
        }

        string working = $"{target}.{Guid.NewGuid():N}";
        try
        {
            Directory.CreateDirectory(Path.Combine(working, "worker"));
            foreach (string resource in module.Assembly.GetManifestResourceNames().Where(name => name.StartsWith(Prefix, StringComparison.Ordinal)))
            {
                // Names of nested files may carry the separators of the machine that built the module.
                string relative = resource[Prefix.Length..].Replace('\\', '/');
                string path = Path.GetFullPath(Path.Combine(working, "worker", relative));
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

            return worker;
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
