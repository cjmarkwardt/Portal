namespace Markwardt.Portal.Dev;

/// <summary>Changes of the permission tables and roles.</summary>
internal interface ITableEditor
{
    /// <summary>The columns of a table.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="productId">The product, or null for the suite's table.</param>
    /// <returns>The ladder followed by the side roles.</returns>
    IReadOnlyList<string> Columns(SuiteData suite, string? productId);

    /// <summary>Gives a new suite its starting roles and ticks.</summary>
    /// <param name="suite">The suite.</param>
    void Start(SuiteData suite);

    /// <summary>Whether a column may ever be given a permission.</summary>
    /// <param name="roleId">The column.</param>
    /// <param name="key">The permission.</param>
    /// <returns>Whether it may.</returns>
    bool Allows(string roleId, string key);

    /// <summary>Ticks or unticks a cell of the suite's table.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="roleId">The column.</param>
    /// <param name="key">The row.</param>
    /// <param name="ticked">The new value.</param>
    void SetSuite(SuiteState suite, string roleId, string key, bool ticked);

    /// <summary>Sets a cell of a product's table within the limits of who changes it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="userId">Who changes it.</param>
    /// <param name="roleId">The column.</param>
    /// <param name="key">The row.</param>
    /// <param name="state">The new value.</param>
    void SetProduct(SuiteState suite, ProductData product, string userId, string roleId, string key, CellState state);

    /// <summary>Whether a user may change a column of a product's table: it is below their own role.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user.</param>
    /// <param name="roleId">The column.</param>
    /// <returns>Whether they may.</returns>
    bool IsBelow(SuiteData suite, string userId, string roleId);

    /// <summary>Adds a role to the ladder, or renames and moves one.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="roleId">The role, or null for a new one.</param>
    /// <param name="name">The name.</param>
    /// <param name="position">Its place among the added roles, 0 the lowest.</param>
    /// <returns>The role.</returns>
    string SaveRole(SuiteState suite, string? roleId, string name, int position);

    /// <summary>Removes a role or side role, with the side roles that branch off it. Nothing changes when a choice is missing.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="roleId">The role.</param>
    /// <param name="memberRoleId">The role its members move to, or signed-in for none; required when any member has the role.</param>
    /// <param name="inviteRoleId">The role the invites given move to, or signed-in for none; required when any are given.</param>
    /// <param name="invites">The invites that stay, all naming the role.</param>
    void RemoveRole(SuiteState suite, string roleId, string? memberRoleId, string? inviteRoleId, IReadOnlyList<InviteData> invites);
}

/// <inheritdoc />
/// <param name="access">The permissions.</param>
internal sealed class TableEditor(IAccess access) : ITableEditor
{
    /// <inheritdoc />
    public IReadOnlyList<string> Columns(SuiteData suite, string? productId)
        => [.. access.Ladder(suite), .. suite.Roles.Where(role => role.IsSide && (role.ProductId is null || role.ProductId == productId)).Select(role => role.Id)];

    /// <inheritdoc />
    public void Start(SuiteData suite)
    {
        string[] names = ["Reporter", "Developer", "Manager"];
        suite.Roles = [.. names.Select(name => new RoleData { Id = Ids.New(), Name = name })];
        for (int index = 0; index < names.Length; index++)
        {
            foreach (PermissionDefinition definition in access.Definitions.Where(definition => definition.Start > 0 && definition.Start <= index + 1))
            {
                suite.Ticks.Add(Roles.Cell(suite.Roles[index].Id, definition.Key));
            }
        }
    }

    /// <inheritdoc />
    public bool Allows(string roleId, string key)
    {
        bool isOpen = key == PermissionKeys.SeeChanges || key == PermissionKeys.SeeFiles || key == PermissionKeys.Download;
        return roleId == Roles.Anyone ? isOpen
            : roleId == Roles.SignedIn ? isOpen || key == PermissionKeys.Report
            : true;
    }

