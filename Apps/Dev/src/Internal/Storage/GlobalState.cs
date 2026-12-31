namespace Markwardt.Portal.Dev;

/// <summary>What is kept for all of Dev, in <c>dev.db</c>.</summary>
internal sealed class GlobalState
{
    /// <summary>Creates an empty state.</summary>
    public GlobalState()
        => All = [MetaDocuments, Suites, DeletedSuites, DeletedAccounts, Accounts, Runners, RunnerNames, Engines, ImageEngines, Agents, Notifications, Subscriptions, Outbox, Controls, Uploads];

    /// <summary>Every kind of document.</summary>
    public IReadOnlyList<IDocuments> All { get; }

    /// <summary>Where suites are.</summary>
    public Documents<SuiteEntry> Suites { get; } = new("suite", item => item.Id);

    /// <summary>Deleted suites whose backups are still kept.</summary>
    public Documents<DeletedSuiteData> DeletedSuites { get; } = new("deleted-suite", item => item.Id);

    /// <summary>Deleted accounts.</summary>
    public Documents<DeletedAccountData> DeletedAccounts { get; } = new("deleted-account", item => item.Id);

    /// <summary>Accounts seen.</summary>
    public Documents<AccountData> Accounts { get; } = new("account", item => item.Id);

    /// <summary>Registered runners.</summary>
    public Documents<RunnerData> Runners { get; } = new("computer", item => item.Id);

    /// <summary>Gets the names accounts gave their runners.</summary>
    public Documents<RunnerNameData> RunnerNames { get; } = new("runner-name", item => item.Id);

    /// <summary>Engines, which belong to a person and are on a runner of theirs.</summary>
    public Documents<EngineData> Engines { get; } = new("engine", item => item.Id);

    /// <summary>Image engines.</summary>
    public Documents<ImageEngineData> ImageEngines { get; } = new("image-engine", item => item.Id);

    /// <summary>Personal agents.</summary>
    public Documents<AgentData> Agents { get; } = new("agent", item => item.Id);

    /// <summary>Notifications.</summary>
    public Documents<NotificationData> Notifications { get; } = new("notification", item => item.Id);

    /// <summary>Browsers that get push messages.</summary>
    public Documents<SubscriptionData> Subscriptions { get; } = new("subscription", item => item.Id);

    /// <summary>Requests waiting for the worker.</summary>
    public Documents<OutboxData> Outbox { get; } = new("outbox", item => item.Id);

    /// <summary>Requests waiting for runners.</summary>
    public Documents<ControlData> Controls { get; } = new("control", item => item.Id);

    /// <summary>Gets the files attached lately by those whose uploads are limited.</summary>
    public Documents<UploadData> Uploads { get; } = new("upload", item => item.Id);

    /// <summary>Settings and counters.</summary>
    public MetaData Meta => MetaDocuments.Find("meta") ?? MetaDocuments.Add(new() { Id = "meta" });

    private Documents<MetaData> MetaDocuments { get; } = new("meta", item => item.Id);

    /// <summary>The next number of the queues of requests.</summary>
    /// <returns>The number.</returns>
    public long NextOrder()
        => ++Meta.NextOrder;
}
