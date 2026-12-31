namespace Markwardt.Portal.Dev;

/// <summary>
/// The Dev module.
/// </summary>
internal sealed class DevModule : IPortalModule
{
    /// <inheritdoc />
    public void Add(WebApplicationBuilder builder)
    {
        IServiceCollection services = builder.Services;
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IDatabase, Database>();
        services.AddSingleton<IStore, Store>();
        services.AddSingleton<IPeople, People>();
        services.AddSingleton<IAccess, Access>();
        services.AddSingleton<IVisits, Visits>();
        services.AddSingleton<IAccessUpgrade, AccessUpgrade>();
        services.AddSingleton<IAgentUpgrade, AgentUpgrade>();
        services.AddSingleton<ILineRules, LineRules>();
        services.AddSingleton<IRoleLimits, RoleLimits>();
        services.AddSingleton<IUrlIds, UrlIds>();
        services.AddSingleton<IAddresses, Addresses>();
        services.AddSingleton<IRollingLines, RollingLines>();
        services.AddSingleton<IGuard, Guard>();
        services.AddSingleton<IAttachments, Attachments>();
        services.AddSingleton<IPartUploads>(provider => new IPartUploads.Factory().Create(provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IInvites, Invites>();
        services.AddSingleton<IWorkerClient, WorkerClient>();
        services.AddSingleton<IOutbox, Outbox>();
        services.AddSingleton<IEventProcessor, EventProcessor>();
        services.AddSingleton<IPushSender, PushSender>();
        services.AddSingleton<INotifier, Notifier>();
        services.AddSingleton<IEngineLimits, EngineLimits>();
        services.AddSingleton<IRunnerLink, RunnerLink>();
        services.AddSingleton<IRunnerAsks, RunnerAsks>();
        services.AddSingleton<IEngineRules, EngineRules>();
        services.AddSingleton<IEngines, Engines>();
        services.AddSingleton<IVoices, Voices>();
        services.AddSingleton<IPostLimits, PostLimits>();
        services.AddSingleton<IUploadLimits, UploadLimits>();
        services.AddSingleton<ICompactor, Compactor>();
        services.AddSingleton<IBriefs, Briefs>();
        services.AddSingleton<IChangeDescriber, ChangeDescriber>();
        services.AddSingleton<ILabelAdviser, LabelAdviser>();
        services.AddSingleton<IJobs, Jobs>();
        services.AddSingleton<IBehind, Behind>();
        services.AddSingleton<IDependencies, Dependencies>();
        services.AddSingleton<IChangeMachine, ChangeMachine>();
        services.AddSingleton<IAgents, Agents>();
        services.AddSingleton<IRemovals, Removals>();
        services.AddSingleton<IAgentViews, AgentViews>();
        services.AddSingleton<IChangeFactory, ChangeFactory>();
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
        services.AddSingleton<ISuiteFolders, SuiteFolders>();
        services.AddSingleton<IBackups, Backups>();
        services.AddSingleton<IMaintenance, Maintenance>();
        services.AddSingleton<IAccountRemoval, AccountRemoval>();
        services.AddSingleton<ILegacyUpgrade, LegacyUpgrade>();
        services.AddSingleton<IAccountStop, AccountStop>();
        services.AddSingleton<IAccountExport, AccountExport>();
        services.AddSingleton<IPausing, Pausing>();
        services.AddSingleton<IPortalModuleHooks, DevHooks>();
        services.AddSingleton<IBrowser, Browser>();
        services.AddSingleton<IPairing, Pairing>();
        services.AddSingleton<IRunnerDownloads, RunnerDownloads>();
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
        services.AddSingleton<IHandlers, ProductHandlers>();
        services.AddSingleton<IHandlers, ChangeHandlers>();
        services.AddSingleton<IHandlers, WorkHandlers>();
        services.AddSingleton<IHandlers, ReleaseHandlers>();
        services.AddSingleton<IHandlers, ActionHandlers>();
        services.AddSingleton<IHandlers, FileHandlers>();
        services.AddSingleton<IHandlers, RunnerHandlers>();
        services.AddSingleton<IHandlers, HelpHandlers>();
        services.AddSingleton<IWeb, Web>();
        services.AddSingleton<IEndpoints, PageEndpoints>();
        services.AddSingleton<IEndpoints, RunnerEndpoints>();
        services.AddSingleton<IEndpoints, ReleaseEndpoints>();
        services.AddSingleton<IHostedService, WorkerService>();
        services.AddSingleton<IHostedService, SchedulerService>();
    }

    /// <inheritdoc />
    public void Use(WebApplication app)
    {
        // Set ahead of the web app's own policy: its pages also talk to the runner on the viewer's computer.
        string runner = string.Join(' ', DevRoutes.LocalPorts.Select(port => $"http://127.0.0.1:{port}"));
        string policy = $"default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; media-src 'self' blob:; connect-src 'self' {runner}; object-src 'none'; base-uri 'self'; frame-ancestors 'none'";
        app.Use((context, next) =>
        {
            context.Response.Headers.ContentSecurityPolicy = policy;
            return next(context);
        });

        foreach (IEndpoints endpoints in app.Services.GetServices<IEndpoints>())
        {
            endpoints.Map(app);
        }

        // An unknown address of the API is not a page of the web app.
        app.Map("api/{**rest}", () => Results.Json(new Dictionary<string, string> { ["error"] = "There is no such address." }, DevJson.Options, statusCode: StatusCodes.Status404NotFound)).AllowAnonymous();
        app.MapPortalClient();
    }
}
