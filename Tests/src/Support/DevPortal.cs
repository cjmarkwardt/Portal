namespace Markwardt.Portal.Tests;

/// <summary>
/// A real portal with the Dev module it comes with. Its worker runs without isolation, with the stand-in engine and
/// real git.
/// </summary>
internal sealed class DevPortal : IAsyncDisposable
{
    private readonly List<Browser> browsers = [];

    private readonly TempFolder folder = new();

    private readonly List<DevRunner> runners = [];

    static DevPortal()
    {
        // The portal starts the worker with its own environment.
        Environment.SetEnvironmentVariable("DEV_SANDBOX", "direct");
        Environment.SetEnvironmentVariable("DEV_STAND_IN", "1");
    }

    private DevPortal(TestPortal portal)
        => Portal = portal;

    public TestPortal Portal { get; }

    public string Url => Portal.AppUrl("dev");

    public DevUser Admin { get; private set; } = null!;

    public static async Task<DevPortal> Start()
    {
        DevPortal dev = new(await TestPortal.Start(modules: ModuleCatalog.BuiltIn()));
        Browser admin = dev.Keep(await dev.Portal.Admin());
        dev.Admin = await dev.Enter(admin);

        // The worker is started without waiting for it to listen, which a busy computer is slow to do.
        await dev.Admin.Until(async () => (await dev.Admin.Call(new GetHostProblem())).Status == HttpStatusCode.OK, () => "Dev's worker");
        return dev;
    }

    public string Folder(string name)
        => folder.File(name);

    /// <summary>Gives suite backups a Space in a folder, as a portal admin does.</summary>
    public async Task GiveBackups(string path)
    {
        Browser admin = Keep(await Portal.SignedIn("admin@example.test"));
        await admin.Do($"{Portal.Url}/_portal/admin/storage/spaces", new SpaceRequest { Name = "Backups", Path = path });
        StorageView view = await admin.Read<StorageView>($"{Portal.Url}/_portal/admin/storage");
        string space = view.Spaces.Single(candidate => candidate.Name == "Backups").Id;
        await admin.Do($"{Portal.Url}/_portal/admin/storage/assign", new AssignRequest { Module = "dev", Groups = ["backups"], Space = space });
    }

    /// <summary>Starts a runner of someone's, on which their engines run.</summary>
    public async Task<DevRunner> Runner(DevUser user)
    {
        DevRunner runner = await DevRunner.Start(this, user);
        runners.Add(runner);
        return runner;
    }

    /// <summary>Has a browser signed in to the portal visit Dev, which signs it in there too.</summary>
    public async Task<DevUser> Enter(Browser browser)
    {
        using HttpRequestMessage navigation = new(HttpMethod.Get, $"{Url}/{PortalProtocol.ReservedPath.TrimStart('/')}/signin?return=%2F");
        navigation.Headers.Add("Sec-Fetch-Dest", "document");
        navigation.Headers.Accept.ParseAdd("text/html");
        await browser.Send(navigation);
        DevUser user = new(browser, Url, string.Empty);
        Markwardt.Portal.Dev.Shared.Session session = await user.Send(new GetSession());
        return user with { Id = session.User?.Id ?? throw new InvalidOperationException("Dev does not see the sign-in.") };
    }

    /// <summary>A new account, signed in to Dev.</summary>
    public async Task<DevUser> Account(string email)
    {
        await Portal.Account(email, string.Empty);
        return await Enter(Keep(await Portal.SignedIn(email)));
    }

    public Browser Keep(Browser browser)
    {
        browsers.Add(browser);
        return browser;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (DevRunner runner in runners)
        {
            await runner.DisposeAsync();
        }

        foreach (Browser browser in browsers)
        {
            browser.Dispose();
        }

        await Portal.DisposeAsync();

        // Git and copied releases leave files that are not to be written to.
        using Process remove = Process.Start("sh", ["-c", "chmod -R u+w \"$1\"", "sh", folder.Path]);
        await remove.WaitForExitAsync();
        folder.Dispose();
    }
}

/// <summary>
/// Someone using Dev the way its web app does.
/// </summary>
/// <param name="Browser">A browser signed in to Dev.</param>
/// <param name="Url">Where Dev is.</param>
/// <param name="Id">Who they are.</param>
internal sealed record DevUser(Browser Browser, string Url, string Id)
{
    public async Task<T> Send<T>(IRequest<T> request)
    {
        (HttpStatusCode status, string body) = await Call(request);
        Assert.True(status == HttpStatusCode.OK, $"{request.GetType().Name} was answered {(int)status}: {body}");
        return JsonSerializer.Deserialize<T>(body, DevJson.Options)!;
    }

    public async Task<(HttpStatusCode Status, string Body)> Call<T>(IRequest<T> request)
    {
        using HttpRequestMessage message = new(HttpMethod.Post, $"{Url}/{DevRoutes.Rpc}{request.GetType().Name}")
        {
            Content = new StringContent(JsonSerializer.Serialize(request, request.GetType(), DevJson.Options), Encoding.UTF8, "application/json"),
        };
        message.Headers.Add(DevRoutes.Header, "1");
        message.Headers.Add("Origin", Url);
        (HttpStatusCode status, string body, _) = await Browser.Send(message);
        return (status, body);
    }

    public Task<ChangeView> Change(string id)
        => Send(new GetChange { ChangeId = id });

    /// <summary>Waits for a change to reach a state.</summary>
    public async Task<ChangeView> Reach(string id, ChangeState state)
    {
        ChangeView view = await Change(id);
        await Until(
            async () => (view = await Change(id)).Summary.State == state,
            () => $"the change to be {state}; it is {view.Summary.State} {view.Pause?.Reason} {view.FailureReason}");
        return view;
    }

    /// <summary>Has the AI work on a change until it is done.</summary>
    public async Task Work(string id, string prompt)
    {
        await Send(new SendPrompt { ChangeId = id, Text = prompt });
        await Reach(id, ChangeState.Ready);
    }

    public async Task Merge(string id)
    {
        await Send(new SetComplete { ChangeId = id, Complete = true });
        await Send(new MergeChange { ChangeId = id });
        await Reach(id, ChangeState.Merged);
    }

    public async Task Until(Func<Task<bool>> done, Func<string> what)
    {
        Stopwatch waited = Stopwatch.StartNew();
        while (!await done())
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(90), "Waited too long for " + what());
            await Task.Delay(200);
        }
    }
}
