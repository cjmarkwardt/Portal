namespace Markwardt.Portal.Dev.Tests;

/// <summary>
/// The Dev module with a fake portal, worker and clock, and a suite with one product and a user in every role. The
/// owner has an engine on a runner of the rig's, and a shared agent of it that is the suite's default.
/// </summary>
internal sealed class Rig : IAsyncDisposable
{
    public static readonly string AppUrl = "https://portal.test/dev";

    private readonly Dictionary<string, PortalUser> users = new();
    private readonly CancellationTokenSource stopping = new();

    private Rig(string folder)
    {
        Folder = folder;
        Spaces = new(Path.Combine(folder, "spaces"));
        Runner = new(this);
        Worker.Elsewhere = Runner.Keep;

        // What a runner sends back is taken in by the worker, which here says what the runner's event said.
        Worker.Answers[typeof(ApplyWork)] = request => Runner.Result((ApplyWork)request) ?? new CheckpointResult { Commit = "applied", HasChanges = true };
        Worker.Answers[typeof(ApplyUpdate)] = request => Runner.Result(((ApplyUpdate)request).Work) ?? new CheckpointResult { Commit = "applied", HasChanges = true };
        Worker.Answers[typeof(ApplyMerge)] = request => Runner.Result(((ApplyMerge)request).Work) is { } result
            ? new MergeOutcome { Commit = result.Commit, HasChanges = result.HasChanges }
            : new MergeOutcome { Commit = "applied", HasChanges = true };
        Worker.Answers[typeof(PrepareUpdate)] = request => new PreparedUpdate { Commit = "prepared", Prompt = ((PrepareUpdate)request).Prompt };
    }

    public string Folder { get; }

    public FakeSpaces Spaces { get; }

    /// <summary>Whether the portal is in maintenance.</summary>
    public bool InMaintenance { get; set; }

    /// <summary>Whether the version running is staying, or the update to it can still be undone.</summary>
    public bool IsSettled { get; set; } = true;

    /// <summary>The accounts that may not sign in: disabled, or not yet confirmed.</summary>
    public HashSet<string> Disabled { get; } = [];

    public ManualTime Time { get; } = new();

    /// <summary>The module's settings that an administrator filled in.</summary>
    public Dictionary<string, string?> Settings { get; } = new();

    public FakeWorker Worker { get; } = new();

    public RigRunner Runner { get; }

    /// <summary>The owner's engine on the rig's runner.</summary>
    public string EngineId { get; private set; } = "";

    /// <summary>The owner's agent, which is the suite's default.</summary>
    public string AgentId { get; private set; } = "";

    public List<PortalInvite> Invites { get; } = [];

    public WebApplication App { get; private set; } = null!;

    public string SuiteId { get; private set; } = "";

    public string ProductId { get; private set; } = "";

    public string LineId { get; private set; } = "";

    public IStore Store => Get<IStore>();

