namespace Markwardt.Portal.Dev;

/// <summary>
/// The Dev module.
/// </summary>
internal sealed class DevModule : IPortalModule
{
    /// <summary>Gets the module's identifier, by which its classes take the portal's services.</summary>
    internal const string Key = "dev";

    /// <inheritdoc />
    public PortalManifest Manifest { get; } = new()
    {
        Id = Key,
        Name = "Dev",
        Description = "Collaborate on a suite of products: discuss work, have the AI do it and release it.",
        Open = true,
        Worker = "Markwardt.Portal.Dev.Worker.dll",
        PublicPaths = ["/*"],
        LoopbackPorts = DevRoutes.LocalPorts,
        Settings =
        [
            new() { Id = "daily-upload-mb", Name = "Daily Attachment Limit (MB)", Description = "What an account or address below Developer in a suite may attach in 24 hours, over all suites.", Default = "200" },
            new() { Id = "weekly-upload-mb", Name = "Weekly Attachment Limit (MB)", Description = "The same over 7 days.", Default = "500" },
        ],
        NoticeKinds = NoticeKinds.All,
        Permissions = [new() { Id = "create-suites", Name = "Create Suites", Description = "Create suites." }],
        DataGroups =
        [
            new() { Id = "repositories", Name = "Repositories" },
            new() { Id = "releases", Name = "Release Files" },
            new() { Id = "attachments", Name = "Attachments" },
            new() { Id = "backups", Name = "Suite Backups", IsOptional = true },
        ],
        Roles = [new() { Id = "creator", Name = "Creator", Description = "Creates suites.", Permissions = ["create-suites"] }],
    };

