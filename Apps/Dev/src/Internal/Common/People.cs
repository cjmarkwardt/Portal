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

    /// <summary>A user.</summary>
    /// <param name="id">The identifier.</param>
    /// <returns>The user, or null.</returns>
    PortalUser? Find(string? id);

    /// <summary>A user as shown beside what they did.</summary>
    /// <param name="id">The identifier, empty for Dev itself.</param>
    /// <returns>The person.</returns>
    Person Person(string? id);

    /// <summary>Who to credit in git history.</summary>
    /// <param name="ids">The users.</param>
    /// <returns>Those who still have an account.</returns>
    IReadOnlyList<Contributor> Contributors(IEnumerable<string?> ids);
}

/// <inheritdoc />
/// <param name="portal">The portal.</param>
internal sealed class People(IPortal portal) : IPeople
{
    private Dictionary<string, PortalUser> users = [];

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
    }

    /// <inheritdoc />
    public PortalUser? Find(string? id)
        => id is null ? null : users.GetValueOrDefault(id);

    /// <inheritdoc />
    public Person Person(string? id)
        => string.IsNullOrEmpty(id) ? new() { Id = "", Name = "Dev" }
            : Find(id) is { } user ? new() { Id = id, Name = Name(user), IsVerified = user.IsVerified }
            : new() { Id = id, Name = "Removed user" };

    /// <inheritdoc />
    public IReadOnlyList<Contributor> Contributors(IEnumerable<string?> ids)
        => [.. ids.Distinct().Select(Find).OfType<PortalUser>().Select(user => new Contributor { Name = Name(user), Email = user.Email })];

    // An email address stands for a missing name only up to the @, so that others are not given it.
    private string Name(PortalUser user)
        => user.Name.Length > 0 ? user.Name : user.Email.Split('@')[0];
}
