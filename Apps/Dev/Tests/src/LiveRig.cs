namespace Markwardt.Portal.Dev.Tests;

/// <summary>
/// The Dev module against a real worker and a real runner of the owner's, without isolation and with a
/// scripted AI, using real git. The suite's default is an agent of an engine on that runner.
/// </summary>
internal sealed class LiveRig : IAsyncDisposable
{
    private readonly string root;
    private readonly WebApplication worker;
    private LiveRunner? runner;

    private LiveRig(string root, WebApplication worker, Rig rig)
    {
        this.root = root;
        this.worker = worker;
        Rig = rig;
    }

    /// <summary>The owner's engine on the real runner.</summary>
    public string EngineId { get; private set; } = "";

    /// <summary>The owner's agent of it, which is the suite's default.</summary>
    public string AgentId { get; private set; } = "";

    /// <summary>The module.</summary>
    public Rig Rig { get; }

    /// <summary>Where the worker keeps what it keeps.</summary>
    public string WorkerData => Path.Combine(root, "data");

    /// <summary>Where the worker keeps the suite.</summary>
    public string SuiteData => Path.Combine(Rig.SuiteFolder(), "data");

    /// <summary>Starts a worker and the module with a suite of one product.</summary>
    /// <param name="kind">The product's kind.</param>
    /// <returns>Both.</returns>
    public static async Task<LiveRig> Create(ProductKind kind = ProductKind.Maintained)
    {
        string root = Directory.CreateTempSubdirectory("devl-").FullName;
        string socket = Path.Combine(root, "w.sock");
        WebApplication worker = Markwardt.Portal.Dev.Worker.WorkerHost.Build(new() { Socket = socket, Data = Path.Combine(root, "data"), IsDirect = true });
        await worker.StartAsync();
        LiveRig? live = null;
        try
        {
            live = new(root, worker, await Rig.Create(kind, listen: true, socket: socket));
            live.runner = await LiveRunner.Start(live.Rig, root, "owner");
            live.EngineId = await live.AddEngine("Live");
            live.AgentId = await live.Rig.AddAgent("Live", "owner", [[live.EngineId]]);
            await live.Rig.Send("owner", new SaveAgentDefault { SuiteId = live.Rig.SuiteId, Default = new() { Use = DefaultUse.NewChanges, Groups = [[live.AgentId]] } });
            return live;
        }
        catch
        {
            if (live is null)
            {
                await Stop(worker, root);
            }
            else
            {
                await live.DisposeAsync();
            }

            throw;
        }
    }

    /// <summary>Stops the module and starts it again, which the runner and the worker outlive.</summary>
    public Task RestartPortal()
        => Rig.RestartListening(Path.Combine(root, "w.sock"));

    /// <summary>Ends the runner with its worker, as the computer going down does, and starts both again.</summary>
    public Task RestartRunner()
        => runner!.Restart();

    /// <summary>Ends only the runner's worker and starts it again.</summary>
    public Task RestartRunnerWorker()
        => runner!.RestartWorker();

    /// <summary>Adds an engine of the owner on the real runner.</summary>
    public async Task<string> AddEngine(string name)
        => (await Rig.Send("owner", new SaveEngine { RunnerId = runner!.Id, Engine = new() { Id = "", Name = name, Provider = ProviderKind.Claude, ApiKey = "key" } })).Id;

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (runner is not null)
        {
            await runner.DisposeAsync();
        }

        await Rig.DisposeAsync();
        await Stop(worker, root);
    }

    /// <summary>Takes in the worker's events until something is so.</summary>
    public async Task Until(Func<Task<bool>> done, string what)
    {
        System.Diagnostics.Stopwatch waited = System.Diagnostics.Stopwatch.StartNew();
        while (!await done())
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(60), "Waited too long for " + what);
            using CancellationTokenSource limit = new(TimeSpan.FromMilliseconds(200));
            try
            {
                await Rig.Get<IEventProcessor>().Pump(limit.Token);
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    /// <summary>Waits for a change to be in a state.</summary>
    public async Task<ChangeView> Until(string change, ChangeState state)
    {
        ChangeView? view = null;
        try
        {
            await Until(async () => (view = await Rig.Change(change)).Summary.State == state, $"the change to be {state}");
        }
        catch (Xunit.Sdk.XunitException exception)
        {
            throw new Xunit.Sdk.XunitException($"{exception.Message}; it is {view!.Summary.State}, {view.Pause?.Reason}{view.FailureReason}{view.Activity}\n{string.Join('\n', view.Thread.Select(entry => entry.Text))}");
        }

        return view!;
    }

    /// <summary>Waits for the AI to have written a status update.</summary>
    public Task Status(string change, string text)
        => Until(async () => (await Rig.Change(change)).Thread.Any(entry => entry.Kind == ThreadEntryKind.Status && entry.Text == text), $"the status {text}");

    /// <summary>Has the AI do something on a change and waits until it has.</summary>
    public async Task<ChangeView> Work(string change, string prompt)
    {
        await Rig.Send("developer", new SendPrompt { ChangeId = change, Text = prompt });
        return await Until(change, ChangeState.Ready);
    }

    /// <summary>Takes a ready change into its line.</summary>
    public async Task<ChangeView> Merge(string change)
    {
        await Rig.Send("developer", new SetComplete { ChangeId = change, Complete = true });
        await Rig.Send("developer", new MergeChange { ChangeId = change });
        return await Until(change, ChangeState.Merged);
    }

    /// <summary>A new change with these files, merged into the line.</summary>
    public async Task<string> Merged(string prompt)
    {
        string change = await Rig.Report();
        await Work(change, prompt);
        await Merge(change);
        return change;
    }

    /// <summary>The text of a file of a line or change, or null when it is not there.</summary>
    public async Task<string?> Read(string path, string? change = null, string? line = null)
    {
        FileTarget target = change is null ? new() { ProductId = Rig.ProductId, LineId = line ?? Rig.LineId } : new() { ProductId = Rig.ProductId, ChangeId = change };
        try
        {
            return (await Rig.Send("developer", new ReadFile { Target = target, Path = path })).Text;
        }
        catch (DevException)
        {
            return null;
        }
    }

    /// <summary>A caller of the module's web addresses, who the portal says is this user.</summary>
    public HttpClient Browser(string? user)
    {
        HttpClient browser = new() { BaseAddress = new(Rig.App.Urls.First() + "/") };
        if (user is not null)
        {
            browser.DefaultRequestHeaders.Add("X-Test-User", user);
        }

        return browser;
    }

    private static async Task Stop(WebApplication worker, string root)
    {
        await worker.StopAsync();
        await worker.DisposeAsync();
        using System.Diagnostics.Process remove = System.Diagnostics.Process.Start("sh", ["-c", "chmod -R u+w \"$1\"; rm -rf \"$1\"", "sh", root]);
        await remove.WaitForExitAsync();
    }
}
