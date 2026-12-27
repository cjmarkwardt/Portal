namespace Markwardt.Portal;

/// <summary>
/// The single assembly a module comes as, with everything it needs packed into it.
/// </summary>
internal interface IModuleFile
{
    /// <summary>Reads what the module says about itself.</summary>
    /// <exception cref="PortalException">The file is not a module this portal can run.</exception>
    ModuleInfo Read(string file);

    /// <summary>Unpacks a module beside its file, unless that was done before, and returns the folder.</summary>
    Task<string> Unpack(string file, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class ModuleFile : IModuleFile
{
    private readonly string prefix = "portal/";

    private readonly long largest = 1024L * 1024 * 1024;

    /// <inheritdoc />
    public ModuleInfo Read(string file)
    {
        try
        {
            using FileStream stream = File.OpenRead(file);
            using PEReader pe = new(stream);
            MetadataReader metadata = pe.GetMetadataReader();
            Dictionary<string, byte[]> packed = Resources(pe, name => name is "protocol" || name == $"files/{PortalProtocol.ManifestFile}");
            if (!packed.TryGetValue("protocol", out byte[]? protocol) || !packed.TryGetValue($"files/{PortalProtocol.ManifestFile}", out byte[]? manifest))
            {
                throw new PortalException($"It is not a module with a {PortalProtocol.ManifestFile}: publish the project, which packs it.");
            }

            if (!int.TryParse(Encoding.UTF8.GetString(protocol).Trim().TrimStart('\uFEFF'), CultureInfo.InvariantCulture, out int version)
                || version < PortalProtocol.MinimumVersion || version > PortalProtocol.Version)
            {
                throw new PortalException("It was built with a module library this portal cannot run.");
            }

            Dictionary<string, Version> references = metadata.AssemblyReferences
                .Select(metadata.GetAssemblyReference)
                .DistinctBy(reference => metadata.GetString(reference.Name))
                .ToDictionary(reference => metadata.GetString(reference.Name), reference => reference.Version);
            if (!references.TryGetValue(typeof(IPortalModule).Assembly.GetName().Name!, out Version? library))
            {
                throw new PortalException("It does not use the module library.");
            }

            // A module runs on the .NET of the portal, so one that needs a newer one is refused before anything is replaced.
            if (references.TryGetValue("System.Runtime", out Version? runtime) && runtime.Major > System.Environment.Version.Major)
            {
                throw new PortalException($"It needs .NET {runtime.Major}, which this machine does not run the portal on.");
            }

            return new ModuleInfo
            {
                Manifest = PortalManifest.Parse(Encoding.UTF8.GetString(manifest).TrimStart('\uFEFF')),
                AssemblyName = metadata.GetString(metadata.GetAssemblyDefinition().Name),
                Library = library,
            };
        }
        catch (Exception exception) when (exception is BadImageFormatException or InvalidOperationException or ArgumentException or IOException or FormatException)
        {
            throw new PortalException($"The module could not be read: {exception.Message}", exception);
        }
    }

    /// <inheritdoc />
    public async Task<string> Unpack(string file, CancellationToken cancellation = default)
    {
        ModuleInfo info = Read(file);
        string hash;
        await using (FileStream stream = File.OpenRead(file))
        {
            hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellation))[..16];
        }

        // Named after the content, so that a different file under the same name never meets what was loaded from this one.
        string target = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file))!, $"unpacked-{hash}");
        if (Directory.Exists(target))
        {
            return target;
        }

        string working = $"{target}.{Guid.NewGuid():N}";
        try
        {
            Directory.CreateDirectory(Path.Combine(working, "files", "wwwroot"));
            Directory.CreateDirectory(Path.Combine(working, "lib"));
            foreach ((string name, byte[] content) in ReadResources(file))
            {
                string relative = name.Replace('\\', '/');
                if (relative.StartsWith("wwwroot/", StringComparison.Ordinal))
                {
                    relative = $"files/{relative}";
                }

                if (relative.StartsWith("files/", StringComparison.Ordinal) || relative.StartsWith("lib/", StringComparison.Ordinal) || relative.StartsWith("worker/", StringComparison.Ordinal))
                {
                    await Write(working, relative, content, cancellation);
                }
            }

            File.Copy(file, Path.Combine(working, "lib", $"{info.AssemblyName}.dll"), true);
            try
            {
                Directory.Move(working, target);
            }
            catch (IOException) when (Directory.Exists(target))
            {
                // Unpacked by somebody else in the meantime.
            }

            return target;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new PortalException($"The module could not be unpacked: {exception.Message}", exception);
        }
        finally
        {
            if (Directory.Exists(working))
            {
                Directory.Delete(working, true);
            }
        }
    }

    private Dictionary<string, byte[]> ReadResources(string file)
    {
        using FileStream stream = File.OpenRead(file);
        using PEReader pe = new(stream);
        return Resources(pe, _ => true);
    }

    private Dictionary<string, byte[]> Resources(PEReader pe, Func<string, bool> wanted)
    {
        Dictionary<string, byte[]> found = [];
        MetadataReader metadata = pe.GetMetadataReader();
        if (pe.PEHeaders.CorHeader is not { } header || header.ResourcesDirectory.Size == 0)
        {
            return found;
        }

        PEMemoryBlock block = pe.GetSectionData(header.ResourcesDirectory.RelativeVirtualAddress);
        long total = 0;
        foreach (ManifestResource resource in metadata.ManifestResources.Select(metadata.GetManifestResource))
        {
            // Names of nested files may carry the separators of the machine that packed them.
            string name = metadata.GetString(resource.Name).Replace('\\', '/');
            if (!resource.Implementation.IsNil || !name.StartsWith(prefix, StringComparison.Ordinal) || !wanted(name[prefix.Length..]))
            {
                continue;
            }

            BlobReader reader = block.GetReader();
            reader.Offset = checked((int)resource.Offset);
            int length = reader.ReadInt32();
            total += length;
            if (total > largest)
            {
                throw new PortalException("The module is too large.");
            }

            found[name[prefix.Length..]] = reader.ReadBytes(length);
        }

        return found;
    }

    private async Task Write(string folder, string relative, byte[] content, CancellationToken cancellation)
    {
        string path = Path.GetFullPath(Path.Combine(folder, relative));
        if (!path.StartsWith(Path.GetFullPath(folder) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new PortalException("The module would write outside its folder.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, content, cancellation);
    }
}
