namespace Markwardt.Portal.Dev.Worker.Tests;

/// <summary>
/// A real worker on its socket, without isolation and with the stand-in engine, in a folder of its own.
/// </summary>
internal sealed class WorkerFixture : IAsyncDisposable
{
    private readonly HttpClient client;

    private Microsoft.AspNetCore.Builder.WebApplication? app;

    private long seen;

    private int jobs;

    private WorkerFixture()
    {
        Root = Directory.CreateTempSubdirectory("devw-").FullName;
        Socket = Path.Combine(Root, "w.sock");
        SocketsHttpHandler handler = new()
        {
            ConnectCallback = async (_, cancellation) =>
            {
                System.Net.Sockets.Socket socket = new(System.Net.Sockets.AddressFamily.Unix, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Unspecified);
                await socket.ConnectAsync(new System.Net.Sockets.UnixDomainSocketEndPoint(Socket), cancellation);
                return new System.Net.Sockets.NetworkStream(socket, true);
            }
        };
        client = new HttpClient(handler) { BaseAddress = new Uri("http://worker/"), Timeout = TimeSpan.FromMinutes(20) };
        Suite = new SuiteRef { Id = "suite1", Location = Folder("suite") };
    }

    public string Root { get; }

    public string Socket { get; }

    public SuiteRef Suite { get; }

    public List<WorkerEvent> Events { get; } = [];

    public ProductSource App { get; } = new() { ProductId = "p1", Name = "app", LineId = "l1" };

    public EngineSpec Engine { get; } = new() { EngineId = "e1", Provider = ProviderKind.StandIn };

    public bool IsDirect { get; set; } = true;

    public bool IsStandIn { get; set; } = true;

    public TimeSpan BuildLimit { get; set; } = TimeSpan.FromMinutes(10);

    public string Data => Folder("data");

    public static async Task<WorkerFixture> Start(bool hasRepository = true, bool isDirect = true, TimeSpan? buildLimit = null)
    {
        WorkerFixture fixture = new() { IsDirect = isDirect, BuildLimit = buildLimit ?? TimeSpan.FromMinutes(10) };
        await fixture.Run();

        if (hasRepository)
        {
            await fixture.Send(new CreateRepository { Suite = fixture.Suite, ProductId = "p1", LineId = "l1" });
        }

        return fixture;
    }

    public string Folder(string name)
    {
        string folder = Path.Combine(Root, name);
        Directory.CreateDirectory(folder);
        return folder;
    }

    public async Task Run()
    {
        app = WorkerHost.Build(new WorkerOptions { Socket = Socket, Data = Data, IsDirect = IsDirect, IsStandIn = IsStandIn, BuildLimit = BuildLimit });
        await app.StartAsync();
    }

    public async Task Stop()
    {
        if (app is not null)
        {
            await app.StopAsync();
            await app.DisposeAsync();
            app = null;
        }
    }

    public async Task<TResponse> Send<TResponse>(IRequest<TResponse> request)
    {
        using StringContent content = new(System.Text.Json.JsonSerializer.Serialize(request, request.GetType(), DevJson.Options), Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await client.PostAsync($"{WorkerEnvironment.Rpc}{request.GetType().Name}", content);
        string body = await response.Content.ReadAsStringAsync();
        return response.IsSuccessStatusCode
            ? System.Text.Json.JsonSerializer.Deserialize<TResponse>(body, DevJson.Options)!
            : throw new InvalidOperationException(body);
    }

    public async Task<byte[]> Read(ReadSource request)
    {
        using StringContent content = new(System.Text.Json.JsonSerializer.Serialize(request, DevJson.Options), Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await client.PostAsync("source", content);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync();
    }

    public StartJob Work(string changeId, string prompt, JobKind kind = JobKind.Work, ProductSource? product = null)
        => new()
        {
            JobId = $"job{++jobs}",
            Kind = kind,
            Suite = Suite,
            ChangeId = changeId,
            Product = product ?? App,
            Engine = Engine,
            Prompt = prompt,
            Instructions = "Work well.",
            Title = $"Change {changeId}",
            Credits = [new Contributor { Name = "Ada", Email = "ada@example.com" }, new Contributor { Name = "Ben", Email = "ben@example.com" }]
        };

    public async Task<WorkerEvent> Do(string changeId, string prompt, JobKind kind = JobKind.Work, ProductSource? product = null)
    {
        StartJob job = Work(changeId, prompt, kind, product);
        await Send(job);
        return await End(job.JobId);
    }

    public Task<WorkerEvent> End(string jobId)
        => Until(item => item.JobId == jobId && item.Kind is WorkerEventKind.Completed or WorkerEventKind.Failed or WorkerEventKind.Paused or WorkerEventKind.LimitReached or WorkerEventKind.Finished);

    public async Task<WorkerEvent> Until(Func<WorkerEvent, bool> matches)
    {
        System.Diagnostics.Stopwatch time = System.Diagnostics.Stopwatch.StartNew();

        while (time.Elapsed < TimeSpan.FromMinutes(12))
        {
            if (Events.FirstOrDefault(matches) is { } found)
            {
                return found;
            }

            WorkerEvents more = await Send(new GetEvents { After = seen });

            foreach (WorkerEvent item in more.Events)
            {
                Assert.True(item.Number > seen, "Event numbers rise.");
                seen = item.Number;
                Events.Add(item);
            }
        }

        throw new TimeoutException($"Not seen. Events: {string.Join("; ", Events.Select(item => $"{item.JobId} {item.Kind} {item.Text}"))}");
    }

    public async Task<string?> Text(TreeRef tree, string path)
        => (await Send(new ReadTreeFile { Suite = Suite, Tree = tree, Path = path })).Text;

    public TreeRef Line(string productId = "p1", string lineId = "l1")
        => new() { ProductId = productId, LineId = lineId };

    public TreeRef Change(string changeId, string productId = "p1")
        => new() { ProductId = productId, ChangeId = changeId };

    public async ValueTask DisposeAsync()
    {
        await Stop();
        client.Dispose();

        using System.Diagnostics.Process remove = System.Diagnostics.Process.Start("sh", ["-c", "chmod -R u+w \"$1\"; rm -rf \"$1\"", "sh", Root]);
        await remove.WaitForExitAsync();
    }
}
