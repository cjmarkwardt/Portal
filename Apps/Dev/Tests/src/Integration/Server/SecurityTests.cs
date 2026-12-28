namespace Markwardt.Portal.Dev.Tests;

public sealed class SecurityTests
{
    private static HttpClient Client(Rig rig, string? user = null, bool ownPage = true)
    {
        HttpClient client = new() { BaseAddress = new(rig.App.Urls.First() + "/") };
        if (user is not null)
        {
            client.DefaultRequestHeaders.Add("X-Test-User", user);
        }

        if (ownPage)
        {
            client.DefaultRequestHeaders.Add("X-Dev", "1");
        }

        return client;
    }

    private static Task<HttpResponseMessage> Rpc<T>(HttpClient client, IRequest<T> request)
        => client.PostAsync(DevRoutes.Rpc + request.GetType().Name, JsonContent.Create(request, request.GetType(), options: DevJson.Options));

    private static async Task<T> Runner<T>(HttpClient client, IRequest<T> request)
    {
        using HttpResponseMessage response = await client.PostAsync(DevRoutes.Runner + request.GetType().Name, JsonContent.Create(request, request.GetType(), options: DevJson.Options));
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>(DevJson.Options))!;
    }

    [Fact]
    public async Task ARequestWithoutDevsHeaderIsRefused()
    {
        await using Rig rig = await Rig.Create(listen: true);
        using HttpClient client = Client(rig, "owner", false);

        using HttpResponseMessage response = await Rpc(client, new GetSession());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ARequestMustBeJson()
    {
        await using Rig rig = await Rig.Create(listen: true);
        using HttpClient client = Client(rig, "owner");

        using HttpResponseMessage response = await client.PostAsync("api/rpc/GetSession", new StringContent("{}"));

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("outsider")]
    [InlineData("reporter")]
    public async Task WhoMayNotSeeFilesGetsNoSourceByAnyRoute(string? user)
    {
        await using Rig rig = await Rig.Create(listen: true);
        using HttpClient client = Client(rig, user);

        using HttpResponseMessage files = await Rpc(client, new ListFiles { Target = new() { ProductId = rig.ProductId, LineId = rig.LineId }, Path = "" });
        using HttpResponseMessage zip = await client.GetAsync($"{DevRoutes.Zip}?product={rig.ProductId}&line={rig.LineId}");

        Assert.False(files.IsSuccessStatusCode);
        Assert.False(zip.IsSuccessStatusCode);
        Assert.Empty(rig.Worker.Of<ListTree>());
        Assert.Empty(rig.Worker.Of<ZipTree>());
        Assert.Contains("error", await files.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnAttachmentIsOnlyForThoseWhoSeeWhatItIsOn(bool onPrompt)
    {
        await using Rig rig = await Rig.Create(listen: true);
        using HttpClient reporter = Client(rig, "reporter");
        using HttpResponseMessage uploaded = await reporter.PostAsync($"{DevRoutes.Attachments}?suite={rig.SuiteId}&name=shot.png", new ByteArrayContent([1, 2, 3]));
        Attachment file = (await uploaded.Content.ReadFromJsonAsync<Attachment>(DevJson.Options))!;
        ReportChange report = new() { ProductId = rig.ProductId, LineId = rig.LineId };
        await rig.Send("reporter", onPrompt
            ? report with { Prompt = "See the picture.", PromptAttachmentIds = [file.Id] }
            : report with { Discussion = "See the picture.", DiscussionAttachmentIds = [file.Id] });
        using HttpClient developer = Client(rig, "developer");
        using HttpClient outsider = Client(rig, "outsider");

        Assert.Equal(HttpStatusCode.OK, (await developer.GetAsync($"{DevRoutes.Attachments}/{file.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"{DevRoutes.Attachments}/{file.Id}")).StatusCode);
    }

    [Fact]
    public async Task ReleasesAreDownloadedOnlyByThoseWhoMay()
    {
        await using Rig rig = await Rig.Create(listen: true);
        await rig.Merged();
        await rig.Send("manager", new MakeRelease { LineId = rig.LineId });
        ReleaseTests.Publish(rig, rig.Worker.Of<BuildRelease>()[^1]);
        await rig.Pump();
        string latest = $"{DevRoutes.Releases}{rig.SuiteId}/{rig.ProductId}/latest";
        string token = (await rig.Send("manager", new CreateToken { ProductId = rig.ProductId, Name = "Server" })).Text;
        using HttpClient anonymous = Client(rig, ownPage: false);

        using HttpResponseMessage refused = await anonymous.GetAsync(latest);
        using HttpResponseMessage wrong = await anonymous.GetAsync(latest + "?token=wrong");
        using HttpResponseMessage allowed = await anonymous.GetAsync($"{latest}?token={token}");
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);

        using JsonDocument release = JsonDocument.Parse(await allowed.Content.ReadAsStringAsync());
        string url = release.RootElement.GetProperty("files")[0].GetProperty("url").GetString()!;
        Assert.StartsWith(Rig.AppUrl + "/" + DevRoutes.Releases, url, StringComparison.Ordinal);
        string path = url[(Rig.AppUrl.Length + 1)..];
        Assert.Equal("built", await anonymous.GetStringAsync(path));
        Assert.Equal(HttpStatusCode.Forbidden, (await anonymous.GetAsync(path.Split('?')[0])).StatusCode);

        string version = release.RootElement.GetProperty("version").GetString()!;
        using HttpResponseMessage outside = await anonymous.GetAsync($"{DevRoutes.Releases}{rig.SuiteId}/{rig.ProductId}/{version}/files/..%2F..%2Fsuite.db?token={token}");
        Assert.Equal(HttpStatusCode.NotFound, outside.StatusCode);
    }

    [Fact]
    public async Task TheRunnerApiNeedsAPairedComputer()
    {
        await using Rig rig = await Rig.Create(listen: true);
        using HttpClient stranger = Client(rig, ownPage: false);

        using HttpResponseMessage unsigned = await stranger.PostAsJsonAsync("api/runner/PollJobs", new { version = "1.0.0" });
        using HttpResponseMessage guessed = await stranger.PostAsJsonAsync("api/runner/PairRunner", new { code = "ABCDEFGHJK", computerName = "x", platform = "linux" });

        Assert.Equal(HttpStatusCode.Unauthorized, unsigned.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, guessed.StatusCode);
    }

    [Fact]
    public async Task ALocalActionRunsOnItsUsersComputerAndNoOtherComputerSeesIt()
    {
        await using Rig rig = await Rig.Create(listen: true);
        rig.Worker.Answers[typeof(ReadActions)] = _ => new ActionsFile { Actions = [new() { Name = "Play", Script = "Play.cs", IsRemote = false }] };
        rig.Worker.Answers[typeof(ExportSources)] = request =>
        {
            string folder = Path.Combine(((ExportSources)request).Destination, "App");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "Play.cs"), "// play");
            return new SourceManifest { Files = [new() { Product = "App", Path = "Play.cs", Sha256 = "abc", Size = 7 }] };
        };
        using HttpClient mine = await Paired(rig, "developer");
        using HttpClient other = await Paired(rig, "manager");
        Computer computer = Assert.Single((await rig.Send("developer", new GetComputers())).Computers);
        string run = (await rig.Send("developer", new RunAction { ProductId = rig.ProductId, Name = "Play", LineId = rig.LineId, ComputerId = computer.Id })).Id;

        RunnerJob job = Assert.Single((await Runner(mine, new PollJobs { Version = "1.0.0" })).Jobs);
        using HttpResponseMessage stolen = await other.PostAsJsonAsync("api/runner/GetSourceManifest", new { jobId = job.Id });
        await Runner(mine, new GetSourceManifest { JobId = job.Id });
        Assert.Equal("// play", await mine.GetStringAsync($"{DevRoutes.RunnerBlob}{job.Id}?sha256=abc"));
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"{DevRoutes.RunnerBlob}{job.Id}?sha256=abc")).StatusCode);
        await Runner(mine, new FinishJob { JobId = job.Id, Success = true, OutputFiles = ["result.txt"] });

        Assert.Equal(run, job.Id);
        Assert.False(stolen.IsSuccessStatusCode);
        RunInfo info = await rig.Send("developer", new GetRun { RunId = run });
        Assert.Equal(RunState.Succeeded, info.State);
        Assert.Contains("result.txt", info.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALocalEnginesWorkIsAppliedToItsChange()
    {
        await using Rig rig = await Rig.Create(listen: true);
        using HttpClient runner = await Paired(rig, "developer");
        Computer computer = Assert.Single((await rig.Send("developer", new GetComputers())).Computers);
        await rig.Store.Run(() => rig.Store.Global.Computers.Find(computer.Id)!.IsIsolationReady = true);
        string engine = (await rig.Send("developer", new SaveEngine
        {
            SuiteId = rig.SuiteId,
            Engine = new() { Id = "", Name = "Mine", Provider = ProviderKind.Claude, IsLocal = true, ComputerId = computer.Id },
        })).Id;
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it.", EngineId = engine });

        RunnerJob job = Assert.Single((await Runner(runner, new PollJobs { Version = "1.0.0" })).Jobs, item => item.Kind == RunnerJobKind.Work);
        using HttpResponseMessage escaping = await runner.PostAsync($"{DevRoutes.RunnerUpload}{job.Id}?name=..%2Fevil", new ByteArrayContent([1]));
        using HttpResponseMessage uploaded = await runner.PostAsync($"{DevRoutes.RunnerUpload}{job.Id}?name=a.cs", new ByteArrayContent([1]));
        await Runner(runner, new FinishJob { JobId = job.Id, Success = true, Summary = "Done here.", Changed = [new() { Product = "App", Path = "a.cs", Sha256 = "x", Size = 1 }] });

        Assert.False(escaping.IsSuccessStatusCode);
        Assert.True(uploaded.IsSuccessStatusCode);
        Assert.Equal("a.cs", Assert.Single(Assert.Single(rig.Worker.Of<ApplyWork>()).Changed).Path);
        ChangeView view = await rig.Change(change);
        Assert.Equal(ChangeState.Ready, view.Summary.State);
        Assert.Contains(view.Thread, entry => entry.Text == "Done here.");
    }

    private static async Task<HttpClient> Paired(Rig rig, string user)
    {
        PairingCode code = await rig.Send(user, new CreatePairing());
        HttpClient client = Client(rig, ownPage: false);
        PairResult paired = await Runner(client, new PairRunner { Code = code.Code, ComputerName = user + "-pc", Platform = "linux" });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", paired.Token);
        return client;
    }
}
