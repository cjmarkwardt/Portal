namespace Markwardt.Portal.Dev;

/// <summary>Requests about members and invite links.</summary>
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="roles">Who may give which role.</param>
/// <param name="lines">The line rules.</param>
/// <param name="invites">The invite links.</param>
/// <param name="portal">The portal.</param>
/// <param name="people">The users.</param>
/// <param name="time">The clock.</param>
/// <param name="removals">Takes out agents that may no longer be in a suite.</param>
/// <param name="notifier">Takes back what was told to those removed.</param>
internal sealed class MemberHandlers(IStore store, IGuard guard, IAccess access, IRoleLimits roles, ILineRules lines, IInvites invites, [FromKeyedServices(DevModule.Key)] IPortal portal, IPeople people, TimeProvider time, IRemovals removals, INotifier notifier) : IHandlers
{
    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Add<GetMembers, MembersView>(Members);
        rpc.Do<AddMember>(Add);
        rpc.Do<SetMemberRole>(Set);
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

            // It would replace the roles that the one being looked at is below.
            if (access.Assumed(suite.Data, user.Id) is not null)
            {
                throw DevException.Forbidden("Go back to your own role first.");
            }

            // An owner is one everywhere, so roles set on products go.
            suite.Data.Members[user.Id] = new() { Role = Role.Owner };
            suite.Data.Banned.Remove(user.Id);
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
                SuiteData data = suite.Data;
                string userId = caller.Require().Id;
                ProductData? product = Named(suite, caller, request.ProductId);
                bool canManage = access.Has(data, userId, PermissionKeys.ManageMembers);
                if (!access.IsMember(data, userId) && !access.HasAnywhere(suite, userId, PermissionKeys.ManageMembers))
                {
                    throw DevException.Forbidden("Only members see the members.");
                }

