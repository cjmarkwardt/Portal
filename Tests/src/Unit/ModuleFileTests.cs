namespace Markwardt.Portal.Tests.Unit;

public sealed class ModuleFileTests : IDisposable
{
    private readonly TempFolder folder = new();

    private readonly ModuleFile files = new();

    public void Dispose()
        => folder.Dispose();

    [Fact]
    public async Task AModuleSaysWhatItIsAndUnpacksOnce()
    {
        string file = await Write(await Published.Sample());

        ModuleInfo info = files.Read(file);
        string unpacked = await files.Unpack(file);

        Assert.Equal(("sample", "Sample"), (info.Manifest.Id, info.AssemblyName));
        Assert.Equal(typeof(IPortalModule).Assembly.GetName().Version, info.Library);
        foreach (string part in (string[])["lib/Sample.dll", "lib/Microsoft.Data.Sqlite.dll", "lib/runtimes/linux-x64/native/libe_sqlite3.so", "files/appsettings.json", "files/wwwroot/sample.css"])
        {
            Assert.True(File.Exists(Path.Combine(unpacked, part)), part);
        }

        // The portal's own are not packed.
        Assert.False(File.Exists(Path.Combine(unpacked, "lib", "Markwardt.Portal.Modules.dll")));
        Assert.Equal(unpacked, await files.Unpack(file));
    }

    [Fact]
    public async Task WhatIsNotAModuleIsRefused()
    {
        await Assert.ThrowsAsync<PortalException>(async () => files.Read(await Write([1, 2, 3])));
        Assert.Throws<PortalException>(() => files.Read(typeof(IPortalModule).Assembly.Location));
        Assert.Throws<PortalException>(() => files.Read(folder.File("missing.dll")));
    }

    [Fact]
    public async Task AModuleForAnotherWayOfRunningIsRefused()
    {
        byte[] module = await Published.Fixture();
        using (PEReader pe = new(new MemoryStream(module)))
        {
            MetadataReader metadata = pe.GetMetadataReader();
            ManifestResource protocol = metadata.ManifestResources.Select(metadata.GetManifestResource).Single(resource => metadata.GetString(resource.Name) == "portal/protocol");
            Assert.True(pe.PEHeaders.TryGetDirectoryOffset(pe.PEHeaders.CorHeader!.ResourcesDirectory, out int start));

            // Past the length of the resource is the version it holds.
            module[start + protocol.Offset + sizeof(int)] = (byte)'9';
        }

        string file = await Write(module);

        Assert.Contains("cannot run", Assert.Throws<PortalException>(() => files.Read(file)).Message);
    }

    private async Task<string> Write(byte[] content)
    {
        string file = folder.File("app.dll");
        await File.WriteAllBytesAsync(file, content);
        return file;
    }
}
