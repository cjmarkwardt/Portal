namespace Markwardt.Portal.Dev;

/// <summary>The portal's users as last read.</summary>
internal interface IPeople
{
    /// <summary>Everyone.</summary>
    IReadOnlyList<PortalUser> All { get; }

    /// <summary>Reads the users again.</summary>
    /// <param name="current">The user of the request, who may be newer than the list.</param>
    /// <param name="cancellation">Cancels the read.</param>
    /// <returns>A task.</returns>
    Task Refresh(PortalUser? current = null, CancellationToken cancellation = default);

    /// <summary>A user who may sign in: the only ones to pick from, and the only ones whose plans go on.</summary>
    /// <param name="id">The identifier.</param>
    /// <returns>The user, or null.</returns>
    PortalUser? Find(string? id);

    /// <summary>A user who still has an account, one who is disabled or not yet confirmed too.</summary>
    /// <param name="id">The identifier.</param>
    /// <returns>The user, or null.</returns>
    PortalUser? Known(string? id);

    /// <summary>A user as shown beside what they did.</summary>
    /// <param name="id">The identifier, empty for Dev itself.</param>
    /// <param name="suite">The suite it is shown in, whose role colors the name.</param>
    /// <param name="product">The product it is shown on, where the role may be another.</param>
    /// <returns>The person.</returns>
    Person Person(string? id, SuiteData? suite = null, ProductData? product = null);

    /// <summary>Who to credit in git history, by their identifiers alone.</summary>
    /// <param name="ids">The users.</param>
    /// <returns>Those who still have an account.</returns>
    IReadOnlyList<Contributor> Contributors(IEnumerable<string?> ids);
}

/// <inheritdoc />
/// <param name="portal">The portal.</param>
/// <param name="store">The state, which keeps the identifiers of the accounts seen.</param>
internal sealed class People([FromKeyedServices(DevModule.Key)] IPortal portal, IStore store) : IPeople
{
    private Dictionary<string, PortalUser> users = [];
    private Dictionary<string, PortalUser> others = [];
    private HashSet<string>? seen;

    /// <inheritdoc />
    public IReadOnlyList<PortalUser> All => [.. users.Values];

    /// <inheritdoc />
    public async Task Refresh(PortalUser? current = null, CancellationToken cancellation = default)
    {
        Dictionary<string, PortalUser> read = (await portal.Users.List(cancellation)).ToDictionary(user => user.Id);
        if (current is not null)
        {
            read[current.Id] = current;
        }

        users = read;
        HashSet<string> ids = seen ??= await store.Run(
            () => (HashSet<string>)[.. store.Global.Accounts.Select(account => account.Id), .. store.Suites.SelectMany(suite => suite.Data.Members.Keys)],
            cancellation);
        List<string> added = [.. read.Keys.Where(id => !ids.Contains(id))];
        if (added.Count > 0)
        {
            await store.Run(
                () =>
                {
                    foreach (string id in added.Where(id => store.Global.Accounts.Find(id) is null))
                    {
                        store.Global.Accounts.Add(new() { Id = id });
                    }
                },
                cancellation);
            seen = [.. ids, .. added];
        }

        // Who is disabled or unconfirmed is in no list, and is asked for one by one to be shown by name.
        Dictionary<string, PortalUser> inactive = [];
        foreach (string id in seen!.Where(id => !read.ContainsKey(id)))
        {
            if (await portal.Users.Get(id, cancellation) is { } user)
            {
                inactive[id] = user;
            }
        }

        others = inactive;
    }

    /// <inheritdoc />
    public PortalUser? Find(string? id)
        => id is null ? null : users.GetValueOrDefault(id);

    /// <inheritdoc />
    public PortalUser? Known(string? id)
        => id is null ? null : users.GetValueOrDefault(id) ?? others.GetValueOrDefault(id);

    /// <inheritdoc />
    public Person Person(string? id, SuiteData? suite = null, ProductData? product = null)
        => string.IsNullOrEmpty(id) ? new() { Id = "", Name = "Dev" }
            : Known(id) is { } user ? new() { Id = id, Name = Name(user), IsVerified = user.IsVerified, Role = Role(id, suite, product), Avatar = user.AvatarVersion }
            : new() { Id = id, Name = "Removed user" };

    /// <inheritdoc />
    public IReadOnlyList<Contributor> Contributors(IEnumerable<string?> ids)
        // History is kept for good and travels, so it carries the account's identifier and nothing of the person.
        => [.. ids.Distinct().Select(Known).OfType<PortalUser>().Select(user => new Contributor { Name = user.Id, Email = user.Id })];

    private Role Role(string id, SuiteData? suite, ProductData? product)
        => suite?.Members.GetValueOrDefault(id) is not { } member ? Shared.Role.None
            : product is not null && member.ProductRoles.TryGetValue(product.Id, out Role own) ? own : member.Role;

    // An email address is never shown to others, so it does not stand in for a missing name.
    private string Name(PortalUser user)
        => user.Name.Length > 0 ? user.Name : "Unnamed User";
}