    public static async Task<Rig> Create(ProductKind kind = ProductKind.Maintained, bool listen = false, string? socket = null)
    {
        Rig rig = new(Directory.CreateTempSubdirectory("dev-server-test-").FullName);
        rig.AddUser("owner", "create-suites");
        foreach (string id in (string[])["reporter", "developer", "manager", "outsider"])
        {
            rig.AddUser(id);
        }

        rig.Start(listen, socket);
        rig.SuiteId = (await rig.Send("owner", new CreateSuite { Name = "Suite" })).Id;
        foreach ((string user, Role role) in ((string, Role)[])[("reporter", Role.Reporter), ("developer", Role.Developer), ("manager", Role.Manager)])
        {
            await rig.Send("owner", new AddMember { SuiteId = rig.SuiteId, UserId = user, Role = role });
        }

        await rig.AddDefaultAgent();
        rig.ProductId = (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "App", Kind = kind })).Id;
        rig.LineId = (await rig.Send("owner", new GetProduct { ProductId = rig.ProductId })).Lines[0].Id;
        return rig;
    }

    /// <summary>Registers the rig's runner and gives the suite a default agent of an engine on it.</summary>
    public async Task AddDefaultAgent()
    {
        Runner.Id = (await RunnerRig.Register(this, "owner", "Rig")).Id;
        EngineId = await AddEngine("Claude");
        AgentId = await AddAgent("Daily", "owner", [[EngineId]]);
    }

    /// <summary>Puts an engine of a user on a runner, by default the rig's, without the requests that would.</summary>
    public async Task<string> AddEngine(string name, string owner = "owner", string? runnerId = null, ProviderKind provider = ProviderKind.Claude)
    {
        string[] efforts = ["low", "medium", "high"];
        string id = Ids.New();
        await Store.Run(() => Store.Global.Engines.Add(new()
        {
            Id = id,
            Name = name,
            Provider = provider,
            OwnerId = owner,
            ComputerId = runnerId ?? Runner.Id,
            SignInId = Ids.New(),
            Offered = [.. new[] { "sonnet", "opus", "haiku" }.Select(model => new ModelOption { Name = model, Efforts = efforts })],
        }));
        return id;
    }

    /// <summary>A new agent of engines, in groups that take turns and fall back, each with the model sonnet.</summary>
    public AgentInfo Named(string name, IReadOnlyList<IReadOnlyList<string>> groups, string? effort = "medium")
        => new()
        {
            Id = "",
            Name = name,
            Groups = [.. groups.Select(group => (IReadOnlyList<AgentTarget>)[.. group.Select(engine => new AgentTarget { EngineId = engine, Model = "sonnet", Effort = effort })])],
        };

    /// <summary>A personal agent of engines, added to the suite and by default shared with it.</summary>
    public Task<string> AddAgent(string name, string user, IReadOnlyList<IReadOnlyList<string>> groups, bool isShared = true)
        => AddAgent(Named(name, groups), user, isShared);

    /// <summary>A personal agent, added to the suite and by default shared with it.</summary>
    public async Task<string> AddAgent(AgentInfo agent, string user, bool isShared = true)
    {
        string id = (await Send(user, new SaveAgent { Agent = agent })).Id;
        await Send(user, new AddSuiteAgent { SuiteId = SuiteId, AgentId = id, IsShared = isShared });
        return id;
    }

    /// <summary>Starts the module again from what it saved.</summary>
    public async Task Restart()
    {
        await App.DisposeAsync();
        Start(false, null);
    }

    /// <summary>Starts a listening module again at the address it had, with the worker it had.</summary>
    /// <param name="socket">The worker's socket.</param>
    public async Task RestartListening(string socket)
    {
        string url = App.Urls.First();
        await App.DisposeAsync();
        Start(true, socket, url);
    }

    public PortalUser AddUser(string id, params string[] permissions)
        => users[id] = new() { Id = id, Email = $"{id}@example.test", Name = id, IsVerified = true, Permissions = permissions };

    /// <summary>Takes an account out of the portal, as deleting it does.</summary>
    public void RemoveUser(string id)
        => users.Remove(id);

    /// <summary>The folder of a suite's records and repositories.</summary>
    public string SuiteFolder(string? suiteId = null)
        => Spaces.At("repositories", suiteId ?? SuiteId);

    /// <summary>Sends a request as a portal admin.</summary>
    public Task<T> Admin<T>(IRequest<T> request)
    {
        if (!users.ContainsKey("admin"))
        {
            AddUser("admin", true);
        }

        return Send("admin", request);
    }

    /// <summary>The backups of a suite, newest first.</summary>
    public async Task<IReadOnlyList<string>> Backups(string? suiteId = null)
        => (await Admin(new GetBackups())).Suites.Single(suite => suite.Id == (suiteId ?? SuiteId)).Backups;

    /// <summary>Has a portal admin back a suite up, and gives that backup.</summary>
    public async Task<string> BackUp(string? suiteId = null)
    {
        await Admin(new BackupNow { SuiteId = suiteId ?? SuiteId });
        return (await Backups(suiteId))[0];
    }

    public void Rename(string id, string name)
        => users[id] = users[id] with { Name = name };

    public PortalUser AddUser(string id, bool isAdmin)
        => users[id] = AddUser(id) with { IsAdmin = isAdmin };

    public T Get<T>()
        where T : notnull
        => App.Services.GetKeyedService<T>(DevModule.Key) ?? App.Services.GetRequiredService<T>();

    public async Task<T> Send<T>(string? user, IRequest<T> request, Assumption? assumption = null, string? address = null)
    {
        await Runner.Take();
        Task<T> sending = Get<IRpc>().Send(request, new() { User = user is null ? null : users[user], AppUrl = AppUrl, PortalUrl = "https://portal.test/", Assumption = assumption, Address = address });
        await Serve(sending);
        return await sending;
    }

    /// <summary>Has the rig's runner answer and take what comes while something is waited for.</summary>
    public async Task Serve(Task waited)
    {
        while (!waited.IsCompleted)
        {
            await Task.WhenAny(waited, Task.Delay(5));
            await Runner.Take();
        }

        await Runner.Take();
        await Runner.Summarize();
        await waited;
    }

    /// <summary>Waits for the help chat's answers.</summary>
    public Task Settle()
        => Serve(Get<IHelpDesk>().Settle());

    /// <summary>Sends a request from an address.</summary>
    public Task<T> From<T>(string? user, string address, IRequest<T> request)
        => Send(user, request, address: address);

    /// <summary>Sends a request as someone who has taken on a lower role in the suite.</summary>
    public Task<T> As<T>(string user, Role role, IRequest<T> request)
        => Send(user, request, new() { UserId = user, SuiteId = SuiteId, Role = role });

    /// <summary>Has what the runner and the worker report taken in.</summary>
    public async Task Pump()
    {
        await Runner.Take();
        await Runner.Report();
        await Get<IEventProcessor>().Pump();
        await Runner.Take();
    }

    public async Task Tick()
    {
        await Runner.Take();
        await Serve(Ticked());
    }

    /// <summary>The version a runner has to be of to be given work.</summary>
    public string RunnerVersion => Get<IRunnerDownloads>().Version("linux") is { Length: > 0 } version ? version : "1.0.0";

    public Task<ChangeView> Change(string id, string user = "owner")
        => Send(user, new GetChange { ChangeId = id });

    public async Task<string> Report(string user = "developer", string text = "Something is wrong\nWith details.")
        => (await Send(user, new AddChange { ProductId = ProductId, LineId = LineId, Discussion = text, Prompt = text })).Id;

    /// <summary>Adds a change with a discussion alone, so that it has no prompt.</summary>
    public async Task<string> Discussed(string user = "developer")
        => (await Send(user, new AddChange { ProductId = ProductId, LineId = LineId, Discussion = "Something is wrong." })).Id;

    /// <summary>Sends a report, as those below Developer do, which makes a change in Report.</summary>
    public async Task<string> Reported(string user = "reporter", string text = "Something is wrong\nWith details.")
        => (await Send(user, new SendReport { ProductId = ProductId, Discussion = text })).Id;

    /// <summary>A prompt as the AI is given it, where the writer's name is their identifier.</summary>
    public static string Framed(string text, string user = "developer", Role role = Role.Developer)
        => $"Prompt from [[person:{user}]], role {role}, name \"{user}\":\n> {text.Replace("\n", "\n> ", StringComparison.Ordinal)}";

    /// <summary>The job of a kind the runner last took for a change.</summary>
    public RigJob Job(string changeId, JobKind kind = JobKind.Work)
        => Runner.Jobs.Last(job => job.ChangeId == changeId && job.Kind == kind);

    /// <summary>Has the runner start and complete the job last started for a change.</summary>
    public Task Complete(string changeId, JobKind kind = JobKind.Work, string summary = "Done.", WorkReport? report = null)
        => Complete(Job(changeId, kind), summary, report);

    /// <summary>Has the runner fail the job last started for a change.</summary>
    public async Task Fail(string changeId, JobKind kind = JobKind.Work, string problem = "It broke.")
    {
        Worker.Emit(Job(changeId, kind).JobId, WorkerEventKind.Failed, item => item with { Text = problem });
        await Pump();
    }

    /// <summary>The settings of a new mission of the rig's line, which picks every minute.</summary>
    public CycleInfo Cycle(string name = "Tidy")
        => new() { Id = "", ProductId = ProductId, LineId = LineId, Name = name, IntervalMinutes = 1 };

    /// <summary>Starts a mission as a developer, or as another.</summary>
    public async Task<string> AddCycle(CycleInfo? cycle = null, string message = "", string user = "developer")
        => (await Send(user, new SaveCycle { Cycle = cycle ?? Cycle(), Message = message })).Id;

    /// <summary>A mission's page.</summary>
    public Task<CycleView> Mission(string id, string user = "developer")
        => Send(user, new GetCycle { CycleId = id });

    /// <summary>The job a mission's planner was last given.</summary>
    public RigJob Planned(JobKind kind = JobKind.Pick)
        => Runner.Jobs.Last(job => job.Kind == kind && job.CycleId is not null);

    /// <summary>A planner's answer that picks changes of these titles.</summary>
    public string Picks(params string[] titles)
        => JsonSerializer.Serialize(new { changes = titles.Select(title => new { title, prompt = $"Do {title}." }) });

    /// <summary>Has a mission's planner pick changes once it is due, and gives the changes made, the newest last.</summary>
    public async Task<IReadOnlyList<ChangeSummary>> Pick(params string[] titles)
    {
        int asked = Runner.Jobs.Count(job => job.Kind == JobKind.Pick);
        HashSet<string> before = [.. (await Send("owner", new ListChanges { SuiteId = SuiteId })).Changes.Select(change => change.Id)];
        await Tick();
        Assert.Equal(asked + 1, Runner.Jobs.Count(job => job.Kind == JobKind.Pick));
        await Complete(Planned(), Picks(titles));
        return [.. (await Send("owner", new ListChanges { SuiteId = SuiteId })).Changes.Where(change => !before.Contains(change.Id)).OrderBy(change => change.Number)];
    }

    /// <summary>Has the runner start and complete a job.</summary>
    public async Task Complete(RigJob job, string summary = "Done.", WorkReport? report = null)
    {
        Worker.Emit(job.JobId, WorkerEventKind.Started);
        Worker.Emit(job.JobId, WorkerEventKind.Completed, item => item with { Text = summary, Commit = "commit-" + job.JobId, HasChanges = true, Report = report });
        await Pump();
    }

    /// <summary>Has the runner answer what asked for a change's title and labels.</summary>
    public Task Describe(string changeId, string? title, params string[]? labels)
        => Complete(changeId, JobKind.Title, JsonSerializer.Serialize(new ChangeDescription { Title = title, Labels = labels }, DevJson.Options));

    /// <summary>Has the rig's runner end the release script it was last given, handing back a file where it built.</summary>
    public async Task<RunnerJob> Ran(bool isSuccess = true, string file = "app.dll", bool isBroken = false)
    {
        await Runner.Take();
        RunnerJob job = Runner.Scripts[^1];
        IRunnerService runners = Get<IRunnerService>();
        bool isBuilt = isSuccess && job.Step == ReleaseStep.Build;
        if (isBuilt)
        {
            using MemoryStream content = new("built"u8.ToArray());
            await runners.Upload(Runner.Id, job.Id, file, content);
        }

        await runners.Report(Runner.Id, new() { JobId = job.Id, Output = $"{job.Step} ran.\n" });
        Task finishing = runners.Finish(Runner.Id, new()
        {
            JobId = job.Id,
            Success = isSuccess,
            Error = isSuccess ? null : "It broke.",
            Files = isBuilt ? [new() { Name = file, Size = 5, Sha256 = Convert.ToHexStringLower(SHA256.HashData("built"u8)) }] : [],
            IsUnprompted = isBroken,
        });
        await Serve(finishing);
        return job;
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

    /// <summary>Gets the notices the portal was asked to send and take back.</summary>
    public FakeNotices Notices { get; } = new();

    public async ValueTask DisposeAsync()
    {
        await stopping.CancelAsync();
        try
        {
            await CheckSaved();
        }
        finally
        {
            await App.DisposeAsync();
            stopping.Dispose();
            Directory.Delete(Folder, true);
        }
    }

    // Only the records a request used are compared and saved, so after every test all of them must be as stored.
    private async Task CheckSaved()
    {
        if (InMaintenance)
        {
            return;
        }

        List<(string File, IReadOnlyList<IDocuments> Kept, IReadOnlyList<IDocuments> Stored)> all = await Store.Run(
            () => Store.Suites.Select(suite => (suite.File, suite.All, new SuiteState(suite.Id, suite.Location).All)).Append((Path.Combine(Folder, "data", "dev.db"), Store.Global.All, new GlobalState().All)).ToList());
        foreach ((string file, IReadOnlyList<IDocuments> kept, IReadOnlyList<IDocuments> stored) in all.Where(item => File.Exists(item.File)))
        {
            await new Database().Load(file, stored);
            foreach ((IDocuments memory, IDocuments disk) in kept.Zip(stored))
            {
                Assert.Equal(Written(disk), Written(memory));
            }
        }
    }

    private IReadOnlyList<string> Written(IDocuments documents)
        => [.. ((System.Collections.IEnumerable)documents).Cast<object>().Select(item => JsonSerializer.Serialize(item, item.GetType(), DevJson.Options)).Order(StringComparer.Ordinal)];

    private async Task Ticked()
    {
        await Get<IScheduler>().Tick();
        await Get<IScheduler>().Settle();
    }

    private void Start(bool listen, string? socket, string url = "http://127.0.0.1:0")
    {
        Mock<IPortalUsers> directory = new();
        directory.Setup(item => item.List(It.IsAny<CancellationToken>())).ReturnsAsync(() => [.. users.Values.Where(user => !Disabled.Contains(user.Id))]);
        directory.Setup(item => item.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => users.GetValueOrDefault(id) is { } user ? user with { IsDisabled = Disabled.Contains(id) } : null);
        Mock<IPortalInvites> invites = new();
        invites.Setup(item => item.List(It.IsAny<CancellationToken>())).ReturnsAsync(() => [.. Invites]);
        Mock<IPortal> portal = new();
        portal.Setup(item => item.Users).Returns(directory.Object);
        portal.Setup(item => item.Invites).Returns(invites.Object);
        portal.Setup(item => item.Spaces).Returns(Spaces);
        portal.Setup(item => item.InMaintenance).Returns(() => InMaintenance);
        portal.Setup(item => item.IsSettled).Returns(() => IsSettled);
        portal.Setup(item => item.DataFolder).Returns(Path.Combine(Folder, "data"));
        portal.Setup(item => item.App(It.IsAny<CancellationToken>())).ReturnsAsync(new PortalAppDetails { Id = "dev", Name = "Dev", Url = AppUrl, PortalUrl = "https://portal.test/" });

        portal.Setup(item => item.WorkerSocket).Returns(socket);
        Mock<IPortalAddresses> addresses = new();
        addresses.Setup(item => item.Hash(It.IsAny<IPAddress>())).Returns((IPAddress address) => $"hashed {address}");
        portal.Setup(item => item.Addresses).Returns(addresses.Object);

        portal.Setup(item => item.Notices).Returns(Notices);
        DevModule module = new();
        portal.Setup(item => item.Stopping).Returns(() => stopping.Token);
        portal.Setup(item => item.Setting(It.IsAny<string>()))
            .Returns((string id) => Settings.GetValueOrDefault(id) ?? module.Manifest.Settings.Single(setting => setting.Id == id).Default);

        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production", ContentRootPath = Folder });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls(url);
        builder.Services.AddSingleton<IStartupFilter>(new Identity(users));

        // As the portal puts a module into its app: the module's services, and the portal as the module sees it.
        builder.Services.AddKeyedSingleton<IPortal>(DevModule.Key, portal.Object);
        builder.Services.AddPortalPermissions();
        module.Add(builder.Services);

        // With a socket the module talks to the real worker behind it.
        if (socket is null)
        {
            builder.Services.AddSingleton<IWorkerClient>(Worker);
        }

        builder.Services.AddSingleton<TimeProvider>(Time);

        // The module's background work is left unstarted: tests drive the worker's events and what is due themselves.
        App = builder.Build();
        App.UseAuthentication();
        App.UseAuthorization();
        module.Map(App);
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

                    // The portal gives the address of whoever asks, which over a test's connection is this computer.
                    if (IPAddress.TryParse(context.Request.Headers["X-Test-Address"].ToString(), out IPAddress? address))
                    {
                        context.Connection.RemoteIpAddress = address;
                    }

                    context.Items[typeof(PortalIdentity)] = new PortalIdentity { User = users.GetValueOrDefault(name), PortalUrl = "https://portal.test/", AppUrl = AppUrl };
                    return proceed(context);
                });
                next(app);
            };
    }
}
