namespace Markwardt.Portal.Dev;

/// <summary>
/// What each role may do, and who has which.
/// </summary>
internal interface IAccess
{
    /// <summary>
    /// Has what follows go by the role the caller has taken on, and by the address they ask from, until the async
    /// method or request that called this ends.
    /// </summary>
    /// <param name="caller">Who is asking.</param>
    void Apply(Caller caller);

    /// <summary>
    /// Checks what someone may do by their own role, whatever they have taken on: for what was saved earlier and is
    /// only gone through now, which looking at a lower role must not undo.
    /// </summary>
    /// <typeparam name="T">What the check gives.</typeparam>
    /// <param name="check">The check.</param>
    /// <returns>What it gave.</returns>
    T Actual<T>(Func<T> check);

    /// <summary>The lower role taken on that the request goes by.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user.</param>
    /// <returns>The role, or null when the user's own stands.</returns>
    Role? Assumed(SuiteData suite, string? userId);

    /// <summary>The roles someone may take on: those below the highest they have anywhere in the suite.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user.</param>
    /// <returns>The roles, highest first.</returns>
    IReadOnlyList<Role> Lower(SuiteData suite, string? userId);

    /// <summary>
    /// Whether a suite refuses someone everything: a banned account, or whoever asks from a banned address without
    /// having a role there.
    /// </summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user, or null for one not signed in.</param>
    /// <returns>Whether it does.</returns>
    bool IsRefused(SuiteData suite, string? userId);

    /// <summary>Whether any signed-in user acts as a Reporter on a product, member or not.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <returns>Whether they do.</returns>
    bool IsOpen(SuiteData suite, ProductData product);

    /// <summary>Whether someone is a member of the suite, which they are not while taking on no role.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user.</param>
    /// <returns>Whether they are.</returns>
    bool IsMember(SuiteData suite, string? userId);

    /// <summary>Whether someone may open the suite's page: whoever sees something in it, and portal admins.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="user">The user, or null for one not signed in.</param>
    /// <returns>Whether they may.</returns>
    bool MayOpen(SuiteState suite, PortalUser? user);

    /// <summary>Returns the role someone has, on a product the one set there or else the suite's.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user, or null for one not signed in.</param>
    /// <param name="product">The product, or null for the suite itself.</param>
    /// <returns>The role.</returns>
    Role RoleOf(SuiteData suite, string? userId, ProductData? product = null);

    /// <summary>Returns whether someone is an owner of the suite.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user.</param>
    /// <returns>Whether they are.</returns>
    bool IsOwner(SuiteData suite, string? userId);

    /// <summary>Returns who sees a product.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product, or null for what the suite says.</param>
    /// <returns>The setting.</returns>
    Visibility VisibilityOf(SuiteData suite, ProductData? product);

    /// <summary>Returns who gets a product's source, which is never anyone at all while it is private.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product, or null for what the suite says.</param>
    /// <returns>The setting.</returns>
    Source SourceOf(SuiteData suite, ProductData? product);

    /// <summary>
    /// Whether someone has a role as a member, rather than none or only what an open product gives everyone.
    /// </summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user.</param>
    /// <param name="product">The product, or null for the suite itself.</param>
    /// <returns>Whether they have.</returns>
    bool HasOwnRole(SuiteData suite, string? userId, ProductData? product = null);

    /// <summary>Returns whether someone may do something.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user, or null for one not signed in.</param>
    /// <param name="key">What.</param>
    /// <param name="product">The product, or null for the suite itself.</param>
    /// <returns>Whether they may.</returns>
    bool Has(SuiteData suite, string? userId, string key, ProductData? product = null);

    /// <summary>Returns whether someone may do something in the suite or on any of its products.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user.</param>
    /// <param name="key">What.</param>
    /// <returns>Whether they may.</returns>
    bool HasAnywhere(SuiteState suite, string? userId, string key);

    /// <summary>Returns whether a product is there for someone, which gets its changes, releases or source, or owns the suite.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user.</param>
    /// <param name="product">The product.</param>
    /// <returns>Whether they do.</returns>
    bool Sees(SuiteData suite, string? userId, ProductData product);

    /// <summary>Returns whether someone may see the releases of a product.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user.</param>
    /// <param name="product">The product.</param>
    /// <returns>Whether they may.</returns>
    bool SeesReleases(SuiteData suite, string? userId, ProductData product);

    /// <summary>Returns whether a suite is there for someone.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user.</param>
    /// <returns>Whether it is.</returns>
    bool SeesSuite(SuiteState suite, string? userId);

    /// <summary>Returns everything someone may do.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user.</param>
    /// <param name="product">The product, or null for the suite itself.</param>
    /// <returns>The keys.</returns>
    IReadOnlyList<string> Can(SuiteData suite, string? userId, ProductData? product = null);
}

