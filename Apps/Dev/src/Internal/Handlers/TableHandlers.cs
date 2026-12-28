namespace Markwardt.Portal.Dev;

/// <summary>Requests about roles and permission tables.</summary>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="editor">Changes the tables.</param>
/// <param name="lines">What a change of permissions must not break.</param>
/// <param name="store">The state.</param>
/// <param name="invites">The invite links.</param>
/// <param name="portal">Revokes invite links.</param>
/// <param name="time">Says which links have run out.</param>
internal sealed class TableHandlers(IGuard guard, IAccess access, ITableEditor editor, ILineRules lines, IStore store, IInvites invites, IPortal portal, TimeProvider time) : IHandlers
{
    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Run<GetTable, PermissionTable>(Table);
        rpc.Do<SetCell>(Set);
        rpc.Run<SaveRole, IdResult>(Save);
        rpc.Run<SaveSideRole, IdResult>(SaveSide);
        rpc.Add<PreviewRemoveRole, RoleRemoval>(Preview);
        rpc.Add<RemoveRole, Done>(Remove);
        rpc.Run<GetPersonalTable, PermissionTable>(Personal);
        rpc.Do<SetPersonalCell>(SetPersonal);
    }

    private RoleInfo Column(SuiteData suite, string id)
    {
        RoleData? role = suite.Roles.FirstOrDefault(item => item.Id == id);
        return new()
        {
            Id = id,
            Name = access.RoleName(suite, id),
            Kind = role is { IsSide: true } ? RoleKind.Side
                : id == Roles.Owner ? RoleKind.Owner
                : id == Roles.Anyone ? RoleKind.Anyone
                : id == Roles.SignedIn ? RoleKind.SignedIn
                : RoleKind.Normal,
            BaseRoleId = role?.BaseRoleId,
            ProductId = role?.ProductId,
        };
    }

    private PermissionTable Table(GetTable request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        SuiteData data = suite.Data;
        string userId = caller.Require().Id;
        ProductData? product = request.ProductId is null ? null : suite.Products.Find(request.ProductId) ?? throw DevException.Missing("The product");
        bool editsProduct = product is not null && access.Has(data, userId, PermissionKeys.EditPermissions, product);
        bool editsActions = product is not null && access.Has(data, userId, PermissionKeys.ManageActions, product);
        if (!data.Members.ContainsKey(userId) && !editsProduct && !editsActions)
        {
            throw DevException.Forbidden("Only members see the tables.");
        }

        bool owns = access.IsOwner(data, userId);
        IReadOnlyList<string> columns = editor.Columns(data, product?.Id);
        List<TableRow> rows = [];
        bool isRolling = product?.Kind == ProductKind.Rolling;
        foreach (PermissionDefinition definition in access.Definitions.Where(definition => product is null || (definition.IsProduct && !(isRolling && definition.IsMaintainedOnly))))
        {
            rows.Add(new()
            {
                Key = definition.Key,
                Name = (isRolling ? definition.RollingName : null) ?? definition.Name,
                Tooltip = (isRolling ? definition.RollingTooltip : null) ?? definition.Tooltip,
                OwnerOnly = definition.OwnerOnly,
            });
            if (definition.Key == PermissionKeys.UseEngines)
            {
                rows.AddRange(data.Engines.Where(engine => !engine.IsLocal).Select(engine => new TableRow
                {
                    Key = PermissionKeys.Engine + engine.Id,
                    Name = engine.Name,
                    Tooltip = $"Run AI work on the engine {engine.Name}, without the others. Those who may use engines may use it anyway.",
                }));
            }
        }

        if (product is not null)
        {
            rows.AddRange(product.Actions.Where(action => action.Kind == ActionKind.Custom).Select(action => new TableRow
            {
                Key = PermissionKeys.Action + action.Id,
                Name = action.Name,
                Tooltip = $"Run the {(action.IsRemote ? "remote" : "local")} action {action.Name} ({action.Script}) by hand."
                    + (action.IsRemote ? "" : " It runs the product's code on your computer, so it needs seeing files."),
            }));
        }

        return new()
        {
            Columns = [.. columns.Select(id => Column(data, id))],
            Rows = rows,
            Cells = [.. rows.SelectMany(row => columns.Select(column => Cell(suite, product, userId, owns, editsProduct, editsActions, column, row)))],
            CanEditRoles = owns,
            CanEditSideRoles = product is null ? owns : editsProduct,
        };
    }

    private TableCell Cell(SuiteState suite, ProductData? product, string userId, bool owns, bool editsProduct, bool editsActions, string column, TableRow row)
    {
        SuiteData data = suite.Data;
        bool granted = access.Granted(data, product, column, row.Key);
        CellState state;
        bool canEdit;
        if (product is null)
        {
            bool isSide = data.Roles.Any(role => role.Id == column && role.IsSide);
            bool ticked = column == Roles.Owner || (isSide ? data.Ticks.Contains(Roles.Cell(column, row.Key)) : access.Raw(data, null, column, row.Key));
            state = ticked ? CellState.Ticked : CellState.Unticked;
            canEdit = owns && column != Roles.Owner && !row.OwnerOnly && row.Key != PermissionKeys.EditPermissions && (ticked || editor.Allows(column, row.Key));
        }
        else
        {
            state = column == Roles.Owner ? CellState.Inherit : product.Cells.GetValueOrDefault(Roles.Cell(column, row.Key), CellState.Inherit);
            bool mayEdit = editsProduct || (editsActions && row.Key.StartsWith(PermissionKeys.Action, StringComparison.Ordinal));
            canEdit = mayEdit && column != Roles.Owner && editor.IsBelow(data, userId, column) && (granted || editor.Allows(column, row.Key));
        }

        return new() { RoleId = column, Key = row.Key, State = state, IsGranted = granted, CanEdit = canEdit };
    }

    private void Set(SetCell request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        string userId = caller.Require().Id;
        if (request.ProductId is null)
        {
            guard.Require(suite, caller, PermissionKeys.EditRoles);
            editor.SetSuite(suite, request.RoleId, request.Key, request.State is CellState.Ticked or CellState.Enabled);
        }
        else
        {
            ProductData product = suite.Products.Find(request.ProductId) ?? throw DevException.Missing("The product");
            editor.SetProduct(suite, product, userId, request.RoleId, request.Key, request.State);
        }

        // A change that would break what a product may use is refused, and undone with it.
        lines.Check(suite);
    }

    private string Name(SuiteData suite, string name, string? roleId)
    {
        name = name.Trim();
        if (name.Length is 0 or > 40 || suite.Roles.Any(role => role.Id != roleId && role.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            || new[] { "Anyone", "Signed in", "Owner" }.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            throw new DevException("A role needs a name of its own, of up to 40 characters.");
        }

        return name;
    }

    private IdResult Save(SaveRole request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        guard.Require(suite, caller, PermissionKeys.EditRoles);
        string id = editor.SaveRole(suite, request.RoleId, Name(suite.Data, request.Name, request.RoleId), request.Position);
        lines.Check(suite);
        return new() { Id = id };
    }

    private void RequireSide(SuiteState suite, Caller caller, string? productId, string baseId)
    {
        if (productId is null)
        {
            guard.Require(suite, caller, PermissionKeys.EditRoles);
            return;
        }

        ProductData product = suite.Products.Find(productId) ?? throw DevException.Missing("The product");
        guard.Require(suite, caller, PermissionKeys.EditPermissions, product);
        if (!editor.IsBelow(suite.Data, caller.Require().Id, baseId))
        {
            throw DevException.Forbidden("Only side roles of roles below yours.");
        }
    }

    private IdResult SaveSide(SaveSideRole request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        SuiteData data = suite.Data;
        if (!access.Ladder(data).Contains(request.BaseRoleId) || request.BaseRoleId == Roles.Anyone || request.BaseRoleId == Roles.Owner)
        {
            throw new DevException("A side role branches off a role other than Anyone and Owner.");
        }

        RoleData role;
        if (request.RoleId is null)
        {
            RequireSide(suite, caller, request.ProductId, request.BaseRoleId);
            role = new() { Id = Ids.New(), IsSide = true, ProductId = request.ProductId };
            data.Roles.Add(role);
        }
        else
        {
            role = data.Roles.FirstOrDefault(item => item.Id == request.RoleId && item.IsSide) ?? throw DevException.Missing("The side role");
            RequireSide(suite, caller, role.ProductId, role.BaseRoleId!);
            RequireSide(suite, caller, role.ProductId, request.BaseRoleId);
        }

        role.Name = Name(data, request.Name, role.Id);
        role.BaseRoleId = request.BaseRoleId;
        lines.Check(suite);
        return new() { Id = role.Id };
    }

    private async Task<RoleRemoval> Preview(PreviewRemoveRole request, Caller caller, CancellationToken cancellation = default)
    {
        DateTimeOffset taken = time.GetUtcNow();
        IReadOnlyList<PortalInvite> links = await invites.Sync(cancellation);
        return await store.Run(
            () =>
            {
                (SuiteState suite, RoleData role) = Removing(request.SuiteId, request.RoleId, caller);
                (List<InviteData> moved, List<InviteData> revoked, _) = Naming(suite.Data, role.Id, caller.Require(), links, taken);
                return new RoleRemoval
                {
                    Members = suite.Data.Members.Values.Count(member => member.RoleId == role.Id),
                    InviteLinks = moved.Count,
                    RevokedLinks = revoked.Count,
                    SideRoles = [.. suite.Data.Roles.Where(side => side.BaseRoleId == role.Id).Select(side => new RemovedSideRole
                    {
                        Name = side.Name,
                        ProductName = side.ProductId is null ? null : suite.Products.Find(side.ProductId)?.Name,
                        Holders = suite.Data.Members.Values.Count(member => member.SideRoleIds.Contains(side.Id)),
                    })],
                };
            },
            cancellation);
    }

    private async Task<Done> Remove(RemoveRole request, Caller caller, CancellationToken cancellation = default)
    {
        DateTimeOffset taken = time.GetUtcNow();
        IReadOnlyList<PortalInvite> links = await invites.Sync(cancellation);
        await store.Run(
            () =>
            {
                (SuiteState suite, RoleData role) = Removing(request.SuiteId, request.RoleId, caller);
                PortalUser user = caller.Require();
                (List<InviteData> moved, List<InviteData> revoked, List<InviteData> spent) = Naming(suite.Data, role.Id, user, links, taken);
                editor.RemoveRole(suite, role.Id, request.ReplacementRoleId, request.InviteRoleId, moved);

                // A moved link gives its role on the say of whoever chose it, since its maker may not be able to give that.
                moved.ForEach(invite => invite.MakerId = user.Id);
                foreach (InviteData invite in revoked.Concat(spent))
                {
                    suite.Data.Invites.Remove(invite);
                    store.Defer(token => portal.Invites.Revoke(invite.Id, token));
                }

                lines.Check(suite);
            },
            cancellation);
        return new();
    }

    private (SuiteState Suite, RoleData Role) Removing(string suiteId, string roleId, Caller caller)
    {
        SuiteState suite = guard.Suite(suiteId, caller);
        RoleData role = suite.Data.Roles.FirstOrDefault(item => item.Id == roleId) ?? throw DevException.Missing("The role");
        if (role.IsSide)
        {
            RequireSide(suite, caller, role.ProductId, role.BaseRoleId!);
        }
        else
        {
            guard.Require(suite, caller, PermissionKeys.EditRoles);
        }

        return (suite, role);
    }

    // The invites naming a role: those the remover can stand behind, those they cannot, and those nobody can use any more.
    private (List<InviteData> Moved, List<InviteData> Revoked, List<InviteData> Spent) Naming(SuiteData suite, string roleId, PortalUser remover, IReadOnlyList<PortalInvite> links, DateTimeOffset taken)
    {
        Dictionary<string, PortalInvite> usable = links.Where(link => link.UsesLeft is not <= 0 && !(link.Expires <= taken)).ToDictionary(link => link.Id);
        List<InviteData> naming = [.. suite.Invites.Where(invite => invite.RoleId == roleId)];
        List<InviteData> open = [.. naming.Where(invite => usable.ContainsKey(invite.Id))];
        List<InviteData> moved = [.. open.Where(invite => !usable[invite.Id].AllowsSignUp || remover.Can("invite"))];
        return (moved, [.. open.Except(moved)], [.. naming.Except(open)]);
    }

    private IReadOnlyList<string> PersonalColumns(SuiteData suite)
        => [.. access.Ladder(suite).Skip(2), .. suite.Roles.Where(role => role.IsSide).Select(role => role.Id)];

    private PermissionTable Personal(GetPersonalTable request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        string userId = caller.Require().Id;
        List<EngineData> own = [.. suite.Data.Engines.Where(engine => engine.IsLocal && engine.OwnerId == userId)];
        IReadOnlyList<string> columns = PersonalColumns(suite.Data);
        return new()
        {
            Columns = [.. columns.Select(id => Column(suite.Data, id))],
            Rows = [.. own.Select(engine => new TableRow
            {
                Key = PermissionKeys.Engine + engine.Id,
                Name = engine.Name,
                Tooltip = $"Who besides you may run AI work on {engine.Name}, on your computer and at your expense. With no tick only you use it.",
            })],
            Cells = [.. own.SelectMany(engine => columns.Select(column => new TableCell
            {
                RoleId = column,
                Key = PermissionKeys.Engine + engine.Id,
                State = engine.RoleIds.Contains(column) ? CellState.Ticked : CellState.Unticked,
                IsGranted = engine.RoleIds.Contains(column),
                CanEdit = true,
            }))],
        };
    }

    private void SetPersonal(SetPersonalCell request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        string userId = caller.Require().Id;
        EngineData engine = suite.Data.Engines.FirstOrDefault(item => item.Id == request.EngineId && item.IsLocal && item.OwnerId == userId)
            ?? throw DevException.Missing("The engine");
        if (!PersonalColumns(suite.Data).Contains(request.RoleId))
        {
            throw new DevException("That role cannot be ticked.");
        }

        IReadOnlyList<string> ladder = access.Ladder(suite.Data);
        bool isSide = !ladder.Contains(request.RoleId);
        int rank = access.Rank(suite.Data, request.RoleId);
        if (request.Ticked)
        {
            engine.RoleIds.UnionWith(isSide ? [request.RoleId] : ladder.Skip(rank));
        }
        else
        {
            engine.RoleIds.ExceptWith(isSide ? [request.RoleId] : ladder.Take(rank + 1));
        }
    }
}
