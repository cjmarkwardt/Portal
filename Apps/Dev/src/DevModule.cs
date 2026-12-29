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
        services.AddSingleton<IAccessUpgrade, AccessUpgrade>();
        services.AddSingleton<ILineRules, LineRules>();
        services.AddSingleton<IRoleLimits, RoleLimits>();
        services.AddSingleton<IUrlIds, UrlIds>();
        services.AddSingleton<IAddresses, Addresses>();
        services.AddSingleton<IRollingLines, RollingLines>();
        services.AddSingleton<IGuard, Guard>();
        services.AddSingleton<IAttachments, Attachments>();
        services.AddSingleton<IInvites, Invites>();
        services.AddSingleton<IWorkerClient, WorkerClient>();
        services.AddSingleton<IOutbox, Outbox>();
        services.AddSingleton<IEventProcessor, EventProcessor>();
        services.AddSingleton<IPushSender, PushSender>();
        services.AddSingleton<INotifier, Notifier>();
        services.AddSingleton<IEngineLimits, EngineLimits>();
        services.AddSingleton<IBriefs, Briefs>();
        services.AddSingleton<IChangeDescriber, ChangeDescriber>();
        services.AddSingleton<ILabelAdviser, LabelAdviser>();
        services.AddSingleton<IJobs, Jobs>();
        services.AddSingleton<IBehind, Behind>();
        services.AddSingleton<IDependencies, Dependencies>();
        services.AddSingleton<IChangeMachine, ChangeMachine>();
        services.AddSingleton<IChangeFactory, ChangeFactory>();
        services.AddSingleton<IPins, Pins>();
        services.AddSingleton<IFreeUpdates, FreeUpdates>();
        services.AddSingleton<IProductFactory, ProductFactory>();
        services.AddSingleton<IProductNames, ProductNames>();
        services.AddSingleton<IUnfinishedSuites, UnfinishedSuites>();
        services.AddSingleton<IImports, Imports>();
        services.AddSingleton<IProductMaker, ProductMaker>();
        services.AddSingleton<IReleases, Releases>();
        services.AddSingleton<IActions, Actions>();
        services.AddSingleton<IViews, Views>();
        services.AddSingleton<IFolderAccess, FolderAccess>();
        services.AddSingleton<IFolderBrowser, FolderBrowser>();
        services.AddSingleton<ISuiteFolders, SuiteFolders>();
        services.AddSingleton<IBackups, Backups>();
        services.AddSingleton<IBrowser, Browser>();
        services.AddSingleton<IPairing, Pairing>();
        services.AddSingleton<IRunnerDownloads, RunnerDownloads>();
        services.AddSingleton<IComputerModels, ComputerModels>();
        services.AddSingleton<IRunnerService, RunnerService>();
        services.AddSingleton<IScheduler, Scheduler>();
        services.AddSingleton<IRpc, Rpc>();
        services.AddSingleton<IHandlers, DevHandlers>();
        services.AddSingleton<IHandlers, SuiteHandlers>();
        services.AddSingleton<IHandlers, AddressHandlers>();
        services.AddSingleton<IHandlers, SingleHandlers>();
        services.AddSingleton<IHandlers, MemberHandlers>();
        services.AddSingleton<IHandlers, EngineHandlers>();
        services.AddSingleton<IHandlers, InstructionHandlers>();
        services.AddSingleton<IHandlers, LabelHandlers>();
        services.AddSingleton<IHandlers, ProductHandlers>();
        services.AddSingleton<IHandlers, ChangeHandlers>();
        services.AddSingleton<IHandlers, WorkHandlers>();
        services.AddSingleton<IHandlers, ReleaseHandlers>();
        services.AddSingleton<IHandlers, ActionHandlers>();
        services.AddSingleton<IHandlers, FileHandlers>();
        services.AddSingleton<IHandlers, ComputerHandlers>();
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
        foreach (IEndpoints endpoints in app.Services.GetServices<IEndpoints>())
        {
            endpoints.Map(app);
        }

        // An unknown address of the API is not a page of the web app.
        app.Map("api/{**rest}", () => Results.Json(new Dictionary<string, string> { ["error"] = "There is no such address." }, DevJson.Options, statusCode: StatusCodes.Status404NotFound)).AllowAnonymous();
        app.MapPortalClient();
    }
}
