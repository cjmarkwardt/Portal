namespace Markwardt.Portal.Dev;

/// <summary>Requests about members and invite links.</summary>
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="roles">Who may give which role.</param>
/// <param name="invites">The invite links.</param>
/// <param name="portal">The portal.</param>
/// <param name="people">The users.</param>
/// <param name="time">The clock.</param>
internal sealed class MemberHandlers(IStore store, IGuard guard, IAccess access, IRoleLimits roles, IInvites invites, IPortal portal, IPeople people, TimeProvider time) : IHandlers
{
    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Add<GetMembers, MembersView>(Members);
        rpc.Do<AddMember>(Add);
        rpc.Do<SetMemberRoles>(Set);
        rpc.Do<RemoveMember>(Remove);
        rpc.Add<CreateInvite, TextResult>(Invite);
        rpc.Add<RevokeInvite, Done>(Revoke);
        rpc.Do<TakeOwnership>((request, caller) =>
        {
            PortalUser user = caller.Require();
            SuiteState suite = store.Suite(request.SuiteId) ?? throw DevException.Missing("The suite");
            if (!user.IsAdmin)
            {
                throw DevException.Forbidden("Only a portal admin can do that.");
            }

            if (suite.Data.Members.TryGetValue(user.Id, out MemberData? member))
            {
                member.RoleId = Roles.Owner;
            }
            else
            {
                suite.Data.Members[user.Id] = new() { RoleId = Roles.Owner };
            }
        });
    }

    private async Task<MembersView> Members(GetMembers request, Caller caller, CancellationToken cancellation = default)
    {
        await invites.Sync(cancellation);
        IReadOnlyList<PortalInvite> links = await portal.Invites.List(cancellation);
        return await store.Run(
            () =>
            {
                SuiteState suite = guard.Suite(request.SuiteId, caller);
                string userId = caller.Require().Id;
                bool canManage = access.Has(suite.Data, userId, PermissionKeys.ManageMembers);
                bool canAssign = access.HasAnywhere(suite, userId, PermissionKeys.AssignRoles);
                if (!suite.Data.Members.ContainsKey(userId) && !canManage && !canAssign)
                {
                    throw DevException.Forbidden("Only members see the members.");
                }

                IReadOnlyList<string> ladder = access.Ladder(suite.Data);
                return new MembersView
                {
                    Members = [.. suite.Data.Members.Select(pair => new Member
                        {
                            User = people.Person(pair.Key),
                            Email = canManage ? people.Find(pair.Key)?.Email ?? "" : "",
                            RoleId = pair.Value.RoleId,
                            SideRoleIds = pair.Value.SideRoleIds,
                            CanManage = (canManage || canAssign) && roles.MayManage(suite, userId, pair.Key),
                        })
                        .OrderByDescending(member => access.Rank(suite.Data, member.RoleId)).ThenBy(member => member.User.Name)],
                    Roles = [.. ladder.Skip(1).Concat(suite.Data.Roles.Where(role => role.IsSide).Select(role => role.Id)).Select(id =>
                    {
                        RoleData? role = suite.Data.Roles.FirstOrDefault(item => item.Id == id);
                        return new RoleInfo
                        {
                            Id = id,
                            Name = access.RoleName(suite.Data, id),
                            Kind = role is { IsSide: true } ? RoleKind.Side : id == Roles.Owner ? RoleKind.Owner : id == Roles.SignedIn ? RoleKind.SignedIn : RoleKind.Normal,
                            BaseRoleId = role?.BaseRoleId,
                            ProductId = role?.ProductId,
                            CanAssign = (canManage || canAssign) && roles.MayGive(suite, userId, id),
                        };
                    })],
                    Invites = !canManage ? [] : [.. links.Join(suite.Data.Invites, link => link.Id, invite => invite.Id, (link, invite) => new SuiteInvite
                    {
                        Id = link.Id,
                        Url = link.Url,
                        RoleId = invite.RoleId,
                        UsesLeft = link.UsesLeft,
                        Expires = link.Expires,
                        NeedsApproval = link.NeedsApproval,
                        AllowsNewAccounts = link.AllowsSignUp,
                    }).Where(invite => invite.UsesLeft is not <= 0 && !(invite.Expires <= time.GetUtcNow()))],
                    Addable = !canManage ? [] : [.. people.All.Where(user => !suite.Data.Members.ContainsKey(user.Id)).Select(user => people.Person(user.Id)).OrderBy(person => person.Name)],
                    CanManage = canManage,
                    CanAssign = canAssign,
                };
            },
            cancellation);
    }

    private SuiteState Managing(string suiteId, Caller caller, string roleId)
    {
        SuiteState suite = guard.Suite(suiteId, caller);
        guard.Require(suite, caller, PermissionKeys.ManageMembers);
        if (!access.Ladder(suite.Data).Contains(roleId) || roleId == Roles.Anyone || roleId == Roles.SignedIn || !roles.MayGive(suite, caller.Require().Id, roleId))
        {
            throw DevException.Forbidden("You may not give that role.");
        }

        return suite;
    }

    private void Add(AddMember request, Caller caller)
    {
        SuiteState suite = Managing(request.SuiteId, caller, request.RoleId);
        if (people.Find(request.UserId) is null)
        {
            throw DevException.Missing("The user");
        }

        if (!suite.Data.Members.TryAdd(request.UserId, new() { RoleId = request.RoleId }))
        {
            throw new DevException("They are already a member.");
        }
    }

    private void Set(SetMemberRoles request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        SuiteData data = suite.Data;
        string userId = caller.Require().Id;
        MemberData member = data.Members.GetValueOrDefault(request.UserId) ?? throw DevException.Missing("The member");
        ProductData? product = request.ProductId is null ? null : suite.Products.Find(request.ProductId) ?? throw DevException.Missing("The product");
        guard.Require(suite, caller, PermissionKeys.AssignRoles, product);
        if (!roles.MayManage(suite, userId, request.UserId))
        {
            throw DevException.Forbidden("Their role is not below yours.");
        }

        if (request.SideRoleIds.Any(id => !data.Roles.Any(role => role.Id == id && role.IsSide && (product is null || role.ProductId == product.Id))))
        {
            throw new DevException("That side role cannot be given here.");
        }

        HashSet<string> wanted = [.. request.SideRoleIds];
        if (product is not null)
        {
            // In a product's table only that product's side roles are given and taken.
            wanted.UnionWith(member.SideRoleIds.Where(id => data.Roles.FirstOrDefault(role => role.Id == id)?.ProductId != product.Id));
        }

        HashSet<string> altered = [.. wanted];
        altered.SymmetricExceptWith(member.SideRoleIds);
        if (product is null && request.RoleId != member.RoleId)
        {
            if (!access.Ladder(data).Contains(request.RoleId) || request.RoleId == Roles.Anyone || request.RoleId == Roles.SignedIn || !roles.MayGive(suite, userId, request.RoleId))
            {
                throw DevException.Forbidden("You may not give that role.");
            }

            altered.Add(request.RoleId);
        }

        if (altered.Any(id => !roles.MayGive(suite, userId, id)))
        {
            throw DevException.Forbidden("You may not give or take that role.");
        }

        if (product is null)
        {
            member.RoleId = request.RoleId;
        }

        member.SideRoleIds = [.. wanted];
        RequireOwner(data);
    }

    private void Remove(RemoveMember request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        string userId = caller.Require().Id;
        if (request.UserId != userId)
        {
            guard.Require(suite, caller, PermissionKeys.ManageMembers);
            if (!roles.MayManage(suite, userId, request.UserId))
            {
                throw DevException.Forbidden("Their role is not below yours.");
            }
        }

        if (!suite.Data.Members.Remove(request.UserId))
        {
            throw DevException.Missing("The member");
        }

        RequireOwner(suite.Data);
    }

    private void RequireOwner(SuiteData data)
    {
        if (data.Members.Values.All(member => member.RoleId != Roles.Owner))
        {
            throw new DevException("A suite needs an owner.");
        }
    }

    private async Task<TextResult> Invite(CreateInvite request, Caller caller, CancellationToken cancellation = default)
    {
        PortalUser user = caller.Require();
        if (request.Uses <= 0 || request.Expires <= time.GetUtcNow())
        {
            throw new DevException("An invite needs uses above zero and an end in the future.");
        }

        await store.Run(() => Managing(request.SuiteId, caller, request.RoleId), cancellation);
        PortalInvite link = await portal.Invites.Create(
            new()
            {
                Uses = request.Uses,
                Expires = request.Expires,
                NeedsApproval = request.NeedsApproval,
                AllowsSignUp = user.Can("invite"),
                ReturnPath = $"/suites/{request.SuiteId}",
            },
            cancellation);
        await store.Run(() => Managing(request.SuiteId, caller, request.RoleId).Data.Invites.Add(new() { Id = link.Id, RoleId = request.RoleId, MakerId = user.Id }), cancellation);
        return new() { Text = link.Url };
    }

    private async Task<Done> Revoke(RevokeInvite request, Caller caller, CancellationToken cancellation = default)
    {
        await store.Run(
            () =>
            {
                SuiteState suite = guard.Suite(request.SuiteId, caller);
                InviteData invite = suite.Data.Invites.FirstOrDefault(item => item.Id == request.InviteId) ?? throw DevException.Missing("The invite");

                // Revoking is also allowed for a role no invite could be made for now, as after its role was removed.
                guard.Require(suite, caller, PermissionKeys.ManageMembers);
                if (!roles.MayGive(suite, caller.Require().Id, invite.RoleId))
                {
                    throw DevException.Forbidden("You may not give that role.");
                }

                suite.Data.Invites.Remove(invite);
            },
            cancellation);
        await portal.Invites.Revoke(request.InviteId, cancellation);
        return new();
    }
}
