namespace Markwardt.Portal.Tests;

/// <summary>
/// Values the tests share.
/// </summary>
internal static class Make
{
    public static PortalConfig Config(string folder = "/tmp/unused")
        => new() { Domain = "example.test", DataFolder = folder, UnitFolder = Path.Combine(folder, "units") };

    public static PortalManifest Manifest(string id = "notes", params string[] permissions)
        => new() { Id = id, Name = id, Permissions = [.. permissions.Select(permission => new ManifestPermission { Id = permission, Name = permission })] };

    public static AppRecord App(string id = "notes", string version = "1.0.0")
        => new() { Manifest = Manifest(id), Repository = "owner/name", Subdomain = id, Version = version };

    public static ModuleInfo Module(PortalManifest? manifest = null, string library = "1.0.0")
        => new() { Manifest = manifest ?? Manifest(), AssemblyName = "Notes", Library = Version.Parse(library) };

    public static User User(string id = "u1", string? password = "hash")
        => new() { Id = id, Email = $"{id}@example.test", PasswordHash = password };
}