    /// <inheritdoc />
    public void Add(IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IDatabase, Database>();
        services.AddSingleton<IVersions, Versions>();
        services.AddSingleton<ITopics, Topics>();
        services.AddSingleton<IWatches, Watches>();
        services.AddSingleton<IStore, Store>();
        services.AddSingleton<IPeople, People>();
        services.AddSingleton<IAccess, Access>();
        services.AddSingleton<IVisits, Visits>();
        services.AddSingleton<IAccessUpgrade, AccessUpgrade>();
        services.AddSingleton<IAgentUpgrade, AgentUpgrade>();
        services.AddSingleton<ILevelUpgrade, LevelUpgrade>();
        services.AddSingleton<ICycleUpgrade, CycleUpgrade>();
        services.AddSingleton<IImageModelUpgrade, ImageModelUpgrade>();
        services.AddSingleton<ILineRules, LineRules>();
        services.AddSingleton<IRoleLimits, RoleLimits>();
        services.AddSingleton<IGitTokens, GitTokens>();
        services.AddSingleton<IGitRepositories, GitRepositories>();
        services.AddSingleton<IGitLimits, GitLimits>();
        services.AddSingleton<IUrlIds, UrlIds>();
        services.AddSingleton<IAddresses, Addresses>();
        services.AddSingleton<IRollingLines, RollingLines>();
        services.AddSingleton<IGuard, Guard>();
        services.AddSingleton<IAttachments, Attachments>();
        services.AddKeyedSingleton<IPartUploads>(Key, (provider, _) => new IPartUploads.Factory().Create(provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IInvites, Invites>();
        services.AddSingleton<IWorkerClient, WorkerClient>();
        services.AddSingleton<IOutbox, Outbox>();
        services.AddSingleton<IEventProcessor, EventProcessor>();
        services.AddSingleton<INotifier, Notifier>();
        services.AddSingleton<IEngineLimits, EngineLimits>();
        services.AddSingleton<IRunnerLink, RunnerLink>();
        services.AddSingleton<IRunnerAsks, RunnerAsks>();
        services.AddSingleton<IEngineRules, EngineRules>();
        services.AddSingleton<IEngines, Engines>();
        services.AddSingleton<IVoices, Voices>();
        services.AddSingleton<IPostLimits, PostLimits>();
        services.AddSingleton<IUploadLimits, UploadLimits>();
        services.AddSingleton<IFolderSizes, FolderSizes>();
        services.AddSingleton<ICompactor, Compactor>();
        services.AddSingleton<IBriefs, Briefs>();
        services.AddSingleton<IJournals, Journals>();
        services.AddSingleton<IChangeDescriber, ChangeDescriber>();
        services.AddSingleton<ILabelAdviser, LabelAdviser>();
        services.AddSingleton<IJobs, Jobs>();
        services.AddSingleton<ISideChats, SideChats>();
        services.AddSingleton<IBehind, Behind>();
        services.AddSingleton<IDependencies, Dependencies>();
        services.AddSingleton<IChangeMachine, ChangeMachine>();
        services.AddSingleton<IAgents, Agents>();
        services.AddSingleton<IRemovals, Removals>();
        services.AddSingleton<IAgentPauses, AgentPauses>();
        services.AddSingleton<IAgentViews, AgentViews>();
        services.AddSingleton<IChangeFactory, ChangeFactory>();
        services.AddSingleton<ICycleTexts, CycleTexts>();
        services.AddSingleton<ICycles, Cycles>();
        services.AddSingleton<IPins, Pins>();
        services.AddSingleton<IFreeUpdates, FreeUpdates>();
        services.AddSingleton<IProductFactory, ProductFactory>();
        services.AddSingleton<IProductNames, ProductNames>();
        services.AddSingleton<IUnfinishedSuites, UnfinishedSuites>();
        services.AddSingleton<IImports, Imports>();
        services.AddSingleton<IProductMaker, ProductMaker>();
        services.AddSingleton<IReleaseScripts, ReleaseScripts>();
        services.AddSingleton<IDeployments, Deployments>();
        services.AddSingleton<IReleases, Releases>();
        services.AddSingleton<IActions, Actions>();
        services.AddSingleton<IViews, Views>();
        services.AddSingleton<IChatViews, ChatViews>();
        services.AddSingleton<ICycleViews, CycleViews>();
        services.AddSingleton<ISuiteFolders, SuiteFolders>();
        services.AddSingleton<IBackups, Backups>();
        services.AddSingleton<IMaintenance, Maintenance>();
        services.AddSingleton<IAccountRemoval, AccountRemoval>();
        services.AddSingleton<ILegacyUpgrade, LegacyUpgrade>();
        services.AddSingleton<IAccountStop, AccountStop>();
        services.AddSingleton<IAccountExport, AccountExport>();
        services.AddSingleton<IPausing, Pausing>();
        services.AddKeyedSingleton<IPortalModuleHooks, DevHooks>(Key);
        services.AddSingleton<IBrowser, Browser>();
        services.AddSingleton<IPairing, Pairing>();
        services.AddSingleton<IRunnerDownloads, RunnerDownloads>();
        services.AddSingleton<IImageExchanges, ImageExchanges>();
        services.AddSingleton<IRunnerService, RunnerService>();
        services.AddSingleton<IScheduler, Scheduler>();
        services.AddSingleton<IHelpDesk, HelpDesk>();
        services.AddSingleton<IHelpGuide, HelpGuide>();
        services.AddSingleton<IRpc, Rpc>();
        services.AddSingleton<IHandlers, DevHandlers>();
        services.AddSingleton<IHandlers, SuiteHandlers>();
        services.AddSingleton<IHandlers, BackupHandlers>();
        services.AddSingleton<IHandlers, AddressHandlers>();
        services.AddSingleton<IHandlers, SingleHandlers>();
        services.AddSingleton<IHandlers, MemberHandlers>();
        services.AddSingleton<IHandlers, BanHandlers>();
        services.AddSingleton<IHandlers, EngineHandlers>();
        services.AddSingleton<IHandlers, AgentHandlers>();
        services.AddSingleton<IHandlers, InstructionHandlers>();
        services.AddSingleton<IHandlers, LabelHandlers>();
        services.AddSingleton<IHandlers, JournalHandlers>();
        services.AddSingleton<IHandlers, ProductHandlers>();
        services.AddSingleton<IHandlers, ChangeHandlers>();
        services.AddSingleton<IHandlers, CommentHandlers>();
        services.AddSingleton<IHandlers, CycleHandlers>();
        services.AddSingleton<IHandlers, WorkHandlers>();
        services.AddSingleton<IHandlers, SideChatHandlers>();
        services.AddSingleton<IHandlers, ReleaseHandlers>();
        services.AddSingleton<IHandlers, ActionHandlers>();
        services.AddSingleton<IHandlers, FileHandlers>();
        services.AddSingleton<IHandlers, GitHandlers>();
        services.AddSingleton<IHandlers, RunnerHandlers>();
        services.AddSingleton<IHandlers, HelpHandlers>();
        services.AddSingleton<IWeb, Web>();
        services.AddSingleton<IEndpoints, PageEndpoints>();
        services.AddSingleton<IEndpoints, RunnerEndpoints>();
        services.AddSingleton<IEndpoints, ReleaseEndpoints>();
        services.AddSingleton<IEndpoints, GitEndpoints>();
        services.AddKeyedTransient<IHostedService, WorkerService>(Key);
        services.AddKeyedTransient<IHostedService, SchedulerService>(Key);
    }

    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        foreach (IEndpoints group in endpoints.ServiceProvider.GetServices<IEndpoints>())
        {
            group.Map(endpoints);
        }

        // An unknown address of the API is not a page of the web app.
        endpoints.Map("_/api/{**rest}", () => Results.Json(new Dictionary<string, string> { ["error"] = "There is no such address." }, DevJson.Options, statusCode: StatusCodes.Status404NotFound)).AllowAnonymous();
    }
}