                bool manages = access.Has(data, userId, PermissionKeys.ManageMembers, product);
                bool seesBans = product is null && canManage && access.RoleOf(data, userId) >= Role.Manager;
                IReadOnlyList<Role> Given(ProductData? on)
                    => [.. Enum.GetValues<Role>().Where(role => roles.MayGive(data, userId, role, on))];
                return new MembersView
                {
                    Members = [.. data.Members.Select(pair => new Member
                        {
                            User = people.Person(pair.Key, data, product),
                            Role = pair.Value.Role,
                            ProductRole = product is not null && pair.Value.ProductRoles.TryGetValue(product.Id, out Role own) ? own : null,
                            Overrides = product is not null ? [] : [.. pair.Value.ProductRoles
                                .Select(item => (Product: suite.Products.Find(item.Key), Role: item.Value))
                                .Where(item => item.Product is not null && access.Sees(data, userId, item.Product))
                                .Select(item => new MemberOverride { ProductName = item.Product!.Name, Role = item.Role })
                                .OrderBy(item => item.ProductName)],
                            Roles = manages && roles.MayManage(data, userId, pair.Key, product) ? Given(product) : [],
                            CanRemove = canManage && roles.MayManage(data, userId, pair.Key),
                            CanBan = product is null && roles.MayBan(data, userId, pair.Key),
                        })
                        .OrderByDescending(member => member.ProductRole ?? member.Role).ThenBy(member => member.User.Name)],
                    Roles = canManage ? Given(null) : [],
                    Invites = !canManage ? [] : [.. links.Join(data.Invites, link => link.Id, invite => invite.Id, (link, invite) => new SuiteInvite
                    {
                        Id = link.Id,
                        Url = link.Url,
                        Role = invite.Role,
                        UsesLeft = link.UsesLeft,
                        Expires = link.Expires,
                    }).Where(invite => invite.UsesLeft is not <= 0 && !(invite.Expires <= time.GetUtcNow()))],
                    Addable = !canManage ? [] : [.. people.All.Where(user => !data.Members.ContainsKey(user.Id) && !data.Banned.Contains(user.Id)).Select(user => people.Person(user.Id)).OrderBy(person => person.Name)],
                    Banned = !seesBans ? [] : [.. data.Banned.Select(id => people.Person(id)).OrderBy(person => person.Name)],
                    BannedAddresses = !seesBans ? [] : [.. data.AddressBans.Values
                        .Select(ban => new BannedAddress { Id = ban.Id, User = people.Person(ban.UserId), LastUsed = ban.LastUsed })
                        .OrderBy(item => item.User.Name).ThenByDescending(item => item.LastUsed)],
                    Trackers = !canManage || access.RoleOf(data, userId) < Role.Manager ? []
                        : [.. data.TrackerIds.Where(id => people.Known(id) is not null && !data.Banned.Contains(id)).Select(id => people.Person(id, data, product)).OrderBy(person => person.Name)],
                    CanManage = canManage,
                };
            },
            cancellation);
    }

    // The one product of a single product suite has the suite's roles, so naming it names the suite.
    private ProductData? Named(SuiteState suite, Caller caller, string? productId)
        => productId is null || suite.Sole?.Id == productId ? null
            : suite.Products.Find(productId) is { } product && access.Sees(suite.Data, caller.Id, product) ? product
            : throw DevException.Missing("The product");

    private SuiteState Managing(string suiteId, Caller caller, Role role)
    {
        SuiteState suite = guard.Suite(suiteId, caller);
        guard.Require(suite, caller, PermissionKeys.ManageMembers);
        if (!Enum.IsDefined(role) || !roles.MayGive(suite.Data, caller.Require().Id, role))
        {
            throw DevException.Forbidden("You may not give that role.");
        }

        return suite;
    }

    private void Add(AddMember request, Caller caller)
    {
        SuiteState suite = Managing(request.SuiteId, caller, request.Role);
        if (people.Find(request.UserId) is null)
        {
            throw DevException.Missing("The user");
        }

        if (suite.Data.Banned.Contains(request.UserId))
        {
            throw new DevException("They are banned. Unban them first.");
        }

        if (!suite.Data.Members.TryAdd(request.UserId, new() { Role = request.Role }))
        {
            throw new DevException("They are already a member.");
        }

        suite.Data.TrackerIds.Add(request.UserId);

        lines.Check(suite);
    }

    private void Set(SetMemberRole request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        SuiteData data = suite.Data;
        string userId = caller.Require().Id;
        MemberData member = data.Members.GetValueOrDefault(request.UserId) ?? throw DevException.Missing("The member");
        ProductData? product = Named(suite, caller, request.ProductId);
        guard.Require(suite, caller, PermissionKeys.ManageMembers, product);
        if (!roles.MayManage(data, userId, request.UserId, product))
        {
            throw DevException.Forbidden("Their role is not below yours.");
        }

        // With no role named, a product goes back to the suite's.
        Role role = request.Role ?? (product is not null ? member.Role : throw new DevException("Choose a role."));
        if (!Enum.IsDefined(role) || !roles.MayGive(data, userId, role, product))
        {
            throw DevException.Forbidden("You may not give that role.");
        }

        if (product is null)
        {
            member.Role = role;
        }
        else if (request.Role is null)
        {
            member.ProductRoles.Remove(product.Id);
        }
        else
        {
            member.ProductRoles[product.Id] = role;
        }

        RequireOwner(data);
        lines.Check(suite);
        removals.Prune(suite);
    }

    private void Remove(RemoveMember request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        string userId = caller.Require().Id;
        if (request.UserId != userId)
        {
            guard.Require(suite, caller, PermissionKeys.ManageMembers);
            if (!roles.MayManage(suite.Data, userId, request.UserId))
            {
                throw DevException.Forbidden("Their role is not below yours.");
            }
        }

        if (!suite.Data.Members.Remove(request.UserId))
        {
            throw DevException.Missing("The member");
        }

        RequireOwner(suite.Data);
        removals.Prune(suite);
        notifier.Withdraw(suite, request.UserId);
    }

    private void RequireOwner(SuiteData data)
    {
        if (data.Members.Values.All(member => member.Role != Role.Owner))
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

        await store.Run(() => Managing(request.SuiteId, caller, request.Role), cancellation);
        PortalInvite link = await portal.Invites.Create(
            new()
            {
                Uses = request.Uses,
                Expires = request.Expires,
                AllowsSignUp = true,
                ReturnPath = $"/_/suites/{request.SuiteId}",
            },
            cancellation);
        await store.Run(() => Managing(request.SuiteId, caller, request.Role).Data.Invites.Add(new() { Id = link.Id, Role = request.Role, MakerId = user.Id }), cancellation);
        return new() { Text = link.Url };
    }

    private async Task<Done> Revoke(RevokeInvite request, Caller caller, CancellationToken cancellation = default)
    {
        await store.Run(
            () =>
            {
                SuiteState suite = guard.Suite(request.SuiteId, caller);
                InviteData invite = suite.Data.Invites.FirstOrDefault(item => item.Id == request.InviteId) ?? throw DevException.Missing("The invite");

                guard.Require(suite, caller, PermissionKeys.ManageMembers);
                if (!roles.MayGive(suite.Data, caller.Require().Id, invite.Role))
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
