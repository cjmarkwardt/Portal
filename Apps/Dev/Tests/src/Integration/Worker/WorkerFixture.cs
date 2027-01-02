namespace Markwardt.Portal.Dev.Worker.Tests;

/// <summary>
/// A real worker on its socket, without isolation and with a scripted AI, in a folder of its own. It does both the
/// server's requests and a runner's work, unless started as the server's.
/// </summary>
internal sealed class WorkerFixture : IAsyncDisposable
{
    private readonly IReadOnlyList<Contributor> credits = [new Contributor { Name = "Ada", Email = "ada@example.com" }, new Contributor { Name = "Ben", Email = "ben@example.com" }];

    // Its conversations outlive the worker, as stored ones do.
    private readonly StandInScript standIn = new();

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

    public EngineSpec Engine { get; } = new() { EngineId = "e1", Provider = ProviderKind.Claude };

    public bool IsDirect { get; set; } = true;

    public bool IsStandIn { get; set; } = true;

    public bool IsRunner { get; set; } = true;

    public TimeSpan BuildLimit { get; set; } = TimeSpan.FromMinutes(10);

    public string Data => Folder("data");

    public static async Task<WorkerFixture> Start(bool hasRepository = true, bool isDirect = true, TimeSpan? buildLimit = null, bool isRunner = true)
    {
        WorkerFixture fixture = new() { IsDirect = isDirect, IsRunner = isRunner, BuildLimit = buildLimit ?? TimeSpan.FromMinutes(10) };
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
        app = WorkerHost.Build(new WorkerOptions { Socket = Socket, Data = Data, IsDirect = IsDirect, IsRunner = IsRunner, Prompter = IsStandIn ? standIn.Open : null, BuildLimit = BuildLimit });
        await app.StartAsync();
    }

    /// <summary>What the worker runs on, for what no request asks for.</summary>
    public T Get<T>()
        where T : notnull
        => app!.Services.GetRequiredService<T>();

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

