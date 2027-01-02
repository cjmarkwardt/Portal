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
    public async Task AnyoneMayAskWhereDevIs()
    {
        await using Rig rig = await Rig.Create(listen: true);
        using HttpClient client = Client(rig, null, false);

        Assert.Equal(Rig.AppUrl, (await Runner(client, new GetAddress())).Url);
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

        using HttpResponseMessage response = await client.PostAsync("_/api/rpc/GetSession", new StringContent("{}"));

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
        using HttpResponseMessage file = await client.GetAsync($"{DevRoutes.File}?product={rig.ProductId}&line={rig.LineId}&path=a.txt");

        Assert.False(files.IsSuccessStatusCode);
        Assert.False(zip.IsSuccessStatusCode);
        Assert.False(file.IsSuccessStatusCode);
        Assert.Empty(rig.Worker.Of<ReadTreeFile>());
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
        string writer = onPrompt ? "developer" : "reporter";
        using HttpClient uploader = Client(rig, writer);
        using HttpResponseMessage uploaded = await uploader.PostAsync($"{DevRoutes.Attachments}?suite={rig.SuiteId}&name=shot.png", new ByteArrayContent([1, 2, 3]));
        Attachment file = (await uploaded.Content.ReadFromJsonAsync<Attachment>(DevJson.Options))!;
        if (onPrompt)
        {
            await rig.Send(writer, new AddChange { ProductId = rig.ProductId, LineId = rig.LineId, Prompt = "See the picture.", PromptAttachmentIds = [file.Id] });
        }
        else
        {
            await rig.Send(writer, new SendReport { ProductId = rig.ProductId, Discussion = "See the picture.", DiscussionAttachmentIds = [file.Id] });
        }

        using HttpClient developer = Client(rig, "developer");
        using HttpClient reporter = Client(rig, "reporter");
        using HttpClient outsider = Client(rig, "outsider");

        Assert.Equal(HttpStatusCode.OK, (await developer.GetAsync($"{DevRoutes.Attachments}/{file.Id}")).StatusCode);
        Assert.Equal(onPrompt ? HttpStatusCode.NotFound : HttpStatusCode.OK, (await reporter.GetAsync($"{DevRoutes.Attachments}/{file.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"{DevRoutes.Attachments}/{file.Id}")).StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("outsider")]
    public async Task WhoReadsAChangeWithTheSourceGetsTheFilesOfItsDiscussionAlone(string? user)
    {
        await using Rig rig = await Rig.Create(listen: true);
        using HttpClient uploader = Client(rig, "developer");
        List<Attachment> files = [];
        foreach (string name in (string[])["shot.png", "secret.png"])
        {
            using HttpResponseMessage uploaded = await uploader.PostAsync($"{DevRoutes.Attachments}?suite={rig.SuiteId}&name={name}", new ByteArrayContent([1, 2, 3]));
            files.Add((await uploaded.Content.ReadFromJsonAsync<Attachment>(DevJson.Options))!);
        }

        await rig.Send("developer", new AddChange { ProductId = rig.ProductId, LineId = rig.LineId, Discussion = "See.", DiscussionAttachmentIds = [files[0].Id], Prompt = "Look.", PromptAttachmentIds = [files[1].Id] });
        using HttpClient reader = Client(rig, user);
        Assert.Equal(HttpStatusCode.NotFound, (await reader.GetAsync($"{DevRoutes.Attachments}/{files[0].Id}")).StatusCode);

        await rig.Send("owner", new SetProductAccess { ProductId = rig.ProductId, Visibility = Visibility.Public, Source = Source.Everyone });

        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync($"{DevRoutes.Attachments}/{files[0].Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await reader.GetAsync($"{DevRoutes.Attachments}/{files[1].Id}")).StatusCode);
    }

    [Fact]
    public async Task ReleasesAreDownloadedOnlyByThoseWhoMay()
    {
        await using Rig rig = await Rig.Create(listen: true);
        await rig.Merged();
        await rig.Send("manager", new MakeRelease { LineId = rig.LineId });
        await rig.Ran();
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
    public async Task ABannedAccountAndAddressGetNoReleaseNotEvenAPublicOneOrWithAToken()
    {
        await using Rig rig = await Rig.Create(listen: true);
        await rig.Merged();
        await rig.Send("manager", new MakeRelease { LineId = rig.LineId });
        await rig.Ran();
        await rig.Send("owner", new SetProductAccess { ProductId = rig.ProductId, Visibility = Visibility.Public });
        string latest = $"{DevRoutes.Releases}{rig.SuiteId}/{rig.ProductId}/latest";
        string token = (await rig.Send("manager", new CreateToken { ProductId = rig.ProductId, Name = "Server" })).Text;
        using HttpClient banned = Client(rig, "outsider");
        banned.DefaultRequestHeaders.Add("X-Test-Address", "203.0.113.7");
        using HttpClient anonymous = Client(rig, ownPage: false);
        anonymous.DefaultRequestHeaders.Add("X-Test-Address", "203.0.113.7");
        using HttpClient elsewhere = Client(rig, ownPage: false);
        using HttpResponseMessage before = await banned.GetAsync(latest);
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);

        await rig.Send("manager", new BanUser { SuiteId = rig.SuiteId, UserId = "outsider" });

        Assert.Equal(HttpStatusCode.Forbidden, (await banned.GetAsync(latest)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await anonymous.GetAsync(latest)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await anonymous.GetAsync($"{latest}?token={token}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await elsewhere.GetAsync(latest)).StatusCode);
    }

    [Fact]
    public async Task TheRunnerApiNeedsAPairedComputer()
    {
        await using Rig rig = await Rig.Create(listen: true);
        using HttpClient stranger = Client(rig, ownPage: false);

        using HttpResponseMessage unsigned = await stranger.PostAsJsonAsync("_/api/runner/PollJobs", new { version = "1.0.0" });
        using HttpResponseMessage guessed = await stranger.PostAsJsonAsync("_/api/runner/PairRunner", new { code = "ABCDEFGHJK", machineId = "x", computerName = "x", platform = "linux" });

        Assert.Equal(HttpStatusCode.Unauthorized, unsigned.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, guessed.StatusCode);
    }

    [Fact]
    public async Task ALocalActionRunsOnItsUsersComputerAndNoOtherComputerSeesIt()
    {
        await using Rig rig = await Rig.Create(listen: true);
        rig.Worker.Answers[typeof(ReadActions)] = _ => new ActionsFile { Actions = [new() { Name = "Play", Script = "Play.cs" }] };
        rig.Worker.Answers[typeof(FindSources)] = _ => new SourcesFound { Sources = [new() { ProductId = rig.ProductId, Name = "App", LineId = rig.LineId, Commit = "abc", IsMerged = true }] };
        rig.Worker.Served = "a pack"u8.ToArray();
        RunStarted started = await rig.Send("developer", new RunAction { ProductId = rig.ProductId, Name = "Play", LineId = rig.LineId });
        using HttpClient mine = Client(rig, ownPage: false);
        mine.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", started.Ticket);
        (HttpClient other, _) = await Paired(rig, "manager");
        using HttpClient others = other;

        using HttpResponseMessage early = await mine.PostAsJsonAsync("_/api/runner/GetSourceManifest", new { jobId = started.Id });
        RunnerJob job = await Runner(mine, new ClaimRun { RunId = started.Id });
        using HttpResponseMessage stolen = await others.PostAsJsonAsync("_/api/runner/GetSourceManifest", new { jobId = job.Id });
        await Runner(mine, new GetSourceManifest { JobId = job.Id });
        using HttpResponseMessage fetched = await mine.PostAsync($"{DevRoutes.RunnerFetch}{job.Id}/{rig.ProductId}", new ByteArrayContent([1]));
        using HttpResponseMessage another = await mine.PostAsync($"{DevRoutes.RunnerFetch}{job.Id}/other", new ByteArrayContent([1]));
        using HttpResponseMessage foreign = await others.PostAsync($"{DevRoutes.RunnerFetch}{job.Id}/{rig.ProductId}", new ByteArrayContent([1]));
        using HttpResponseMessage pushed = await mine.PostAsync($"{DevRoutes.RunnerPush}{job.Id}?commit=abc&upload={new string('a', 32)}&offset=0&size=1", new ByteArrayContent([1]));
        Assert.Equal("a pack", await fetched.Content.ReadAsStringAsync());
        Assert.Equal("abc", Assert.Single(Assert.Single(rig.Worker.Views).Refs).Commit);
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (another.StatusCode, foreign.StatusCode));
        Assert.False(pushed.IsSuccessStatusCode);
        await Runner(mine, new FinishJob { JobId = job.Id, Success = true, Files = [new() { Name = "result.txt", Size = 1, Sha256 = "" }] });

        Assert.Equal(started.Id, job.Id);
        Assert.False(early.IsSuccessStatusCode);
        Assert.False(stolen.IsSuccessStatusCode);
        RunInfo info = await rig.Send("developer", new GetRun { RunId = started.Id });
        Assert.Equal(RunState.Succeeded, info.State);
        Assert.Contains("result.txt", info.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALocalEnginesWorkIsAppliedToItsChange()
    {
        await using Rig rig = await Rig.Create(listen: true);
        (HttpClient client, string id) = await Paired(rig, "developer");
        using HttpClient runner = client;
        string engine = await new RunnerRig(rig, id).Engine("developer");
        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "developer", Role = Role.Host });
        string agent = await rig.AddAgent("Mine", "developer", [[engine]], false);
        string change = await rig.Report();
        await rig.Send("developer", new SetAgent { ChangeId = change, AgentId = agent });
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });

        RunnerJob job = Assert.Single((await Runner(runner, new PollJobs { Version = rig.RunnerVersion, IsIsolationReady = true })).Jobs, item => item.Kind == RunnerJobKind.Work);
        await Runner(runner, new GetSourceManifest { JobId = job.Id });
        string content = Convert.ToHexStringLower(SHA256.HashData([2]));
        rig.Worker.Answers[typeof(TakePush)] = _ => new PushReceived { Wanted = [new() { Id = content, Size = 1 }] };
        string commit = new('c', 40);
        using HttpResponseMessage unasked = await runner.PostAsync($"{DevRoutes.RunnerLfs}{job.Id}/{rig.ProductId}/{content}?offset=0&size=1", new ByteArrayContent([2]));
        using HttpResponseMessage pushed = await runner.PostAsync($"{DevRoutes.RunnerPush}{job.Id}?commit={commit}&upload={commit[..32]}&offset=0&size=1", new ByteArrayContent([1]));
        using HttpResponseMessage large = await runner.PostAsync($"{DevRoutes.RunnerLfs}{job.Id}/{rig.ProductId}/{content}?offset=0&size=1", new ByteArrayContent([2]));
        await Runner(runner, new FinishJob { JobId = job.Id, Success = true, Summary = "Done here.", Pushed = commit });

        Assert.Equal(HttpStatusCode.NotFound, unasked.StatusCode);
        Assert.True(pushed.IsSuccessStatusCode, await pushed.Content.ReadAsStringAsync());
        Assert.True(large.IsSuccessStatusCode, await large.Content.ReadAsStringAsync());
        Assert.Equal(content, Assert.Single(rig.Worker.Of<KeepLfs>()).Content.Id);
        Assert.Equal(commit, Assert.Single(rig.Worker.Of<ApplyWork>()).Commit);
        ChangeView view = await rig.Change(change);
        Assert.Equal(ChangeState.Ready, view.Summary.State);
        Assert.Contains(view.Thread, entry => entry.Text == "Done here.");
    }

    private static async Task<(HttpClient Client, string Id)> Paired(Rig rig, string user)
    {
        PairingCode code = await rig.Send(user, new CreatePairing());
        HttpClient client = Client(rig, ownPage: false);
        PairResult paired = await Runner(client, new PairRunner { Code = code.Code, MachineId = user, ComputerName = user + "-pc", Platform = "linux", IsIsolationReady = true });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", paired.Token);
        return (client, paired.ComputerId);
    }
}
