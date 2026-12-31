namespace Markwardt.Portal.Dev;

/// <summary>Brings those who joined by a suite's invite links into it.</summary>
internal interface IInvites
{
    /// <summary>Adds new joiners, and revokes links whose maker may no longer manage members.</summary>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    Task<IReadOnlyList<PortalInvite>> Sync(CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="portal">The portal.</param>
/// <param name="roles">Who may give which role.</param>
/// <param name="access">The permissions.</param>
/// <param name="people">The users.</param>
internal sealed class Invites(IStore store, [FromKeyedServices(DevModule.Key)] IPortal portal, IRoleLimits roles, IAccess access, IPeople people) : IInvites
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<PortalInvite>> Sync(CancellationToken cancellation = default)
    {
        if (!await store.Run(() => store.Suites.Any(suite => suite.Data.Invites.Count > 0), cancellation))
        {
            return [];
        }

        Dictionary<string, PortalInvite> links = (await portal.Invites.List(cancellation)).ToDictionary(invite => invite.Id);
        await people.Refresh(cancellation: cancellation);
        await store.Run(
            () => access.Actual(() =>
            {
                foreach (SuiteState suite in store.Suites)
                {
                    foreach (InviteData invite in suite.Data.Invites.ToList())
                    {
                        if (!links.TryGetValue(invite.Id, out PortalInvite? link))
                        {
                            continue;
                        }

                        // The links of one who is disabled wait with them.
                        if (people.Find(invite.MakerId) is null && people.Known(invite.MakerId) is not null)
                        {
                            continue;
                        }

                        if (people.Find(invite.MakerId) is not { } maker || !access.Has(suite.Data, maker.Id, PermissionKeys.ManageMembers)
                            || !roles.MayGive(suite.Data, maker.Id, invite.Role))
                        {
                            suite.Data.Invites.Remove(invite);
                            store.Defer(token => portal.Invites.Revoke(invite.Id, token));
                            continue;
                        }

                        // Banned accounts are noted as joined too, so that being unbanned gives them no role.
                        foreach (string userId in link.Joined.Where(invite.Joined.Add).Where(id => !suite.Data.Banned.Contains(id)))
                        {
                            suite.Data.Members.TryAdd(userId, new() { Role = invite.Role });
                            suite.Data.TrackerIds.Add(userId);
                        }
                    }
                }

                return true;
            }),
            cancellation);
        return [.. links.Values];
    }
}
