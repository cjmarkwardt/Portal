namespace Markwardt.Portal.Dev.Tests;

/// <summary>The Dev module with a fake portal, worker and clock, and a suite with one product and a user in every role.</summary>
internal sealed class Rig : IAsyncDisposable
{
    public static readonly string AppUrl = "https://portal.test/dev";

    private readonly Dictionary<string, PortalUser> users = new();

    private Rig(string folder)
        => Folder = folder;

    public string Folder { get; }

    public ManualTime Time { get; } = new();

    public FakeWorker Worker { get; } = new();

    public List<PortalInvite> Invites { get; } = [];

    public WebApplication App { get; private set; } = null!;

    public string SuiteId { get; private set; } = "";

    public string ProductId { get; private set; } = "";

    public string LineId { get; private set; } = "";

    public IStore Store => Get<IStore>();

    public static async Task<Rig> Create(ProductKind kind = ProductKind.Maintained, bool listen = false, string? socket = null)
    {
        Rig rig = new(Directory.CreateTempSubdirectory("dev-server-test-").FullName);
        rig.AddUser("owner", "create-suites", "settings", "invite");
        foreach (string id in (string[])["reporter", "developer", "manager", "outsider"])
        {
            rig.AddUser(id);
        }

        rig.Start(listen, socket);
        rig.SuiteId = (await rig.Send("owner", new CreateSuite { Name = "Suite", Location = Path.Combine(rig.Folder, "suite"), BackupLocation = Path.Combine(rig.Folder, "backup") })).Id;
        foreach ((string user, Role role) in ((string, Role)[])[("reporter", Role.Reporter), ("developer", Role.Developer), ("manager", Role.Manager)])
        {
            await rig.Send("owner", new AddMember { SuiteId = rig.SuiteId, UserId = user, Role = role });
        }

        await rig.AddEngine();
        rig.ProductId = (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "App", Kind = kind })).Id;
        rig.LineId = (await rig.Send("owner", new GetProduct { ProductId = rig.ProductId })).Lines[0].Id;
        return rig;
    }

    /// <summary>Gives the suite, which starts with none, a default engine with what the worker offers.</summary>
    public async Task AddEngine()
    {
        ModelList offered = await Get<IWorkerClient>().Send(new ListProviderModels { Provider = ProviderKind.Claude });
        string[] efforts = ["medium", "low", "high"];
        IReadOnlyList<ModelOption> models = offered.Models.Count > 0
            ? [.. offered.Models.Where(model => model.Version is null)]
            : [.. new[] { "sonnet", "opus", "haiku" }.Select(model => new ModelOption { Name = model, Efforts = efforts })];
        await Store.Run(() =>
        {
            SuiteData data = Store.Suite(SuiteId)!.Data;
            EngineData engine = new() { Id = Ids.New(), Name = "Claude", Provider = ProviderKind.Claude, Models = [.. models], LimitPeriodHours = 24 };
            data.Engines.Add(engine);
            data.DefaultEngineId = engine.Id;
        });
    }

    /// <summary>Starts the module again from what it saved.</summary>
    public async Task Restart()
    {
        await App.DisposeAsync();
        Start(false, null);
    }

    public PortalUser AddUser(string id, params string[] permissions)
        => users[id] = new() { Id = id, Email = $"{id}@example.test", Name = id, IsVerified = true, Permissions = permissions };

    public PortalUser AddUser(string id, bool isAdmin)
        => users[id] = AddUser(id) with { IsAdmin = isAdmin };

    public T Get<T>()
        where T : notnull
        => App.Services.GetRequiredService<T>();

    public Task<T> Send<T>(string? user, IRequest<T> request, Assumption? assumption = null)
        => Get<IRpc>().Send(request, new() { User = user is null ? null : users[user], AppUrl = AppUrl, PortalUrl = "https://portal.test/", Assumption = assumption });

    /// <summary>Sends a request as someone who has taken on a lower role in the suite.</summary>
    public Task<T> As<T>(string user, Role role, IRequest<T> request)
        => Send(user, request, new() { UserId = user, SuiteId = SuiteId, Role = role });

    public async Task Pump()
        => await Get<IEventProcessor>().Pump();

    public async Task Tick()
    {
        await Get<IScheduler>().Tick();
        await Get<IScheduler>().Settle();
    }

    public Task<ChangeView> Change(string id, string user = "owner")
        => Send(user, new GetChange { ChangeId = id });

    public async Task<string> Report(string user = "reporter", string text = "Something is wrong\nWith details.")
        => (await Send(user, new ReportChange { ProductId = ProductId, LineId = LineId, Discussion = text, Prompt = text })).Id;

    /// <summary>The work or merge job last started for a change.</summary>
    public StartJob Job(string changeId, JobKind kind = JobKind.Work)
        => Worker.Of<StartJob>().Last(job => job.ChangeId == changeId && job.Kind == kind);

    /// <summary>Has the worker start and complete the job last started for a change.</summary>
    public async Task Complete(string changeId, JobKind kind = JobKind.Work, string summary = "Done.")
    {
        StartJob job = Job(changeId, kind);
        Worker.Emit(job.JobId, WorkerEventKind.Started);
        Worker.Emit(job.JobId, WorkerEventKind.Completed, item => item with { Text = summary, Commit = "commit-" + job.JobId, HasChanges = true });
        await Pump();
    }

    /// <summary>A change taken all the way into its line.</summary>
    public async Task<string> Merged()
    {
        string id = await Report();
        await Send("developer", new SendPrompt { ChangeId = id, Text = "Fix it." });
        await Complete(id);
        await Send("developer", new SetComplete { ChangeId = id, Complete = true });
        await Send("developer", new MergeChange { ChangeId = id });
        await Complete(id, JobKind.Merge);
        return id;
    }

    public async ValueTask DisposeAsync()
    {
        await App.DisposeAsync();
        Directory.Delete(Folder, true);
    }

    private void Start(bool listen, string? socket)
    {
        Mock<IPortalUsers> directory = new();
        directory.Setup(item => item.List(It.IsAny<CancellationToken>())).ReturnsAsync(() => [.. users.Values]);
        Mock<IPortalInvites> invites = new();
        invites.Setup(item => item.List(It.IsAny<CancellationToken>())).ReturnsAsync(() => [.. Invites]);
        Mock<IPortal> portal = new();
        portal.Setup(item => item.Users).Returns(directory.Object);
        portal.Setup(item => item.Invites).Returns(invites.Object);
        portal.Setup(item => item.DataFolder).Returns(Path.Combine(Folder, "data"));
        portal.Setup(item => item.App(It.IsAny<CancellationToken>())).ReturnsAsync(new PortalAppDetails { Id = "dev", Name = "Dev", Url = AppUrl, PortalUrl = "https://portal.test/" });

        portal.Setup(item => item.WorkerSocket).Returns(socket);

        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production", ContentRootPath = Folder });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton<IStartupFilter>(new Identity(users));
        App = PortalSetup.Build(
            new DevModule(),
            builder,
            new() { AppId = "dev", AppName = "Dev", DataFolder = Path.Combine(Folder, "data"), IsHosted = true },
            _ => portal.Object,
            services =>
            {
                // With a socket the module talks to the real worker behind it.
                if (socket is null)
                {
                    services.AddSingleton<IWorkerClient>(Worker);
                }

                services.AddSingleton<TimeProvider>(Time);

                // Tests drive the worker's events and what is due themselves.
                foreach (ServiceDescriptor hosted in services.Where(item => item.ImplementationType == typeof(WorkerService) || item.ImplementationType == typeof(SchedulerService)).ToList())
                {
                    services.Remove(hosted);
                }
            });
        Get<IEventProcessor>();
        if (listen)
        {
            App.Start();
        }
    }

    /// <summary>Stands in for the portal: says who a request is from, by a header of the test's.</summary>
    private sealed class Identity(IReadOnlyDictionary<string, PortalUser> users) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
            => app =>
            {
                app.Use((context, proceed) =>
                {
                    string name = context.Request.Headers["X-Test-User"].ToString();
                    context.Features.Set(new PortalIdentity { User = users.GetValueOrDefault(name), PortalUrl = "https://portal.test/", AppUrl = AppUrl });
                    return proceed(context);
                });
                next(app);
            };
    }
}
