namespace Markwardt.Portal;

/// <summary>
/// Makes the portal's services as one module sees them.
/// </summary>
internal interface IModulePortals
{
    /// <summary>Makes the services of a module, with the socket of its worker when it has one.</summary>
    IPortal Create(string id);
}

/// <inheritdoc />
internal sealed class ModulePortals(IModuleCatalog catalog, IModuleStates states, IAppFolders folders, IAppStore apps, IUserStore users, IAccessService access, IInviteService invites, INotices notices, INoticeStore noticeStore, IPortalAddresses addresses, IPortalUpdater updater, ISpaces spaces, IMaintenance maintenance, PortalConfig config) : IModulePortals
{
    /// <inheritdoc />
    public IPortal Create(string id)
    {
        BuiltInModule module = catalog.Find(id) ?? throw new InvalidOperationException($"The portal has no module '{id}'.");
        Directory.CreateDirectory(folders.Data(id));
        return new ModulePortal(module, folders.Data(id), module.Manifest.Worker is null ? null : folders.Socket(id), states.Of(id), apps, users, access, invites, notices, noticeStore, addresses, updater, spaces, maintenance, config);
    }
}


/// <inheritdoc cref="IPortal" />
internal sealed class ModulePortal(BuiltInModule module, string dataFolder, string? workerSocket, IModuleState state, IAppStore apps, IUserStore users, IAccessService access, IInviteService invites, INotices notices, INoticeStore noticeStore, IPortalAddresses addresses, IPortalUpdater updater, ISpaces folders, IMaintenance maintenance, PortalConfig config)
    : IPortal, IPortalUsers, IPortalInvites, IPortalSpaces, IPortalNotices, IPortalAddresses
{
    private string AppId => module.Id;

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
    public IPortalNotices Notices => this;

    /// <inheritdoc />
    public IPortalAddresses Addresses => this;

    /// <inheritdoc />
    public bool InMaintenance => maintenance.IsOn;

    /// <inheritdoc />
    public bool IsSettled => !updater.IsUnconfirmed;

    /// <inheritdoc />
    public CancellationToken Stopping => state.Stopping;

    /// <inheritdoc />
    public string Setting(string id)
        => module.Manifest.Settings.FirstOrDefault(setting => setting.Id == id) is { } declared
            ? state.Settings.GetValueOrDefault(id, declared.Default)
            : string.Empty;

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
    public Task Send(PortalNotice notice, IReadOnlyCollection<string> userIds, CancellationToken cancellation = default)
        => notices.Send(AppId, notice, userIds, cancellation: cancellation);

    /// <inheritdoc />
    public Task Withdraw(string? thing = null, string? scope = null, string? userId = null, string? kind = null, CancellationToken cancellation = default)
        => thing is null && scope is null
            ? throw new ArgumentException("Say which notices: of a thing or a scope.", nameof(thing))
            : noticeStore.Withdraw(AppId, thing, scope, userId, kind, cancellation);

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
            return Describe(await invites.Create(app.Id, options, cancellation), app.Subdomain, []);
        }
        catch (PortalException exception)
        {
            throw new ArgumentException(exception.Message, nameof(options), exception);
        }
    }

    /// <inheritdoc />
    async Task<IReadOnlyList<PortalInvite>> IPortalInvites.List(CancellationToken cancellation)
    {
        AppRecord app = await Record(cancellation);
        ILookup<string, string> joined = await invites.Joined(cancellation);
        return [.. (await invites.List(cancellation)).Where(invite => invite.AppId == AppId).Select(invite => Describe(invite, app.Subdomain, [.. joined[invite.Id]]))];
    }

    /// <inheritdoc />
    public Task Revoke(string id, CancellationToken cancellation = default)
        => invites.Revoke(id, AppId, cancellation);

    private PortalInvite Describe(Invite invite, string subdomain, IReadOnlyList<string> joined)
        => new()
        {
            Id = invite.Id,
            Url = invites.Url(invite, subdomain),
            UsesLeft = invite.UsesLeft,
            Expires = invite.Expires,
            AllowsSignUp = invite.AllowsSignUp,
            Joined = joined,
        };

    private async Task<AppRecord> Record(CancellationToken cancellation)
        => await apps.Find(AppId, cancellation) ?? throw new InvalidOperationException($"The portal has no module '{AppId}'.");
}
