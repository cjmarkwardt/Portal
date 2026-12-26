namespace Markwardt.Portal.Modules;

/// <summary>
/// Stand-ins for the portal's services while an app runs by itself: one user, and mail that is only logged.
/// </summary>
internal sealed class StandalonePortal(PortalEnvironment environment, ILogger<StandalonePortal> logger) : IPortal, IPortalUsers, IPortalMail
{
    public IPortalUsers Users => this;

    public IPortalMail Mail => this;

    public string DataFolder => environment.DataFolder;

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