    /// <inheritdoc />
    public void SetSuite(SuiteState suite, string roleId, string key, bool ticked)
    {
        SuiteData data = suite.Data;
        PermissionDefinition? definition = access.Definitions.FirstOrDefault(item => item.Key == key);
        bool isEngine = key.StartsWith(PermissionKeys.Engine, StringComparison.Ordinal)
            && data.Engines.Any(engine => !engine.IsLocal && PermissionKeys.Engine + engine.Id == key);
        if ((definition is null && !isEngine) || definition is { OwnerOnly: true } || key == PermissionKeys.EditPermissions)
        {
            throw new DevException("That cannot be ticked in the suite's table.");
        }

        if (roleId == Roles.Owner || !Columns(data, null).Contains(roleId))
        {
            throw new DevException("That role cannot be changed here.");
        }

        if (ticked && !Allows(roleId, key))
        {
            throw new DevException($"{access.RoleName(data, roleId)} cannot be allowed that.");
        }

        IReadOnlyList<string> ladder = access.Ladder(data);
        bool isSide = !ladder.Contains(roleId);
        if (ticked)
        {
            string[] targets = isSide ? [roleId] : [.. ladder.Skip(access.Rank(data, roleId)).Where(id => id != Roles.Owner)];
            foreach (string target in targets)
            {
                data.Ticks.Add(Roles.Cell(target, key));
                foreach (string needed in access.Requires(null, key).Where(needed => !access.Raw(data, null, target, needed)))
                {
                    data.Ticks.Add(Roles.Cell(target, needed));
                }
            }
        }
        else
        {
            string[] targets = isSide ? [roleId] : [.. ladder.Take(access.Rank(data, roleId) + 1)];
            string[] dropped = [key, .. access.Definitions.Where(item => access.Requires(null, item.Key).Contains(key)).Select(item => item.Key)];
            foreach (string target in targets)
            {
                foreach (string removed in dropped)
                {
                    data.Ticks.Remove(Roles.Cell(target, removed));
                }
            }
        }
    }

    /// <inheritdoc />
    public void SetProduct(SuiteState suite, ProductData product, string userId, string roleId, string key, CellState state)
    {
        SuiteData data = suite.Data;
        bool isAction = key.StartsWith(PermissionKeys.Action, StringComparison.Ordinal);
        bool isRow = isAction
            ? product.Actions.Any(action => action.Kind == ActionKind.Custom && PermissionKeys.Action + action.Id == key)
            : access.Definitions.Any(item => item.Key == key && item.IsProduct);
        bool mayEdit = access.Has(data, userId, PermissionKeys.EditPermissions, product) || (isAction && access.Has(data, userId, PermissionKeys.ManageActions, product));
        if (!mayEdit)
        {
            throw DevException.Forbidden("You may not change this table.");
        }

        if (!isRow || roleId == Roles.Owner || !Columns(data, product.Id).Contains(roleId)
            || state is not (CellState.Inherit or CellState.Enabled or CellState.Disabled))
        {
            throw new DevException("That cell cannot be changed.");
        }

        bool isSide = !access.Ladder(data).Contains(roleId);
        if (isSide && state == CellState.Disabled)
        {
            throw new DevException("A side role only inherits or enables.");
        }

        if (state == CellState.Enabled && !Allows(roleId, key))
        {
            throw new DevException($"{access.RoleName(data, roleId)} cannot be allowed that.");
        }

        Dictionary<string, CellState> cells = new(product.Cells);
        Dictionary<string, bool> before = Grants(suite, product);
        Write(data, product, roleId, key, state, isSide);
        Dictionary<string, bool> after = Grants(suite, product);
        if (access.IsOwner(data, userId))
        {
            return;
        }

        IEnumerable<string> altered = cells.Keys.Union(product.Cells.Keys)
            .Where(cell => cells.GetValueOrDefault(cell, CellState.Inherit) != product.Cells.GetValueOrDefault(cell, CellState.Inherit))
            .Concat(after.Keys.Where(cell => after[cell] != before.GetValueOrDefault(cell)));
        foreach (string cell in altered.ToList())
        {
            string[] parts = cell.Split('|', 2);
            if (!IsBelow(data, userId, parts[0]))
            {
                throw DevException.Forbidden($"That would change {access.RoleName(data, parts[0])}, which is not below your role.");
            }

            if (after.GetValueOrDefault(cell) && !before.GetValueOrDefault(cell) && !access.Has(data, userId, parts[1], product))
            {
                throw DevException.Forbidden("You can only give what you may do yourself.");
            }
        }
    }

    /// <inheritdoc />
    public bool IsBelow(SuiteData suite, string userId, string roleId)
        => access.IsOwner(suite, userId) || access.Rank(suite, roleId) < access.Rank(suite, access.RoleOf(suite, userId));

