namespace Markwardt.Portal.Dev;

/// <summary>What people may do, from a suite's roles and tables.</summary>
internal interface IAccess
{
    /// <summary>Every permission, in the order of the table.</summary>
    IReadOnlyList<PermissionDefinition> Definitions { get; }

    /// <summary>The roles from the lowest to Owner.</summary>
    /// <param name="suite">The suite.</param>
    /// <returns>Their identifiers.</returns>
    IReadOnlyList<string> Ladder(SuiteData suite);

    /// <summary>A role's place on the ladder; a side role has the place of the role it branches off.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="roleId">The role.</param>
    /// <returns>The place, 0 for Anyone.</returns>
    int Rank(SuiteData suite, string roleId);

    /// <summary>A role's name.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="roleId">The role.</param>
    /// <returns>The name.</returns>
    string RoleName(SuiteData suite, string roleId);

    /// <summary>The normal role of a user.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user, or null for a visitor.</param>
    /// <returns>The role.</returns>
    string RoleOf(SuiteData suite, string? userId);

    /// <summary>The normal role and side roles of a user.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user, or null for a visitor.</param>
    /// <returns>The roles.</returns>
    IReadOnlyList<string> Columns(SuiteData suite, string? userId);

    /// <summary>Whether a user is an owner.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user.</param>
    /// <returns>Whether they are.</returns>
    bool IsOwner(SuiteData suite, string? userId);

    /// <summary>The permissions a permission needs.</summary>
    /// <param name="product">The product, for action rows.</param>
    /// <param name="key">The permission.</param>
    /// <returns>Their keys.</returns>
    IReadOnlyList<string> Requires(ProductData? product, string key);

    /// <summary>Whether a column of a table says yes, before what the permission needs is looked at.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product, or null for the suite's table.</param>
    /// <param name="roleId">The column.</param>
    /// <param name="key">The row.</param>
    /// <returns>Whether it does.</returns>
    bool Raw(SuiteData suite, ProductData? product, string roleId, string key);

    /// <summary>Whether a role has a permission, all told.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product, or null for the suite.</param>
    /// <param name="roleId">The role.</param>
    /// <param name="key">The permission.</param>
    /// <returns>Whether it has.</returns>
    bool Granted(SuiteData suite, ProductData? product, string roleId, string key);

    /// <summary>Whether a product's table, or one of what the permission needs, disables it for a role.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="roleId">A role of the ladder.</param>
    /// <param name="key">The permission.</param>
    /// <returns>Whether it is disabled.</returns>
    bool Disabled(SuiteData suite, ProductData product, string roleId, string key);

    /// <summary>Whether a user has a permission.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user, or null for a visitor.</param>
    /// <param name="key">The permission.</param>
    /// <param name="product">The product, or null for the suite.</param>
    /// <returns>Whether they have.</returns>
    bool Has(SuiteData suite, string? userId, string key, ProductData? product = null);

    /// <summary>Whether a user has a permission for the suite or any of its products.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user.</param>
    /// <param name="key">The permission.</param>
    /// <returns>Whether they have.</returns>
    bool HasAnywhere(SuiteState suite, string? userId, string key);

    /// <summary>Whether a user may know of a product.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user.</param>
    /// <param name="product">The product.</param>
    /// <returns>Whether they may.</returns>
    bool Sees(SuiteData suite, string? userId, ProductData product);

    /// <summary>Whether a user may know of a suite.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user.</param>
    /// <returns>Whether they may.</returns>
    bool SeesSuite(SuiteState suite, string? userId);

    /// <summary>The permissions a user has.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user.</param>
    /// <param name="product">The product, or null for the suite.</param>
    /// <returns>Their keys.</returns>
    IReadOnlyList<string> Can(SuiteData suite, string? userId, ProductData? product = null);

    /// <summary>Whether a user may use an engine, for a product's changes when given.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user.</param>
    /// <param name="engine">The engine.</param>
    /// <param name="product">The product.</param>
    /// <returns>Whether they may.</returns>
    bool MayUse(SuiteData suite, string? userId, EngineData engine, ProductData? product = null);
}

