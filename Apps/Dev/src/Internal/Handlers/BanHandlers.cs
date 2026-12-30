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
/// <param name="notifier">The notifications.</param>
internal sealed class BanHandlers(IGuard guard, IAccess access, IRoleLimits roles, IPeople people, IRemovals removals, IChangeMachine machine, IReleases releases, IActions actions, IHelpDesk desk, INotifier notifier) : IHandlers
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
            if (!Managing(request.SuiteId, caller).Data.BannedAddresses.Remove(request.Address))
            {
                throw DevException.Missing("The ban");
            }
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
        foreach (string address in data.UsedAddresses.GetValueOrDefault(userId)?.Keys.ToList() ?? [])
        {
            data.BannedAddresses.TryAdd(address, userId);
        }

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
                machine.CutOff(suite, job, "Its engine's owner was banned.");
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
        notifier.Withdraw(suite, userId);
    }
}