    /// <inheritdoc />
    public string SaveRole(SuiteState suite, string? roleId, string name, int position)
    {
        SuiteData data = suite.Data;
        List<RoleData> normal = [.. data.Roles.Where(role => !role.IsSide)];
        RoleData role = roleId is null ? new() { Id = Ids.New() } : normal.FirstOrDefault(item => item.Id == roleId) ?? throw DevException.Missing("The role");
        role.Name = name;
        int previous = normal.IndexOf(role);
        normal.Remove(role);
        int place = Math.Clamp(position, 0, normal.Count);
        normal.Insert(place, role);
        data.Roles = [.. normal, .. data.Roles.Where(item => item.IsSide)];
        if (previous == place)
        {
            return role.Id;
        }

        // A role that is new or moved opens nothing that a product's table closed.
        string below = access.Ladder(data)[access.Rank(data, role.Id) - 1];
        foreach (ProductData product in suite.Products)
        {
            foreach (string key in ProductKeys(product).Where(key => access.Disabled(data, product, below, key)))
            {
                product.Cells[Roles.Cell(role.Id, key)] = CellState.Disabled;
            }
        }

        // A role has every permission of the roles below it, which unticking one below must not take away.
        IReadOnlyList<string> ladder = access.Ladder(data);
        foreach (string id in ladder.Skip(2).Where(id => id != Roles.Owner))
        {
            string under = ladder[access.Rank(data, id) - 1];
            foreach (string cell in data.Ticks.Where(cell => cell.StartsWith(under + "|", StringComparison.Ordinal)).ToList())
            {
                data.Ticks.Add(Roles.Cell(id, cell[(under.Length + 1)..]));
            }
        }

        return role.Id;
    }

    /// <inheritdoc />
    public void RemoveRole(SuiteState suite, string roleId, string? memberRoleId, string? inviteRoleId, IReadOnlyList<InviteData> invites)
    {
        SuiteData data = suite.Data;
        RoleData role = data.Roles.FirstOrDefault(item => item.Id == roleId) ?? throw DevException.Missing("The role");
        HashSet<string> removed = [role.Id, .. data.Roles.Where(item => item.BaseRoleId == roleId).Select(item => item.Id)];
        if (!role.IsSide)
        {
            List<MemberData> members = [.. data.Members.Values.Where(member => member.RoleId == roleId)];
            string? memberRole = Replacement(data, roleId, memberRoleId, members.Count > 0);
            string? inviteRole = Replacement(data, roleId, inviteRoleId, invites.Count > 0);
            members.ForEach(member => member.RoleId = memberRole!);
            foreach (InviteData invite in invites)
            {
                invite.RoleId = inviteRole!;
            }
        }

        data.Roles.RemoveAll(item => removed.Contains(item.Id));
        foreach (MemberData member in data.Members.Values)
        {
            member.SideRoleIds.RemoveAll(removed.Contains);
        }

        data.Ticks.RemoveWhere(cell => removed.Any(id => cell.StartsWith(id + "|", StringComparison.Ordinal)));
        foreach (ProductData product in suite.Products)
        {
            foreach (string cell in product.Cells.Keys.Where(cell => removed.Any(id => cell.StartsWith(id + "|", StringComparison.Ordinal))).ToList())
            {
                product.Cells.Remove(cell);
            }
        }

        foreach (EngineData engine in data.Engines)
        {
            engine.RoleIds.ExceptWith(removed);
        }
    }

    private string? Replacement(SuiteData suite, string removedId, string? chosenId, bool isNeeded)
    {
        if (chosenId is null)
        {
            return isNeeded ? throw new DevException("Choose a role to move to, or no role.") : null;
        }

        if (chosenId == removedId || chosenId == Roles.Anyone || !access.Ladder(suite).Contains(chosenId))
        {
            throw new DevException("Choose another role, or no role.");
        }

        return chosenId;
    }

    private IEnumerable<string> ProductKeys(ProductData product)
        => access.Definitions.Where(item => item.IsProduct).Select(item => item.Key)
            .Concat(product.Actions.Where(action => action.Kind == ActionKind.Custom).Select(action => PermissionKeys.Action + action.Id));

    private Dictionary<string, bool> Grants(SuiteState suite, ProductData product)
        => Columns(suite.Data, product.Id)
            .SelectMany(column => ProductKeys(product).Select(key => (Cell: Roles.Cell(column, key), Granted: access.Granted(suite.Data, product, column, key))))
            .ToDictionary(item => item.Cell, item => item.Granted);

    private void Write(SuiteData suite, ProductData product, string roleId, string key, CellState state, bool isSide)
    {
        IReadOnlyList<string> ladder = access.Ladder(suite);
        if (state == CellState.Inherit)
        {
            product.Cells.Remove(Roles.Cell(roleId, key));
            return;
        }

        if (state == CellState.Disabled)
        {
            foreach (string target in ladder.Take(access.Rank(suite, roleId) + 1))
            {
                product.Cells[Roles.Cell(target, key)] = CellState.Disabled;
            }

            return;
        }

        List<string> targets = isSide ? [roleId] : [.. ladder.Skip(access.Rank(suite, roleId)).Where(id => id != Roles.Owner)];
        List<string> missing = [.. access.Requires(product, key).Where(needed => !access.Raw(suite, product, roleId, needed))];
        foreach (string target in targets)
        {
            foreach (string enabled in missing.Prepend(key))
            {
                product.Cells[Roles.Cell(target, enabled)] = CellState.Enabled;
            }
        }
    }
}
