namespace Markwardt.Portal;

/// <summary>
/// Makes and takes back invite links, an administrator's and those of modules.
/// </summary>
internal interface IInviteService
{
    /// <summary>Makes an invite; with no module it is an administrator's.</summary>
    Task<Invite> Create(string? appId, PortalInviteOptions options, CancellationToken cancellation = default);

    /// <summary>Lists the invites that were not taken back, the newest first.</summary>
    Task<IReadOnlyList<Invite>> List(CancellationToken cancellation = default);

    /// <summary>Lists who joined by each invite and can sign in.</summary>
    Task<ILookup<string, string>> Joined(CancellationToken cancellation = default);

    /// <summary>Takes an invite back; with a module, only when it is that module's.</summary>
    Task Revoke(string id, string? appId, CancellationToken cancellation = default);

    /// <summary>Finds the invite of a code, when another may still join by it.</summary>
    Task<Invite?> Find(string code, CancellationToken cancellation = default);

    /// <summary>Lets a signed-in user join by an invite.</summary>
    /// <exception cref="PortalException">The link no longer works.</exception>
    Task<Invite> Accept(string code, string userId, CancellationToken cancellation = default);

    /// <summary>Gets the link of an invite.</summary>
    string Url(Invite invite);
}

/// <inheritdoc />
internal sealed class InviteService(IInviteStore invites, TimeProvider time, PortalConfig config) : IInviteService
{
    /// <inheritdoc />
    public async Task<Invite> Create(string? appId, PortalInviteOptions options, CancellationToken cancellation = default)
    {
        if (options.Uses is <= 0)
        {
            throw new PortalException("An invite is for at least one person.");
        }

        if (options.Expires is { } expires && expires <= time.GetUtcNow())
        {
            throw new PortalException("An invite expires in the future.");
        }

        Invite invite = new()
        {
            Id = Guid.NewGuid().ToString("N"),
            Code = Secrets.New(),
            AppId = appId,
            Uses = options.Uses,
            Expires = options.Expires,
            NeedsApproval = options.NeedsApproval,
            AllowsSignUp = options.AllowsSignUp,
            ReturnPath = LocalPath.Of(options.ReturnPath),
            Created = time.GetUtcNow(),
        };
        await invites.Add(invite, cancellation);
        return invite;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<Invite>> List(CancellationToken cancellation = default)
        => invites.List(cancellation);

    /// <inheritdoc />
    public Task<ILookup<string, string>> Joined(CancellationToken cancellation = default)
        => invites.Joined(cancellation);

    /// <inheritdoc />
    public Task Revoke(string id, string? appId, CancellationToken cancellation = default)
        => invites.Revoke(id, appId, cancellation);

    /// <inheritdoc />
    public async Task<Invite?> Find(string code, CancellationToken cancellation = default)
        => await invites.Find(code, cancellation) is { } invite && invite.IsUsable(time.GetUtcNow()) ? invite : null;

    /// <inheritdoc />
    public async Task<Invite> Accept(string code, string userId, CancellationToken cancellation = default)
    {
        Invite invite = await invites.Find(code, cancellation) ?? throw Gone();

        // Following a link again after joining by it still leads to the module, even when its uses are gone.
        if (await invites.Has(invite.Id, userId, cancellation))
        {
            return invite;
        }

        // An administrator's invite only makes accounts, so it is not used up by those who have one.
        if (invite.AppId is null)
        {
            return invite.IsUsable(time.GetUtcNow()) ? invite : throw Gone();
        }

        return await invites.Use(invite.Id, userId, cancellation) ? invite : throw Gone();
    }

    /// <inheritdoc />
    public string Url(Invite invite)
        => $"{config.PortalUrl}/invite?code={invite.Code}";

    private PortalException Gone()
        => new("This invite link no longer works.");
}
