namespace Markwardt.Portal.Dev;

/// <summary>Says which topics tell that what a page shows changed.</summary>
internal interface IWatches
{
    /// <summary>The topics of what a page shows; only within <see cref="IStore.Run{T}" />.</summary>
    /// <param name="watched">What it shows.</param>
    /// <param name="caller">Who looks. What they may not see wakes them only when it may have been opened to them.</param>
    /// <returns>The topics.</returns>
    IReadOnlyCollection<string> Of(Watched watched, Caller caller);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="access">The permissions.</param>
/// <param name="agents">The agents.</param>
internal sealed class Watches(IStore store, IAccess access, IAgents agents) : IWatches
{
    /// <inheritdoc />
    public IReadOnlyCollection<string> Of(Watched watched, Caller caller)
    {
        string? userId = caller.Id;
        if (watched.RunId is { } runId)
        {
            return store.Suites.FirstOrDefault(suite => suite.Runs.Any(run => run.Id == runId) && access.SeesSuite(suite, userId)) is { } around
                ? [Topics.Run(runId), Topics.Settings(around.Id)]
                : [Topics.Suites];
        }

        if (watched.ChangeId is { } changeId)
        {
            return store.Suites.FirstOrDefault(suite => suite.Changes.Any(change => change.Id == changeId)) is { } around
                && around.Changes.Find(changeId) is { } change && around.Products.Find(change.ProductId) is { } of
                && (access.Has(around.Data, userId, PermissionKeys.SeeChanges, of) || access.Has(around.Data, userId, PermissionKeys.Report, of))
                ? [Topics.Change(changeId), .. Common(around)]
                : [Topics.Suites];
        }

        if (watched.CycleId is { } cycleId)
        {
            return store.Suites.FirstOrDefault(suite => suite.Products.Any(product => product.Cycles.Any(cycle => cycle.Id == cycleId))) is { } around
                && around.Products.First(product => product.Cycles.Any(cycle => cycle.Id == cycleId)) is { } with
                && access.Has(around.Data, userId, PermissionKeys.SeeChanges, with)
                ? [Topics.Cycle(cycleId), Topics.Changes(with.Id), .. Common(around)]
                : [Topics.Suites];
        }

        if (watched.ChatsOfId is { } chatsOf)
        {
            return store.Suites.FirstOrDefault(suite => suite.Changes.Any(change => change.Id == chatsOf) || suite.Lines.Find(chatsOf) is not null) is { } around
                && (around.Changes.Find(chatsOf)?.ProductId ?? around.Lines.Find(chatsOf)?.ProductId) is { } about
                && access.Has(around.Data, userId, PermissionKeys.RunAi, around.Products.Find(about))
                ? [Topics.Chats(chatsOf), .. Common(around)]
                : [Topics.Suites];
        }

        if (watched.JournalsOfId is { } journalsOf)
        {
            // Notes say where the changes they come from stand, which the suite's topic tells.
            return store.Suite(journalsOf) is { } around && access.HasAnywhere(around, userId, PermissionKeys.Develop)
                ? [Topics.Journals(journalsOf), Topics.Suite(journalsOf), Topics.Settings(journalsOf)]
                : [Topics.Suites];
        }

        if (watched.ProductId is { } productId)
        {
            return store.Suites.FirstOrDefault(suite => suite.Products.Find(productId) is not null) is { } around
                && access.Sees(around.Data, userId, around.Products.Find(productId)!)
                ? [Topics.Changes(productId), .. Common(around)]
                : [Topics.Suites];
        }

        if (watched.SuiteId is { } suiteId)
        {
            return Opened(suiteId, caller) is { } suite ? [Topics.Suite(suiteId), .. Common(suite)] : [Topics.Suites];
        }

        if (watched.HelpId is { } helpId)
        {
            return userId is not null && Opened(helpId, caller) is { } suite ? [Topics.Help(helpId, userId), .. Common(suite)] : [Topics.Suites];
        }

        if (watched.IsOwn)
        {
            return userId is null ? [] : [Topics.Own(userId), Topics.Agents, Topics.Suites];
        }

        return
        [
            Topics.Suites,
            .. userId is null ? Array.Empty<string>() : [Topics.Own(userId), Topics.Agents],
            .. store.Suites.Where(suite => access.MayOpen(suite, caller.User)).Select(suite => Topics.Suite(suite.Id)),
        ];
    }

    private SuiteState? Opened(string suiteId, Caller caller)
        => store.Suite(suiteId) is { } suite && access.MayOpen(suite, caller.User) ? suite : null;

    // What every page in a suite shows of it, with the usage of what its agents run on.
    private IEnumerable<string> Common(SuiteState suite)
        => [
            Topics.Settings(suite.Id),
            Topics.Releases(suite.Id),
            Topics.Agents,
            .. suite.Data.Agents.Select(agent => agent.Id).Concat(suite.Data.Added.Keys)
                .SelectMany(id => agents.Leaves(suite, id))
                .SelectMany(group => group).Select(leaf => Topics.Engine(leaf.Engine.Id)).Distinct(),
        ];
}
