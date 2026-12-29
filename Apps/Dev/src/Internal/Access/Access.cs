namespace Markwardt.Portal.Dev;

/// <summary>
/// What each role may do, and who has which.
/// </summary>
internal interface IAccess
{
    /// <summary>
    /// Has what follows go by the role the caller has taken on, until the async method or request that called this
    /// ends.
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

    /// <summary>Returns the lowest role that gets the source.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product, or null for what the suite says.</param>
    /// <returns>The role.</returns>
    Role SourceRole(SuiteData suite, ProductData? product);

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

    /// <summary>Returns whether someone may run AI work on an engine.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user.</param>
    /// <param name="engine">The engine.</param>
    /// <param name="product">The product worked on, or null for any.</param>
    /// <returns>Whether they may.</returns>
    bool MayUse(SuiteData suite, string? userId, EngineData engine, ProductData? product = null);

    /// <summary>
    /// Returns whether someone may go on working with an engine a change is already on: for a local engine that is
    /// whoever may prompt the change, not only who may put a change on it.
    /// </summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user.</param>
    /// <param name="engine">The engine.</param>
    /// <param name="product">The product worked on.</param>
    /// <returns>Whether they may.</returns>
    bool MayGoOn(SuiteData suite, string? userId, EngineData engine, ProductData product);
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
        [PermissionKeys.EditPrompts] = Role.Developer,
        [PermissionKeys.RunAi] = Role.Developer,
        [PermissionKeys.Merge] = Role.Developer,
        [PermissionKeys.Triage] = Role.Developer,
        [PermissionKeys.Replicate] = Role.Developer,
        [PermissionKeys.Cancel] = Role.Developer,
        [PermissionKeys.DeleteChanges] = Role.Developer,
        [PermissionKeys.Moderate] = Role.Developer,
        [PermissionKeys.UseEngines] = Role.Developer,
        [PermissionKeys.AddEngines] = Role.Developer,
        [PermissionKeys.RunOnServer] = Role.Developer,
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
        [PermissionKeys.ManageEngines] = Role.Owner,
        [PermissionKeys.ProductAccess] = Role.Owner,
        [PermissionKeys.SuiteSettings] = Role.Owner,
        [PermissionKeys.RetireSuite] = Role.Owner,
        [PermissionKeys.DeleteSuite] = Role.Owner,
    };

    // These go by the role in the suite even when a product is named.
    private readonly HashSet<string> ofSuite = [PermissionKeys.EditInstructions, PermissionKeys.SuiteLabels, PermissionKeys.Resources,
        PermissionKeys.CreateProducts, PermissionKeys.SuiteSettings, PermissionKeys.RetireSuite, PermissionKeys.DeleteSuite];

    // Engines are the suite's, so without a product a role on any one of them counts.
    private readonly HashSet<string> ofEngines = [PermissionKeys.UseEngines, PermissionKeys.AddEngines];

    private readonly HashSet<string> needingFiles = [PermissionKeys.EditPrompts, PermissionKeys.RunAi, PermissionKeys.Merge, PermissionKeys.MergeRejected,
        PermissionKeys.Replicate, PermissionKeys.RunOnServer, PermissionKeys.ManageSecrets];

    private readonly AsyncLocal<Assumption?> assumption = new();

    /// <inheritdoc />
    public void Apply(Caller caller)
        => assumption.Value = caller.Assumption is { } taken && taken.UserId == caller.Id ? taken : null;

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
        => userId is not null && suite.Members.ContainsKey(userId) && Taken(suite, userId) != Role.None;

    /// <inheritdoc />
    public bool MayOpen(SuiteState suite, PortalUser? user)
        => (user?.IsAdmin == true && Assumed(suite.Data, user.Id) is null) || SeesSuite(suite, user?.Id);

    /// <inheritdoc />
    public Role RoleOf(SuiteData suite, string? userId, ProductData? product = null)
        => userId is null || !suite.Members.TryGetValue(userId, out MemberData? member) ? Role.None
            : Capped(suite, userId, product is not null && member.ProductRoles.TryGetValue(product.Id, out Role own) ? own : member.Role);

    /// <inheritdoc />
    public bool IsOwner(SuiteData suite, string? userId)
        => RoleOf(suite, userId) == Role.Owner;

    /// <inheritdoc />
    public Role SourceRole(SuiteData suite, ProductData? product)
        => product?.SourceRole ?? suite.SourceRole;

    /// <inheritdoc />
    public bool Has(SuiteData suite, string? userId, string key, ProductData? product = null)
    {
        // An owner of the suite can always put roles back, their own too, however low one is set on a product.
        if (key == PermissionKeys.ManageMembers && IsOwner(suite, userId))
        {
            return true;
        }

        if (key == PermissionKeys.SeeFiles)
        {
            return RoleOf(suite, userId, product) >= SourceRole(suite, product);
        }

        if (key == PermissionKeys.Download && (product?.IsPublic ?? suite.IsPublic))
        {
            return true;
        }

        if (!least.TryGetValue(key, out Role needed))
        {
            return false;
        }

        Role role = ofSuite.Contains(key) ? RoleOf(suite, userId)
            : product is null && ofEngines.Contains(key) ? Highest(suite, userId)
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
            || suite.Products.Any(product => Sees(suite.Data, userId, product));

    /// <inheritdoc />
    public IReadOnlyList<string> Can(SuiteData suite, string? userId, ProductData? product = null)
        => [.. least.Keys.Append(PermissionKeys.SeeFiles).Where(key => Has(suite, userId, key, product))];

    /// <inheritdoc />
    public bool MayUse(SuiteData suite, string? userId, EngineData engine, ProductData? product = null)
    {
        if (userId is null)
        {
            return false;
        }

        if (!engine.IsLocal)
        {
            return Has(suite, userId, PermissionKeys.UseEngines, product);
        }

        return Reaches(suite, engine, product) && (engine.OwnerId == userId || (suite.LocalEngines[engine.Id] && Has(suite, userId, PermissionKeys.UseEngines, product)));
    }

    /// <inheritdoc />
    public bool MayGoOn(SuiteData suite, string? userId, EngineData engine, ProductData product)
        => userId is not null && (engine.IsLocal ? Reaches(suite, engine, product) : MayUse(suite, userId, engine, product));

    // A local engine runs on its owner's computer, which gets no source its owner may not.
    private bool Reaches(SuiteData suite, EngineData engine, ProductData? product)
        => !suite.IsLocalOff && suite.LocalEngines.ContainsKey(engine.Id) && (product is null || Has(suite, engine.OwnerId, PermissionKeys.SeeFiles, product));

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
