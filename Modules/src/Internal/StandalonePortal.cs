namespace Markwardt.Portal.Modules;

/// <summary>
/// Stand-ins for the portal's services while an app runs by itself: one user, and mail that is only logged.
/// </summary>
internal sealed class StandalonePortal(PortalEnvironment environment, ILogger<StandalonePortal> logger) : IPortal, IPortalUsers, IPortalMail, IPortalInvites
{
    private readonly ConcurrentDictionary<string, PortalInvite> invites = new();

    public IPortalUsers Users => this;

    public IPortalMail Mail => this;

    public string DataFolder => environment.DataFolder;

    public IPortalInvites Invites => this;

    public string? WorkerSocket => environment.WorkerSocket;

    public Task<PortalInvite> Create(PortalInviteOptions options, CancellationToken cancellation = default)
    {
        string id = Guid.NewGuid().ToString("N");
        PortalInvite invite = new() { Id = id, Url = $"http://localhost/invite?code={id}", UsesLeft = options.Uses, Expires = options.Expires, NeedsApproval = options.NeedsApproval, AllowsSignUp = options.AllowsSignUp };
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

    public Task Send(MailMessage message, CancellationToken cancellation = default)
    {
        logger.LogInformation("Mail not sent outside the portal. To: {To}. Subject: {Subject}. {Body}", message.To, message.Subject, message.Text ?? message.Html);
        return Task.CompletedTask;
    }
}