/// <inheritdoc />
internal sealed class Access : IAccess
{
    // The lowest role that may do each thing. Seeing files is not here, since each suite and product says who may.
    private readonly Dictionary<string, Role> least = new()
    {
        [PermissionKeys.SeeChanges] = Role.Reporter,
        [PermissionKeys.Report] = Role.Reporter,
        [PermissionKeys.Download] = Role.Reporter,
        [PermissionKeys.AddChanges] = Role.Developer,
        [PermissionKeys.SeeWork] = Role.Developer,
        [PermissionKeys.EditPrompts] = Role.Developer,
        [PermissionKeys.RunAi] = Role.Developer,
        [PermissionKeys.Merge] = Role.Developer,
        [PermissionKeys.Triage] = Role.Developer,
        [PermissionKeys.Replicate] = Role.Developer,
        [PermissionKeys.Cancel] = Role.Developer,
        [PermissionKeys.DeleteChanges] = Role.Developer,
        [PermissionKeys.Moderate] = Role.Developer,
        [PermissionKeys.Develop] = Role.Developer,
        [PermissionKeys.Dictate] = Role.Developer,
        [PermissionKeys.AddAgents] = Role.Host,
        [PermissionKeys.ManageAgents] = Role.Host,
        [PermissionKeys.ManageReleases] = Role.Manager,
        [PermissionKeys.ManageLines] = Role.Manager,
        [PermissionKeys.ProductInstructions] = Role.Manager,
        [PermissionKeys.MergeRejected] = Role.Manager,
        [PermissionKeys.EditInstructions] = Role.Manager,
        [PermissionKeys.ProductLabels] = Role.Manager,
        [PermissionKeys.SuiteLabels] = Role.Manager,
        [PermissionKeys.ManageSecrets] = Role.Manager,
        [PermissionKeys.ManageMembers] = Role.Manager,
        [PermissionKeys.Resources] = Role.Manager,
        [PermissionKeys.CreateProducts] = Role.Owner,
        [PermissionKeys.RetireProducts] = Role.Owner,
        [PermissionKeys.DeleteProducts] = Role.Owner,
        [PermissionKeys.ProductAccess] = Role.Owner,
        [PermissionKeys.SuiteSettings] = Role.Owner,
        [PermissionKeys.RetireSuite] = Role.Owner,
        [PermissionKeys.DeleteSuite] = Role.Owner,
    };

    // These go by the role in the suite even when a product is named.
    private readonly HashSet<string> ofSuite = [PermissionKeys.EditInstructions, PermissionKeys.SuiteLabels, PermissionKeys.Resources,
        PermissionKeys.CreateProducts, PermissionKeys.SuiteSettings, PermissionKeys.RetireSuite, PermissionKeys.DeleteSuite, PermissionKeys.ManageAgents];

    // Without a product, a role on any one of them counts for these.
    private readonly HashSet<string> ofAnywhere = [PermissionKeys.Develop, PermissionKeys.AddAgents];

    private readonly HashSet<string> needingFiles = [PermissionKeys.EditPrompts, PermissionKeys.RunAi, PermissionKeys.Merge, PermissionKeys.MergeRejected,
        PermissionKeys.Replicate, PermissionKeys.ManageSecrets];

    private readonly AsyncLocal<Assumption?> assumption = new();
    private readonly AsyncLocal<(string? UserId, string? Address)> visitor = new();

    /// <inheritdoc />
    public void Apply(Caller caller)
    {
        assumption.Value = caller.Assumption is { } taken && taken.UserId == caller.Id ? taken : null;
        visitor.Value = (caller.Id, caller.Address);
    }

    /// <inheritdoc />
    public bool IsRefused(SuiteData suite, string? userId)
        => (userId is not null && suite.Banned.Contains(userId))
            // An address is that of whoever asks, not of others whose rights their request looks at.
            || (visitor.Value is (var asking, { } address) && asking == userId && suite.AddressBans.ContainsKey(address) && Top(suite, userId) == Role.None);

    /// <inheritdoc />
    public bool IsOpen(SuiteData suite, ProductData product)
        => VisibilityOf(suite, product) == Visibility.Open;

    /// <inheritdoc />
    public T Actual<T>(Func<T> check)
    {
        Assumption? taken = assumption.Value;
        assumption.Value = null;
        try
        {
            return check();
        }
        finally
        {
            assumption.Value = taken;
        }
    }

    /// <inheritdoc />
    public Role? Assumed(SuiteData suite, string? userId)
        => Taken(suite, userId) is { } role && role < Top(suite, userId) ? role : null;

    /// <inheritdoc />
    public IReadOnlyList<Role> Lower(SuiteData suite, string? userId)
    {
        Role top = Top(suite, userId);
        return [.. Enum.GetValues<Role>().Where(role => role < top).OrderDescending()];
    }

    /// <inheritdoc />
    public bool IsMember(SuiteData suite, string? userId)
        => userId is not null && suite.Members.ContainsKey(userId) && Taken(suite, userId) != Role.None && !IsRefused(suite, userId);

    /// <inheritdoc />
    public bool MayOpen(SuiteState suite, PortalUser? user)
        => (user?.IsAdmin == true && Assumed(suite.Data, user.Id) is null) || SeesSuite(suite, user?.Id);

