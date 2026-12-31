namespace Markwardt.Portal.Modules;

/// <summary>
/// Stand-ins for the portal's services while an app runs by itself: one user.
/// </summary>
internal sealed class StandalonePortal(PortalEnvironment environment) : IPortal, IPortalUsers, IPortalInvites, IPortalSpaces, IPortalSessions, IPortalAddresses
{
    private readonly byte[] key = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
    private readonly ConcurrentDictionary<string, PortalInvite> invites = new();

    public IPortalUsers Users => this;

    public string DataFolder => environment.DataFolder;

    public IPortalInvites Invites => this;

    public string? WorkerSocket => environment.WorkerSocket;

    public IPortalSpaces Spaces => this;

    public IPortalSessions Sessions => this;

    public IPortalAddresses Addresses => this;

    public bool InMaintenance => false;

    public bool IsSettled => true;

    public Task<string?> Folder(string group, string? item = null, CancellationToken cancellation = default)
    {
        string folder = item is null ? Path.Combine(environment.DataFolder, "spaces", group) : Path.Combine(environment.DataFolder, "spaces", group, item);
        Directory.CreateDirectory(folder);
        return Task.FromResult<string?>(folder);
    }

    public Task CheckRoom(string group, string? item = null, CancellationToken cancellation = default)
        => Task.CompletedTask;

    public Task<IReadOnlyList<string>> Items(string group, CancellationToken cancellation = default)
    {
        string folder = Path.Combine(environment.DataFolder, "spaces", group);
        return Task.FromResult<IReadOnlyList<string>>(Directory.Exists(folder) ? [.. Directory.GetDirectories(folder).Select(path => Path.GetFileName(path))] : []);
    }

    public Task<string?> Warning(string group, string? other = null, string? item = null, CancellationToken cancellation = default)
        => Task.FromResult<string?>(null);

    public Task<bool> IsSignedIn(string sessionId, CancellationToken cancellation = default)
        => Task.FromResult(true);

    public string Hash(System.Net.IPAddress address)
    {
        System.Net.IPAddress counted = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        byte[] bytes = counted.GetAddressBytes();
        return Convert.ToHexStringLower(System.Security.Cryptography.HMACSHA256.HashData(key, bytes.AsSpan(0, bytes.Length == 16 ? 8 : bytes.Length)));
    }

    public Task<PortalInvite> Create(PortalInviteOptions options, CancellationToken cancellation = default)
    {
        string id = Guid.NewGuid().ToString("N");
        PortalInvite invite = new() { Id = id, Url = $"http://localhost/invite?code={id}", UsesLeft = options.Uses, Expires = options.Expires, AllowsSignUp = options.AllowsSignUp };
        invites[id] = invite;
        return Task.FromResult(invite);
    }

    Task<IReadOnlyList<PortalInvite>> IPortalInvites.List(CancellationToken cancellation)
        => Task.FromResult<IReadOnlyList<PortalInvite>>([.. invites.Values]);

    public Task Revoke(string id, CancellationToken cancellation = default)
    {
        invites.TryRemove(id, out _);
        return Task.CompletedTask;
    }

    public Task<PortalAppDetails> App(CancellationToken cancellation = default)
        => Task.FromResult(new PortalAppDetails { Id = environment.AppId, Name = environment.AppName, Url = "http://localhost", PortalUrl = "http://localhost" });

    public Task<IReadOnlyList<PortalUser>> List(CancellationToken cancellation = default)
        => Task.FromResult<IReadOnlyList<PortalUser>>(environment.DevelopmentUser is { } user ? [user] : []);

    public Task<PortalUser?> Get(string id, CancellationToken cancellation = default)
        => Task.FromResult(environment.DevelopmentUser is { } user && user.Id == id ? user : null);
}