/// <inheritdoc />
internal sealed class Access : IAccess
{
    /// <summary>Creates the permissions.</summary>
    public Access()
        => Definitions =
        [
            Define(PermissionKeys.SeeChanges, "See changes", 1, true, "See changes, their discussions and AI threads, history and release notes."),
            Define(PermissionKeys.Report, "Report and comment", 1, true, "Report changes, comment on them and on changed lines you can see, and attach files."),
            Define(PermissionKeys.Download, "Download releases", 1, true, "Download the files of releases and read their notes."),
            Define(PermissionKeys.SeeFiles, "See files", 2, true, "Browse and search files, see what changes altered, download zips and keep copies with the runner."),
            Define(PermissionKeys.EditPrompts, "Edit prompts", 2, true, "Add, edit and remove prepared prompts, and let the reporter or a commenter edit one. Running it also needs Run AI work."),
            Define(PermissionKeys.RunAi, "Run AI work", 2, true, "Send and queue prompts, pause, resume and drop work, move engines, update checkpoints, mark changes complete or incomplete, turn on auto complete and run loops and change cycles. Needs an engine you may use."),
            Define(PermissionKeys.Merge, "Merge changes", 2, true, "Merge complete changes into their line and turn on auto merge.") with { RollingTooltip = "Merge complete changes into the product and turn on auto merge." },
            Define(PermissionKeys.Triage, "Triage changes", 2, true, "Set any change's labels and title, and the line of one not yet worked on.") with { RollingTooltip = "Set any change's labels and title." },
            Define(PermissionKeys.Replicate, "Replicate changes", 2, true, "Copy a change to another line, with its file changes and a summary of its conversation.") with { IsMaintainedOnly = true },
            Define(PermissionKeys.Cancel, "Cancel changes", 2, true, "Cancel a change, with an optional reason, and reopen it."),
            Define(PermissionKeys.DeleteChanges, "Delete changes", 2, true, "Permanently delete a change that has not merged."),
            Define(PermissionKeys.Moderate, "Moderate", 2, true, "Delete others' comments, lock discussions and take over a locked prompt."),
            Define(PermissionKeys.UseEngines, "Use engines", 2, false, "Run AI work on the server's engines. Each engine can also be ticked alone."),
            Define(PermissionKeys.AddEngines, "Add local engines", 2, false, "Add engines that run on your computer. You choose who else may use them."),
            Define(PermissionKeys.ManageReleases, "Manage releases", 3, true, "Release lines, including what the AI fixes first, retire and restore releases, edit their links and make download tokens.") with { RollingTooltip = "Make releases, including what the AI fixes first, retire and restore them, edit their links and make download tokens." },
            Define(PermissionKeys.ManageLines, "Manage lines", 3, true, "Create lines and choose which lines of other products they use.") with { RollingName = "Manage uses", RollingTooltip = "Choose which other products it uses." },
            Define(PermissionKeys.SwitchInstructions, "Switch instructions", 3, true, "Choose which of the suite's instructions the AI gets on each line.") with { RollingTooltip = "Choose which of the suite's instructions the AI gets." },
            Define(PermissionKeys.EditInstructions, "Edit instructions", 3, false, "Add, change and remove the suite's AI instructions and choose how new lines get them. Needs sight of the files of the products they reach."),
            Define(PermissionKeys.ProductLabels, "Edit product labels", 3, true, "Add, rename and remove a product's labels."),
            Define(PermissionKeys.SuiteLabels, "Edit suite labels", 3, false, "Add, rename and remove the labels all products share."),
            Define(PermissionKeys.ManageActions, "Manage actions", 3, true, "Make scripts actions, set where they run and who may run them, and set their secrets."),
            Define(PermissionKeys.ManageMembers, "Manage members", 3, false, "Invite and remove people whose normal role is below yours."),
            Define(PermissionKeys.AssignRoles, "Assign roles", 3, true, "Give and take away normal roles below yours, and side roles with no more than your own permissions. In a product's table, only its side roles."),
            Define(PermissionKeys.Resources, "See resource use", 3, false, "See the memory, CPU and disk the suite uses."),
            Define(PermissionKeys.EditPermissions, "Edit permissions", 0, true, "Ticked only in a product's table. Tick what roles below yours may do there, and manage its side roles."),
            Define(PermissionKeys.CreateProducts, "Create products", 0, false, "Add products to the suite."),
            Define(PermissionKeys.RetireProducts, "Retire products", 0, true, "Take a product out of use, which stops its releases being downloaded, and restore it."),
            Define(PermissionKeys.DeleteProducts, "Delete products", 0, true, "Permanently delete a retired product."),
            Define(PermissionKeys.ManageEngines, "Manage engines", 0, true, "Add, change and remove the server's engines, set their usage limits and choose default engines, models and efforts. In a product's table, only that product's defaults."),
            Define(PermissionKeys.EditRoles, "Edit roles and permissions", 0, false, "Owners only. Add, order and remove roles and tick what they may do in the suite.", true),
            Define(PermissionKeys.SuiteSettings, "Edit suite settings", 0, false, "Owners only. Set status updates, set up backups and restore from them.", true),
            Define(PermissionKeys.RetireSuite, "Retire suite", 0, false, "Owners only. Take the whole suite out of use and restore it.", true),
            Define(PermissionKeys.DeleteSuite, "Delete suite", 0, false, "Owners only. Permanently delete a retired suite. Its backups are left.", true),
        ];

