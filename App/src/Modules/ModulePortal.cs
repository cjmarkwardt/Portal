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
internal sealed class ModulePortals(IAppStore apps, IUserStore users, IAccessService access, IMailService mail, IInviteService invites, PortalConfig config) : IModulePortals
{
    /// <inheritdoc />
    public IPortal Create(string id, string dataFolder, string? workerSocket = null)
        => new ModulePortal(id, dataFolder, workerSocket, apps, users, access, mail, invites, config);
}

/// <inheritdoc cref="IPortal" />
internal sealed class ModulePortal(string id, string dataFolder, string? workerSocket, IAppStore apps, IUserStore users, IAccessService access, IMailService mail, IInviteService invites, PortalConfig config)
    : IPortal, IPortalUsers, IPortalMail, IPortalInvites
{
    private string AppId => id;

    /// <inheritdoc />
    public IPortalUsers Users => this;

    /// <inheritdoc />
    public IPortalMail Mail => this;

    /// <inheritdoc />
    public string DataFolder => dataFolder;

    /// <inheritdoc />
    public IPortalInvites Invites => this;

    /// <inheritdoc />
    public string? WorkerSocket => workerSocket;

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
        return await users.Find(id, cancellation) is { IsActive: true } user
            ? (await access.For(user.Id, cancellation)).Describe(user, app.Manifest)
            : null;
    }

    /// <inheritdoc />
    public async Task Send(MailMessage message, CancellationToken cancellation = default)
    {
        AppRecord app = await Record(cancellation);
        try
        {
            await mail.Queue(
                new OutgoingMail
                {
                    AppId = app.Id,
                    SenderName = app.SenderName ?? app.Manifest.Name,
                    SenderAddress = app.SenderAddress,
                    To = message.To,
                    ReplyTo = message.ReplyTo,
                    Subject = message.Subject,
                    Text = message.Text,
                    Html = message.Html,
                },
                cancellation);
        }
        catch (PortalException exception)
        {
            throw new ArgumentException(exception.Message, nameof(message), exception);
        }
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
            NeedsApproval = invite.NeedsApproval,
            AllowsSignUp = invite.AllowsSignUp,
            Joined = joined,
        };

    private async Task<AppRecord> Record(CancellationToken cancellation)
        => await apps.Find(id, cancellation) ?? throw new InvalidOperationException($"The module '{id}' is not installed.");
}
