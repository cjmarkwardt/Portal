namespace Markwardt.Portal;

/// <summary>
/// The files of the portal's web app, which the build packs into the portal's own assembly.
/// </summary>
internal interface IClientFiles : IFileProvider;

/// <inheritdoc />
internal sealed class ClientFiles : IClientFiles
{
    private readonly string prefix = "client/";

    private readonly Assembly assembly = typeof(ClientFiles).Assembly;

    private readonly Dictionary<string, string> names;

    // What is inside the assembly changes only with the file that holds it, which in a single file is the executable.
    private readonly DateTimeOffset written = File.GetLastWriteTimeUtc(
        Path.Combine(AppContext.BaseDirectory, "Markwardt.Portal.dll") is var library && File.Exists(library) ? library : Environment.ProcessPath!);

    /// <summary>
    /// Initializes a new instance of the <see cref="ClientFiles" /> class.
    /// </summary>
    public ClientFiles()
        => names = assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(prefix, StringComparison.Ordinal))
            .ToDictionary(name => name[prefix.Length..].Replace('\\', '/'), StringComparer.Ordinal);

    /// <inheritdoc />
    public IDirectoryContents GetDirectoryContents(string subpath)
        => NotFoundDirectoryContents.Singleton;

    /// <inheritdoc />
    public IFileInfo GetFileInfo(string subpath)
    {
        string path = subpath.TrimStart('/');
        return names.TryGetValue(path, out string? name) ? new Packed(assembly, name, Path.GetFileName(path), written) : new NotFoundFileInfo(path);
    }

    /// <inheritdoc />
    public IChangeToken Watch(string filter)
        => NullChangeToken.Singleton;

    private sealed class Packed(Assembly assembly, string resource, string name, DateTimeOffset written) : IFileInfo
    {
        public bool Exists => true;

        public long Length
        {
            get
            {
                using Stream stream = CreateReadStream();
                return stream.Length;
            }
        }

        public string? PhysicalPath => null;

        public string Name => name;

        public DateTimeOffset LastModified => written;

        public bool IsDirectory => false;

        public Stream CreateReadStream()
            => assembly.GetManifestResourceStream(resource)!;
    }
}