    /// <inheritdoc />
    public IReadOnlyList<PermissionDefinition> Definitions { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> Ladder(SuiteData suite)
        => [Roles.Anyone, Roles.SignedIn, .. suite.Roles.Where(role => !role.IsSide).Select(role => role.Id), Roles.Owner];

    /// <inheritdoc />
    public int Rank(SuiteData suite, string roleId)
    {
        if (suite.Roles.FirstOrDefault(role => role.Id == roleId) is { IsSide: true } side)
        {
            roleId = side.BaseRoleId ?? Roles.SignedIn;
        }

        IReadOnlyList<string> ladder = Ladder(suite);
        for (int rank = 0; rank < ladder.Count; rank++)
        {
            if (ladder[rank] == roleId)
            {
                return rank;
            }
        }

        return 0;
    }

    /// <inheritdoc />
    public string RoleName(SuiteData suite, string roleId)
        => roleId == Roles.Anyone ? "Anyone"
            : roleId == Roles.SignedIn ? "Signed in"
            : roleId == Roles.Owner ? "Owner"
            : suite.Roles.FirstOrDefault(role => role.Id == roleId)?.Name ?? "";

    /// <inheritdoc />
    public string RoleOf(SuiteData suite, string? userId)
        => userId is null ? Roles.Anyone
            : suite.Members.TryGetValue(userId, out MemberData? member) ? member.RoleId
            : Roles.SignedIn;

    /// <inheritdoc />
    public IReadOnlyList<string> Columns(SuiteData suite, string? userId)
        => userId is not null && suite.Members.TryGetValue(userId, out MemberData? member)
            ? [member.RoleId, .. member.SideRoleIds.Where(id => suite.Roles.Any(role => role.Id == id))]
            : [RoleOf(suite, userId)];

    /// <inheritdoc />
    public bool IsOwner(SuiteData suite, string? userId)
        => RoleOf(suite, userId) == Roles.Owner;

    /// <inheritdoc />
    public IReadOnlyList<string> Requires(ProductData? product, string key)
    {
        if (key.StartsWith(PermissionKeys.Action, StringComparison.Ordinal))
        {
            bool isLocal = product?.Actions.Any(action => PermissionKeys.Action + action.Id == key && !action.IsRemote) == true;
            return isLocal ? [PermissionKeys.SeeChanges, PermissionKeys.SeeFiles] : [PermissionKeys.SeeChanges];
        }

        if (key == PermissionKeys.SeeChanges || key == PermissionKeys.Download || Find(key) is not { IsProduct: true })
        {
            return [];
        }

        return key == PermissionKeys.EditPrompts || key == PermissionKeys.RunAi || key == PermissionKeys.Merge || key == PermissionKeys.ManageActions
            ? [PermissionKeys.SeeChanges, PermissionKeys.SeeFiles]
            : [PermissionKeys.SeeChanges];
    }

    /// <inheritdoc />
    public bool Raw(SuiteData suite, ProductData? product, string roleId, string key)
    {
        if (roleId == Roles.Owner)
        {
            return true;
        }

        bool isAction = key.StartsWith(PermissionKeys.Action, StringComparison.Ordinal);
        bool isProduct = product is not null && (isAction || Find(key) is { IsProduct: true });
        if (!isProduct && (isAction || key == PermissionKeys.EditPermissions || Find(key) is { OwnerOnly: true }))
        {
            return false;
        }

        if (suite.Roles.FirstOrDefault(role => role.Id == roleId) is { IsSide: true } side)
        {
            string baseId = side.BaseRoleId ?? Roles.SignedIn;
            if (side.ProductId is not null && side.ProductId != product?.Id)
            {
                return Raw(suite, product, baseId, key);
            }

            if (isProduct && product!.Cells.GetValueOrDefault(Roles.Cell(roleId, key)) == CellState.Enabled)
            {
                return true;
            }

            return Raw(suite, product, baseId, key)
                || (side.ProductId is null && suite.Ticks.Contains(Roles.Cell(roleId, key)) && !(isProduct && Disabled(suite, product!, baseId, key)));
        }

        IEnumerable<string> below = Ladder(suite).Take(Rank(suite, roleId) + 1);
        if (isProduct)
        {
            if (Disabled(suite, product!, roleId, key))
            {
                return false;
            }

            if (below.Any(id => product!.Cells.GetValueOrDefault(Roles.Cell(id, key)) == CellState.Enabled))
            {
                return true;
            }

            if (isAction || key == PermissionKeys.EditPermissions)
            {
                return false;
            }
        }

        return below.Any(id => suite.Ticks.Contains(Roles.Cell(id, key)));
    }

    /// <inheritdoc />
    public bool Disabled(SuiteData suite, ProductData product, string roleId, string key)
    {
        if (roleId == Roles.Owner)
        {
            return false;
        }

        IReadOnlyList<string> keys = [key, .. Requires(product, key)];
        return Ladder(suite).Skip(Rank(suite, roleId)).Where(id => id != Roles.Owner)
            .Any(id => keys.Any(needed => product.Cells.GetValueOrDefault(Roles.Cell(id, needed)) == CellState.Disabled));
    }

    /// <inheritdoc />
    public bool Granted(SuiteData suite, ProductData? product, string roleId, string key)
        => Raw(suite, product, roleId, key) && Requires(product, key).All(needed => Raw(suite, product, roleId, needed));

    /// <inheritdoc />
    public bool Has(SuiteData suite, string? userId, string key, ProductData? product = null)
        => Columns(suite, userId).Any(column => Granted(suite, product, column, key));

    /// <inheritdoc />
    public bool HasAnywhere(SuiteState suite, string? userId, string key)
        => Has(suite.Data, userId, key) || suite.Products.Any(product => Has(suite.Data, userId, key, product));

    /// <inheritdoc />
    public bool Sees(SuiteData suite, string? userId, ProductData product)
        => Has(suite, userId, PermissionKeys.SeeChanges, product) || Has(suite, userId, PermissionKeys.Download, product);

    /// <inheritdoc />
    public bool SeesSuite(SuiteState suite, string? userId)
        => (userId is not null && suite.Data.Members.ContainsKey(userId))
            || Has(suite.Data, userId, PermissionKeys.SeeChanges)
            || suite.Products.Any(product => Sees(suite.Data, userId, product));

    /// <inheritdoc />
    public IReadOnlyList<string> Can(SuiteData suite, string? userId, ProductData? product = null)
    {
        IEnumerable<string> keys = Definitions.Select(definition => definition.Key)
            .Concat(suite.Engines.Where(engine => !engine.IsLocal).Select(engine => PermissionKeys.Engine + engine.Id))
            .Concat(product?.Actions.Select(action => PermissionKeys.Action + action.Id) ?? []);
        return [.. keys.Where(key => Has(suite, userId, key, product))];
    }

    /// <inheritdoc />
    public bool MayUse(SuiteData suite, string? userId, EngineData engine, ProductData? product = null)
    {
        if (userId is null)
        {
            return false;
        }

        if (!engine.IsLocal)
        {
            return Has(suite, userId, PermissionKeys.UseEngines) || Has(suite, userId, PermissionKeys.Engine + engine.Id);
        }

        if (product is not null && !Has(suite, engine.OwnerId, PermissionKeys.SeeFiles, product))
        {
            return false;
        }

        IReadOnlyList<string> ladder = Ladder(suite);
        return engine.OwnerId == userId
            || Columns(suite, userId).Any(column => engine.RoleIds.Contains(column)
                || ladder.Take(Rank(suite, column) + 1).Any(engine.RoleIds.Contains));
    }

    private PermissionDefinition? Find(string key)
        => Definitions.FirstOrDefault(definition => definition.Key == key);

    private PermissionDefinition Define(string key, string name, int start, bool isProduct, string tooltip, bool ownerOnly = false)
        => new() { Key = key, Name = name, Start = start, IsProduct = isProduct, Tooltip = tooltip, OwnerOnly = ownerOnly };
}
