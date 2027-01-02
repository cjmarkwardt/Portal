namespace Markwardt.Portal.Dev;

/// <summary>Requests about banning accounts and addresses from a suite.</summary>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="roles">Who may ban whom.</param>
/// <param name="people">The users.</param>
/// <param name="removals">Takes out agents that may no longer be in a suite.</param>
/// <param name="machine">The change states.</param>
/// <param name="releases">The releases.</param>
/// <param name="actions">The runs.</param>
/// <param name="desk">The help chats.</param>
/// <param name="chats">The side chats.</param>
/// <param name="notifier">The notifications.</param>
/// <param name="time">The clock.</param>
internal sealed class BanHandlers(IGuard guard, IAccess access, IRoleLimits roles, IPeople people, IRemovals removals, IChangeMachine machine, IReleases releases, IActions actions, IHelpDesk desk, ISideChats chats, INotifier notifier, TimeProvider time) : IHandlers
{
    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Do<BanUser>(Ban);
        rpc.Do<UnbanUser>((request, caller) =>
        {
            if (!Managing(request.SuiteId, caller).Data.Banned.Remove(request.UserId))
            {
                throw DevException.Missing("The ban");
            }
        });
        rpc.Do<UnbanAddress>((request, caller) =>
        {
            Dictionary<string, AddressBanData> bans = Managing(request.SuiteId, caller).Data.AddressBans;
            string hash = bans.FirstOrDefault(item => item.Value.Id == request.AddressId).Key ?? throw DevException.Missing("The ban");
            bans.Remove(hash);
        });
    }

    private SuiteState Managing(string suiteId, Caller caller)
    {
        SuiteState suite = guard.Suite(suiteId, caller);
        return access.Has(suite.Data, caller.Require().Id, PermissionKeys.ManageMembers) && access.RoleOf(suite.Data, caller.Id) >= Role.Manager
            ? suite
            : throw DevException.Forbidden("That takes a manager.");
    }

    private void Ban(BanUser request, Caller caller)
    {
        SuiteState suite = Managing(request.SuiteId, caller);
        SuiteData data = suite.Data;
        string userId = request.UserId;
        if (people.Find(userId) is null && !data.Members.ContainsKey(userId))
        {
            throw DevException.Missing("The user");
        }

        if (data.Banned.Contains(userId))
        {
            throw new DevException("They are already banned.");
        }

        if (!roles.MayBan(data, caller.Require().Id, userId))
        {
            throw DevException.Forbidden("You may only ban those whose role is below yours.");
        }

        data.Banned.Add(userId);
        foreach ((string hash, DateTimeOffset used) in data.UsedAddresses.GetValueOrDefault(userId)?.ToList() ?? [])
        {
            data.AddressBans.TryAdd(hash, new() { Id = Ids.New(), UserId = userId, LastUsed = used, Banned = time.GetUtcNow() });
        }

        data.TrackerIds.Remove(userId);

        data.Members.Remove(userId);
        removals.Prune(suite);
        TakeBack(suite, userId, caller.Require().Id);
    }

    // What the account has under way in the suite, or left to be told of it.
    private void TakeBack(SuiteState suite, string userId, string byId)
    {
        foreach (JobData job in suite.Jobs.Where(job => job.OwnerId == userId).ToList())
        {
            if (job.ReleaseId is null)
            {
                machine.CutOff(suite, job, "Its text engine's owner was banned.");
            }
            else
            {
                releases.CutOff(suite, job);
            }
        }

        foreach (RunData run in suite.Runs.Where(run => run.UserId == userId && run.State is RunState.Waiting or RunState.Running).ToList())
        {
            actions.Stop(suite, run, byId);
        }

        desk.Stop(suite.Id, userId);
        suite.Help.Remove(userId);
        chats.DeletePrivate(suite, userId);
        notifier.Withdraw(suite, userId);
    }
}