    public async Task<byte[]> Download(TreeRef tree, string path)
    {
        using StringContent content = new(System.Text.Json.JsonSerializer.Serialize(new ReadTreeFile { Suite = Suite, Tree = tree, Path = path }, DevJson.Options), Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await client.PostAsync(WorkerEnvironment.File, content);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync();
    }

    public async Task<ZipArchive> Zip(TreeRef tree)
    {
        using StringContent content = new(System.Text.Json.JsonSerializer.Serialize(new ZipTree { Suite = Suite, Tree = tree }, DevJson.Options), Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await client.PostAsync(WorkerEnvironment.Zip, content);
        response.EnsureSuccessStatusCode();
        return new(new MemoryStream(await response.Content.ReadAsByteArrayAsync()));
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
            Credits = credits
        };

    /// <summary>A script's job, on files written to a folder of their own as a runner would bring them.</summary>
    public RunScript Script(string jobId, string script, string content, IReadOnlyDictionary<string, string>? others = null)
    {
        string folder = Folder($"{jobId}-files");

        foreach ((string path, string text) in new Dictionary<string, string>(others ?? new Dictionary<string, string>()) { [$"app/{script}"] = content })
        {
            string file = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }

        return new() { JobId = jobId, Suite = Suite, ProductId = "p1", Name = "app", Folder = folder, Script = script, OutputFolder = Folder(jobId) };
    }

    public async Task<WorkerEvent> Do(string changeId, string prompt, JobKind kind = JobKind.Work, ProductSource? product = null)
    {
        StartJob job = Work(changeId, prompt, kind, product);
        await Send(job);
        return await End(job.JobId);
    }

    /// <summary>
    /// What Dev and a runner do to merge a change: the worker brings the line into the change, what is in
    /// conflict is resolved here as a runner's AI would, and the worker lands the result.
    /// </summary>
    public async Task<MergeOutcome> Merge(string changeId, bool resolves = true, ProductSource? product = null)
    {
        PreparedUpdate prepared = await Prepare(changeId, true, product ?? App);
        return await Send(new ApplyMerge { Work = await Resolved(changeId, prepared, resolves, product ?? App) });
    }

    /// <summary>Brings a change up to date with its line in the same way, leaving the line as it is.</summary>
    public async Task<CheckpointResult> Update(string changeId, bool resolves = true)
    {
        PreparedUpdate prepared = await Prepare(changeId, false, App);
        CheckpointResult result = await Send(new ApplyUpdate { Work = await Resolved(changeId, prepared, resolves, App) });
        await DropCopy(changeId);
        return result;
    }

    /// <summary>
    /// Removes the copy a job here left of a change, whose branch the server's requests have moved past, as a runner
    /// makes its copy anew from what the server has.
    /// </summary>
    public async Task DropCopy(string changeId)
    {
        using System.Diagnostics.Process remove = System.Diagnostics.Process.Start("sh", ["-c", "chmod -R u+w \"$1\" 2>/dev/null; rm -rf \"$1\" \"$2\"", "sh", Path.Combine(Suite.Location, "data", "copies", changeId), Path.Combine(Suite.Location, "data", "gits", changeId)]);
        await remove.WaitForExitAsync();
    }

    public Task<WorkerEvent> End(string jobId)
        => Until(item => item.JobId == jobId && item.Kind is WorkerEventKind.Completed or WorkerEventKind.Failed or WorkerEventKind.Paused or WorkerEventKind.LimitReached or WorkerEventKind.Finished);

    private Task<PreparedUpdate> Prepare(string changeId, bool isMerge, ProductSource product)
        => Send(new PrepareUpdate { Suite = Suite, ChangeId = changeId, Product = product, Prompt = "Resolve what you find.", Title = $"Change {changeId}", IsMerge = isMerge, Credits = credits });

    // Both sides of each marked conflict are kept.
    private async Task<ApplyWork> Resolved(string changeId, PreparedUpdate prepared, bool resolves, ProductSource product)
    {
        string? named = prepared.Prompt.Split('\n').FirstOrDefault(line => line.StartsWith("Both sides altered these files", StringComparison.Ordinal));
        Dictionary<string, byte[]?> files = [];

        foreach (string path in resolves && named is not null ? named[(named.LastIndexOf(": ", StringComparison.Ordinal) + 2)..].Trim().Split(", ") : [])
        {
            if (await Text(new() { ProductId = product.ProductId, Commit = prepared.Commit }, path) is not { } text || !text.Contains("<<<<<<< ", StringComparison.Ordinal))
            {
                continue;
            }

            files[path] = Encoding.UTF8.GetBytes(string.Concat(System.Text.RegularExpressions.Regex.Split(text, "(?<=\n)")
                .Where(line => !line.StartsWith("<<<<<<< ", StringComparison.Ordinal) && line.TrimEnd() != "=======" && !line.StartsWith(">>>>>>> ", StringComparison.Ordinal))));
        }

        string? commit = files.Count > 0 ? await Push(changeId, files, prepared.Commit, product) : null;
        return new() { Suite = Suite, ChangeId = changeId, Product = product, Commit = commit, Title = $"Change {changeId}", Credits = credits };
    }

    /// <summary>
    /// Pushes files as a runner does, built on a commit it was given or else on what the change, or its line, has now.
    /// A file without content is removed, and a shell script can be run.
    /// </summary>
    public async Task<string> Push(string changeId, IReadOnlyDictionary<string, byte[]?> files, string? start = null, ProductSource? product = null, IReadOnlyList<string>? wanted = null)
    {
        product ??= App;
        string repository = Path.Combine(Suite.Location, "data", "repos", $"{product.ProductId}.git");
        string own = Folder($"push-{++jobs}");
        start ??= (await Git(["--git-dir", repository, "for-each-ref", "--format=%(objectname)", $"refs/heads/changes/{changeId}"])) is { Length: > 0 } head ? head.Trim()
            : (await Git(["--git-dir", repository, "rev-parse", $"refs/heads/lines/{product.LineId}"])).Trim();
        await Git(["init", "--bare", "--quiet", own]);
        await File.WriteAllTextAsync(Path.Combine(own, "objects", "info", "alternates"), $"{repository}/objects\n");
        await Git(["--git-dir", own, "read-tree", start]);

        foreach ((string path, byte[]? content) in files)
        {
            string blob = new('0', 40);

            if (content is not null)
            {
                string file = Path.Combine(own, "file");
                await File.WriteAllBytesAsync(file, content);
                blob = (await Git(["--git-dir", own, "hash-object", "-w", "--no-filters", file])).Trim();
            }

            string mode = content is null ? "0" : path.EndsWith(".sh", StringComparison.Ordinal) ? "100755" : "100644";
            await Git(["--git-dir", own, "update-index", "--index-info"], $"{mode} {blob}\t{path}\n");
        }

        string tree = (await Git(["--git-dir", own, "write-tree"])).Trim();
        return await Push(changeId, own, (await Git(["--git-dir", own, "-c", "user.name=r", "-c", "user.email=r@example.com", "commit-tree", tree, "-p", start, "-m", "Work"])).Trim(), start, product, wanted);
    }

    /// <summary>Pushes a commit made in a repository of its own.</summary>
    public async Task<string> Push(string changeId, string repository, string commit, string start, ProductSource? product = null, IReadOnlyList<string>? wanted = null)
    {
        string packs = Folder("packs");
        string name = (await Git(["--git-dir", repository, "pack-objects", "--revs", "--quiet", Path.Combine(packs, "push")], $"{commit}\n^{start}\n")).Trim();
        PushReceived received = await Send(new TakePush { Suite = Suite, ProductId = (product ?? App).ProductId, ChangeId = changeId, Base = start, Commit = commit, Pack = Path.Combine(packs, $"push-{name}.pack") });
        Assert.Equal(wanted ?? [], received.Wanted.Select(file => file.Id));
        return commit;
    }

    /// <summary>Pushes files and has them committed to their change.</summary>
    public async Task<CheckpointResult> Apply(string changeId, IReadOnlyDictionary<string, byte[]?> files, string title = "Change", string? start = null, IReadOnlyList<string>? wanted = null)
        => await Send(new ApplyWork { Suite = Suite, ChangeId = changeId, Product = App, Commit = await Push(changeId, files, start, null, wanted), Title = title, Credits = credits });

    /// <summary>Does the same with files that hold text.</summary>
    public Task<CheckpointResult> Apply(string changeId, params (string Path, string? Text)[] files)
        => Apply(changeId, files.ToDictionary(file => file.Path, file => file.Text is null ? null : Encoding.UTF8.GetBytes(file.Text)));

    /// <summary>Runs git.</summary>
    public async Task<string> Git(IReadOnlyList<string> arguments, string? input = null)
    {
        using System.Diagnostics.Process git = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("git", arguments) { RedirectStandardInput = true, RedirectStandardOutput = true })!;
        await git.StandardInput.WriteAsync(input);
        git.StandardInput.Close();
        string output = await git.StandardOutput.ReadToEndAsync();
        await git.WaitForExitAsync();
        Assert.Equal(0, git.ExitCode);
        return output;
    }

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
