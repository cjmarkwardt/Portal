namespace Markwardt.Portal;

/// <summary>
/// Makes the portal's services as one module sees them.
/// </summary>
internal interface IModulePortals
{
    /// <summary>Makes the services of a module, with the socket of its worker when it has one.</summary>
    IPortal Create(string id, string dataFolder, string? workerSocket = null);
}

/// <inheritdoc />
internal sealed class ModulePortals(IAppStore apps, IUserStore users, IAccessService access, IInviteService invites, ISessionStore sessions, IPortalAddresses addresses, IPortalUpdater updater, ISpaces spaces, IMaintenance maintenance, PortalConfig config) : IModulePortals
{
    /// <inheritdoc />
    public IPortal Create(string id, string dataFolder, string? workerSocket = null)
        => new ModulePortal(id, dataFolder, workerSocket, apps, users, access, invites, sessions, addresses, updater, spaces, maintenance, config);
}

/// <inheritdoc cref="IPortal" />
internal sealed class ModulePortal(string id, string dataFolder, string? workerSocket, IAppStore apps, IUserStore users, IAccessService access, IInviteService invites, ISessionStore sessions, IPortalAddresses addresses, IPortalUpdater updater, ISpaces folders, IMaintenance maintenance, PortalConfig config)
    : IPortal, IPortalUsers, IPortalInvites, IPortalSpaces, IPortalSessions, IPortalAddresses
{
    private string AppId => id;

    /// <inheritdoc />
    public IPortalUsers Users => this;

    /// <inheritdoc />
    public string DataFolder => dataFolder;

    /// <inheritdoc />
    public IPortalInvites Invites => this;

    /// <inheritdoc />
    public string? WorkerSocket => workerSocket;

    /// <inheritdoc />
    public IPortalSpaces Spaces => this;

    /// <inheritdoc />
    public IPortalSessions Sessions => this;

    /// <inheritdoc />
    public IPortalAddresses Addresses => this;

    /// <inheritdoc />
    public bool InMaintenance => maintenance.IsOn;

    /// <inheritdoc />
    public bool IsSettled => !updater.IsUnconfirmed;

    /// <inheritdoc />
    public Task<string?> Folder(string group, string? item = null, CancellationToken cancellation = default)
        => Task.FromResult(folders.Folder(new SpaceKey(AppId, group, item ?? string.Empty)));

    /// <inheritdoc />
    public Task CheckRoom(string group, string? item = null, CancellationToken cancellation = default)
    {
        folders.CheckRoom(new SpaceKey(AppId, group, item ?? string.Empty));
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> Items(string group, CancellationToken cancellation = default)
        => folders.Items(AppId, group, cancellation);

    /// <inheritdoc />
    public Task<string?> Warning(string group, string? other = null, string? item = null, CancellationToken cancellation = default)
        => Task.FromResult(folders.Warning(new SpaceKey(AppId, group, item ?? string.Empty), other is null ? null : new SpaceKey(AppId, other, item ?? string.Empty)));

    /// <inheritdoc />
    public Task<bool> IsSignedIn(string sessionId, CancellationToken cancellation = default)
        => sessions.IsSignedIn(sessionId, cancellation);

    /// <inheritdoc />
    public string Hash(IPAddress address)
        => addresses.Hash(address);

    /// <inheritdoc />
    public async Task<PortalAppDetails> App(CancellationToken cancellation = default)
    {
        AppRecord app = await Record(cancellation);
        return new PortalAppDetails { Id = app.Id, Name = app.Manifest.Name, Url = config.Url(app.Subdomain), PortalUrl = config.PortalUrl };
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PortalUser>> List(CancellationToken cancellation = default)
    {
        AppRecord app = await Record(cancellation);
        List<PortalUser> found = [];
        foreach (User user in (await users.List(cancellation)).Where(user => user.IsActive))
        {
            found.Add((await access.For(user.Id, cancellation)).Describe(user, app.Manifest));
        }

        return found;
    }

    /// <inheritdoc />
    public async Task<PortalUser?> Get(string id, CancellationToken cancellation = default)
    {
        AppRecord app = await Record(cancellation);

        // A disabled account is still shown by its name; it is described as having no roles.
        return await users.Find(id, cancellation) is { } user
            ? (await access.For(user.Id, cancellation)).Describe(user, app.Manifest)
            : null;
    }

    /// <inheritdoc />
    public async Task<PortalInvite> Create(PortalInviteOptions options, CancellationToken cancellation = default)
    {
        AppRecord app = await Record(cancellation);
        try
        {
            return Describe(await invites.Create(app.Id, options, cancellation), []);
        }
        catch (PortalException exception)
        {
            throw new ArgumentException(exception.Message, nameof(options), exception);
        }
    }

    /// <inheritdoc />
    async Task<IReadOnlyList<PortalInvite>> IPortalInvites.List(CancellationToken cancellation)
    {
        ILookup<string, string> joined = await invites.Joined(cancellation);
        return [.. (await invites.List(cancellation)).Where(invite => invite.AppId == id).Select(invite => Describe(invite, [.. joined[invite.Id]]))];
    }

    /// <inheritdoc />
    public Task Revoke(string id, CancellationToken cancellation = default)
        => invites.Revoke(id, AppId, cancellation);

    private PortalInvite Describe(Invite invite, IReadOnlyList<string> joined)
        => new()
        {
            Id = invite.Id,
            Url = invites.Url(invite),
            UsesLeft = invite.UsesLeft,
            Expires = invite.Expires,
            AllowsSignUp = invite.AllowsSignUp,
            Joined = joined,
        };

    private async Task<AppRecord> Record(CancellationToken cancellation)
        => await apps.Find(id, cancellation) ?? throw new InvalidOperationException($"The portal has no module '{id}'.");
}
