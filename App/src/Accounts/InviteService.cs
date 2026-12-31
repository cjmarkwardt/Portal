namespace Markwardt.Portal;

/// <summary>
/// The invite links of modules.
/// </summary>
internal interface IInviteService
{
    /// <summary>Makes an invite for a module.</summary>
    Task<Invite> Create(string appId, PortalInviteOptions options, CancellationToken cancellation = default);

    /// <summary>Lists the invites that were not taken back, the newest first.</summary>
    Task<IReadOnlyList<Invite>> List(CancellationToken cancellation = default);

    /// <summary>Lists who joined by each invite and can sign in.</summary>
    Task<ILookup<string, string>> Joined(CancellationToken cancellation = default);

    /// <summary>Takes a module's invite back.</summary>
    Task Revoke(string id, string appId, CancellationToken cancellation = default);

    /// <summary>Finds the invite of a code, when another may still join by it.</summary>
    Task<Invite?> Find(string code, CancellationToken cancellation = default);

    /// <summary>Lets a signed-in user join by an invite.</summary>
    /// <exception cref="PortalException">The link no longer works.</exception>
    Task<Invite> Accept(string code, string userId, CancellationToken cancellation = default);

    /// <summary>
    /// Lets a new account, now confirmed, join by the invite it signed up through, and returns the invite that says
    /// where it goes, when there is one.
    /// </summary>
    Task<Invite?> Confirmed(string userId, CancellationToken cancellation = default);

    /// <summary>Gets the link of an invite, which opens its module at the given subdomain.</summary>
    string Url(Invite invite, string subdomain);
}

/// <inheritdoc />
internal sealed class InviteService(IInviteStore invites, TimeProvider time, PortalConfig config) : IInviteService
{
    /// <inheritdoc />
    public async Task<Invite> Create(string appId, PortalInviteOptions options, CancellationToken cancellation = default)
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
    public Task Revoke(string id, string appId, CancellationToken cancellation = default)
        => invites.Revoke(id, appId, cancellation);

    /// <inheritdoc />
    public async Task<Invite?> Find(string code, CancellationToken cancellation = default)
        => await invites.Find(code, cancellation) is { AppId: not null } invite && invite.IsUsable(time.GetUtcNow()) ? invite : null;

    /// <inheritdoc />
    public async Task<Invite> Accept(string code, string userId, CancellationToken cancellation = default)
    {
        Invite invite = await invites.Find(code, cancellation) is { AppId: not null } found ? found : throw Gone();

        // Following a link again after joining by it still leads to the module, even when its uses are gone.
        if (await invites.Has(invite.Id, userId, cancellation))
        {
            return invite;
        }

        return await invites.Use(invite.Id, userId, cancellation: cancellation) ? invite : throw Gone();
    }

    /// <inheritdoc />
    public async Task<Invite?> Confirmed(string userId, CancellationToken cancellation = default)
    {
        if (await invites.Pending(userId, cancellation) is { AppId: not null } pending && await invites.Use(pending.Id, userId, true, cancellation))
        {
            return pending;
        }

        return await invites.Last(userId, cancellation) is { AppId: not null } last ? last : null;
    }

    /// <inheritdoc />
    public string Url(Invite invite, string subdomain)
        => $"{config.Url(subdomain)}/?dialog=invite&code={invite.Code}";

    private PortalException Gone()
        => new("This invite link no longer works.");
}
