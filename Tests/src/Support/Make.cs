namespace Markwardt.Portal.Tests;

/// <summary>
/// Values the tests share.
/// </summary>
internal static class Make
{
    public static PortalConfig Config(string folder = "/tmp/unused")
        => new() { Domain = "example.test", DataFolder = folder, RuntimeFolder = Path.Combine(folder, "run"), UnitFolder = Path.Combine(folder, "units") };

    public static PortalManifest Manifest(string id = "notes", params string[] permissions)
        => new() { Id = id, Name = id, Entry = "App.dll", Permissions = [.. permissions.Select(permission => new ManifestPermission { Id = permission, Name = permission })] };

    public static AppRecord App(string id = "notes", string version = "1.0.0")
        => new() { Manifest = Manifest(id), Repository = "owner/name", Subdomain = id, Version = version };

    public static User User(string id = "u1", string? password = "hash")
        => new() { Id = id, Email = $"{id}@example.test", PasswordHash = password };

    public static byte[] Zip(IReadOnlyDictionary<string, byte[]> files)
    {
        using MemoryStream stream = new();
        using (ZipArchive zip = new(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, byte[] content) in files)
            {
                using Stream entry = zip.CreateEntry(name).Open();
                entry.Write(content);
            }
        }

        return stream.ToArray();
    }
}