    /// <inheritdoc />
    public Role RoleOf(SuiteData suite, string? userId, ProductData? product = null)
    {
        if (userId is null || IsRefused(suite, userId))
        {
            return Role.None;
        }

        Role role = !suite.Members.TryGetValue(userId, out MemberData? member) ? Role.None
            : Capped(suite, userId, product is not null && member.ProductRoles.TryGetValue(product.Id, out Role own) ? own : member.Role);
        return role < Role.Reporter && product is not null && IsOpen(suite, product) ? Role.Reporter : role;
    }

    /// <inheritdoc />
    public bool IsOwner(SuiteData suite, string? userId)
        => RoleOf(suite, userId) == Role.Owner;

    /// <inheritdoc />
    public Visibility VisibilityOf(SuiteData suite, ProductData? product)
        => product?.Visibility ?? suite.Visibility;

    /// <inheritdoc />
    public Source SourceOf(SuiteData suite, ProductData? product)
    {
        Source source = product?.Source ?? suite.Source;
        return source == Source.Everyone && VisibilityOf(suite, product) == Visibility.Private ? Source.Members : source;
    }

    /// <inheritdoc />
    public bool HasOwnRole(SuiteData suite, string? userId, ProductData? product = null)
        => userId is not null && !IsRefused(suite, userId) && suite.Members.TryGetValue(userId, out MemberData? member)
            && Capped(suite, userId, product is not null && member.ProductRoles.TryGetValue(product.Id, out Role own) ? own : member.Role) >= Role.Reporter;

    /// <inheritdoc />
    public bool Has(SuiteData suite, string? userId, string key, ProductData? product = null)
    {
        // Ahead of everything, since public releases and source open to anyone take no role.
        if (IsRefused(suite, userId))
        {
            return false;
        }

        // An owner of the suite can always put roles back, their own too, however low one is set on a product.
        if (key == PermissionKeys.ManageMembers && IsOwner(suite, userId))
        {
            return true;
        }

        if (key == PermissionKeys.SeeFiles)
        {
            Source source = SourceOf(suite, product);
            return source == Source.Everyone || RoleOf(suite, userId, product) >= (source == Source.Members ? Role.Reporter : Role.Developer);
        }

        // Changes go with the source, to read: taking part in them takes a role, which "report" asks for.
        if (key == PermissionKeys.SeeChanges && Has(suite, userId, PermissionKeys.SeeFiles, product))
        {
            return true;
        }

        if (key == PermissionKeys.Download && VisibilityOf(suite, product) != Visibility.Private)
        {
            return true;
        }

        if (!least.TryGetValue(key, out Role needed))
        {
            return false;
        }

        Role role = ofSuite.Contains(key) ? RoleOf(suite, userId)
            : product is null && ofAnywhere.Contains(key) ? Highest(suite, userId)
            : RoleOf(suite, userId, product);
        return role >= needed && (!needingFiles.Contains(key) || Has(suite, userId, PermissionKeys.SeeFiles, product));
    }

    /// <inheritdoc />
    public bool HasAnywhere(SuiteState suite, string? userId, string key)
        => Has(suite.Data, userId, key) || suite.Products.Any(product => Has(suite.Data, userId, key, product));

    /// <inheritdoc />
    public bool Sees(SuiteData suite, string? userId, ProductData product)
        => IsOwner(suite, userId) || SeesReleases(suite, userId, product) || Has(suite, userId, PermissionKeys.SeeFiles, product);

    /// <inheritdoc />
    public bool SeesReleases(SuiteData suite, string? userId, ProductData product)
        => Has(suite, userId, PermissionKeys.SeeChanges, product) || Has(suite, userId, PermissionKeys.Download, product);

    /// <inheritdoc />
    public bool SeesSuite(SuiteState suite, string? userId)
        => IsMember(suite.Data, userId)
            // A suite that is public or open is listed and opened even before it has a product everyone sees.
            || (suite.Data.Visibility != Visibility.Private && !IsRefused(suite.Data, userId))
            || suite.Products.Any(product => Sees(suite.Data, userId, product));

    /// <inheritdoc />
    public IReadOnlyList<string> Can(SuiteData suite, string? userId, ProductData? product = null)
        => [.. least.Keys.Append(PermissionKeys.SeeFiles).Where(key => Has(suite, userId, key, product))];

    private Role Highest(SuiteData suite, string? userId)
        => userId is null ? Role.None : Capped(suite, userId, Top(suite, userId));

    private Role Top(SuiteData suite, string? userId)
        => userId is null || !suite.Members.TryGetValue(userId, out MemberData? member) ? Role.None
            : member.ProductRoles.Values.Append(member.Role).Max();

    private Role? Taken(SuiteData suite, string? userId)
        => assumption.Value is { } taken && taken.UserId == userId && taken.SuiteId == suite.Id ? taken.Role : null;

    private Role Capped(SuiteData suite, string userId, Role role)
        => Taken(suite, userId) is { } taken && taken < role ? taken : role;
}
