namespace Markwardt.Portal;

/// <summary>
/// Makes the portal's services as one module sees them.
/// </summary>
internal interface IModulePortals
{
    /// <summary>Makes the services of a module.</summary>
    IPortal Create(string id, string dataFolder);
}

/// <inheritdoc />
internal sealed class ModulePortals(IAppStore apps, IUserStore users, IAccessService access, IMailService mail, PortalConfig config) : IModulePortals
{
    /// <inheritdoc />
    public IPortal Create(string id, string dataFolder)
        => new ModulePortal(id, dataFolder, apps, users, access, mail, config);
}

/// <inheritdoc cref="IPortal" />
internal sealed class ModulePortal(string id, string dataFolder, IAppStore apps, IUserStore users, IAccessService access, IMailService mail, PortalConfig config)
    : IPortal, IPortalUsers, IPortalMail
{
    /// <inheritdoc />
    public IPortalUsers Users => this;

    /// <inheritdoc />
    public IPortalMail Mail => this;

    /// <inheritdoc />
    public string DataFolder => dataFolder;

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
        foreach (User user in (await users.List(cancellation)).Where(IsActive))
        {
            found.Add((await access.For(user.Id, cancellation)).Describe(user, app.Manifest));
        }

        return found;
    }

    /// <inheritdoc />
    public async Task<PortalUser?> Get(string id, CancellationToken cancellation = default)
    {
        AppRecord app = await Record(cancellation);
        return await users.Find(id, cancellation) is { } user && IsActive(user)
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

    private async Task<AppRecord> Record(CancellationToken cancellation)
        => await apps.Find(id, cancellation) ?? throw new InvalidOperationException($"The module '{id}' is not installed.");

    private bool IsActive(User user)
        => !user.IsDisabled && user.PasswordHash is not null;
}
