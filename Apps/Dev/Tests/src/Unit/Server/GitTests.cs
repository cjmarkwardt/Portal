namespace Markwardt.Portal.Dev.Tests;

/// <summary>Cloning with git: who is let in, what they are offered and what holds them back. The worker is faked.</summary>
public sealed class GitTests
{
    [Fact]
    public async Task ATokenIsShownOnceKeptHashedAndRevoked()
    {
        await using Rig rig = await Rig.Create();

        string token = (await rig.Send("developer", new CreateGitToken { Name = " Laptop " })).Text;

        CloneView view = await rig.Send("developer", new GetClone { ProductId = rig.ProductId });
        GitToken listed = Assert.Single(view.Tokens);
        Assert.Equal(("Laptop", true), (listed.Name, view.NeedsToken));
        Assert.StartsWith($"{Rig.AppUrl}/", view.Url);
        Assert.EndsWith(".git", view.Url);
        await rig.Store.Run(() => Assert.DoesNotContain(token, Assert.Single(rig.Store.Global.GitTokens).Hash));
        Assert.Empty((await rig.Send("owner", new GetClone { ProductId = rig.ProductId })).Tokens);

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new RevokeGitToken { TokenId = listed.Id }));
        await rig.Send("developer", new RevokeGitToken { TokenId = listed.Id });

        Assert.Empty((await rig.Send("developer", new GetClone { ProductId = rig.ProductId })).Tokens);
    }

    [Fact]
    public async Task ATokenTakesANameAnAccountAndAHandfulOfThemAtMost()
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new CreateGitToken { Name = " " }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new CreateGitToken { Name = new string('x', 81) }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send(null, new CreateGitToken { Name = "Nobody" }));
        for (int index = 0; index < 20; index++)
        {
            await rig.Send("developer", new CreateGitToken { Name = $"Token {index}" });
        }

        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new CreateGitToken { Name = "One Too Many" }));
    }

    [Fact]
    public async Task TheCloneAddressIsForThoseWhoGetTheSource()
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new GetClone { ProductId = rig.ProductId }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send(null, new GetClone { ProductId = rig.ProductId }));
        await Open(rig);

        CloneView view = await rig.Send(null, new GetClone { ProductId = rig.ProductId });

        Assert.False(view.NeedsToken);
        Assert.Empty(view.Tokens);
    }

    [Fact]
    public async Task WhoeverGivesNoTokenLearnsNothingOfWhatIsNotOpen()
    {
        await using Rig rig = await Rig.Create(listen: true);
        CloneView view = await rig.Send("owner", new GetClone { ProductId = rig.ProductId });
        string path = view.Url[(Rig.AppUrl.Length + 1)..];
        using HttpClient git = Client(rig);

        (HttpStatusCode Status, string Body, string Challenge) there = await Refs(git, path);
        (HttpStatusCode Status, string Body, string Challenge) nowhere = await Refs(git, "suite/nothing.git");
        (HttpStatusCode Status, string Body, string Challenge) noSuite = await Refs(git, "nothing/app.git");

        Assert.Equal(HttpStatusCode.Unauthorized, there.Status);
        Assert.StartsWith("Basic realm=", there.Challenge);
        Assert.Equal(there, nowhere);
        Assert.Equal(there, noSuite);
        Assert.Empty(rig.Worker.Views);
    }

    [Fact]
    public async Task ATokenGetsWhatItsAccountDoesAndNoLoginOfTheBrowserCounts()
    {
        await using Rig rig = await Rig.Create(listen: true);
        string path = await Path(rig);
        using HttpClient git = Client(rig);

        // The test's header stands in for the portal's login cookie.
        git.DefaultRequestHeaders.Add("X-Test-User", "owner");
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refs(git, path)).Status);

        string developer = (await rig.Send("developer", new CreateGitToken { Name = "Laptop" })).Text;
        string reporter = (await rig.Send("reporter", new CreateGitToken { Name = "Laptop" })).Text;

        Assert.Equal(HttpStatusCode.OK, (await Refs(git, path, developer)).Status);
        (HttpStatusCode Status, string Body, string Challenge) kept = await Refs(git, path, reporter);
        Assert.Equal(HttpStatusCode.NotFound, kept.Status);
        Assert.Equal(kept, await Refs(git, "suite/nothing.git", reporter));

        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "developer", Role = Role.Reporter });
        Assert.Equal(HttpStatusCode.NotFound, (await Refs(git, path, developer)).Status);
    }

    [Fact]
    public async Task ASuiteRefusesThoseItBans()
    {
        await using Rig rig = await Rig.Create(listen: true);
        await Open(rig);
        string path = await Path(rig);
        string token = (await rig.Send("outsider", new CreateGitToken { Name = "Laptop" })).Text;
        using HttpClient git = Client(rig);
        git.DefaultRequestHeaders.Add("X-Test-Address", "203.0.113.7");
        Assert.Equal(HttpStatusCode.OK, (await Refs(git, path, token)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Refs(git, path)).Status);

        // Cloning with a token is a use of the suite, so the address it came from is banned with the account.
        await rig.Send("owner", new BanUser { SuiteId = rig.SuiteId, UserId = "outsider" });

        Assert.Equal(HttpStatusCode.NotFound, (await Refs(git, path, token)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refs(git, path)).Status);
    }

    [Fact]
    public async Task ATokenStopsWithItsAccountAndGoesWithItsDevices()
    {
        await using Rig rig = await Rig.Create(listen: true);
        string path = await Path(rig);
        string token = (await rig.Send("developer", new CreateGitToken { Name = "Laptop" })).Text;
        using HttpClient git = Client(rig);

        rig.Disabled.Add("developer");
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refs(git, path, token)).Status);
        rig.Disabled.Remove("developer");
        Assert.Equal(HttpStatusCode.OK, (await Refs(git, path, token)).Status);

        await rig.Get<IPortalModuleHooks>().ForgetDevices("developer");

        Assert.Equal(HttpStatusCode.Unauthorized, (await Refs(git, path, token)).Status);
        Assert.Empty((await rig.Send("developer", new GetClone { ProductId = rig.ProductId })).Tokens);
    }

    [Fact]
    public async Task ADeletedAccountsTokensGo()
    {
        await using Rig rig = await Rig.Create(listen: true);
        string path = await Path(rig);
        string token = (await rig.Send("developer", new CreateGitToken { Name = "Laptop" })).Text;
        using HttpClient git = Client(rig);

        await rig.Get<IPortalModuleHooks>().DeleteAccount("developer", false);

        Assert.Equal(HttpStatusCode.Unauthorized, (await Refs(git, path, token)).Status);
        await rig.Store.Run(() => Assert.Empty(rig.Store.Global.GitTokens));
    }

    [Fact]
    public async Task ARestoreBringsNoRevokedTokenBack()
    {
        await using Rig rig = await Rig.Create(listen: true);
        string path = await Path(rig);
        string revoked = (await rig.Send("developer", new CreateGitToken { Name = "Old" })).Text;
        IPortalModuleHooks hooks = rig.Get<IPortalModuleHooks>();
        string folder = Directory.CreateDirectory(System.IO.Path.Combine(rig.Folder, "portal-backup")).FullName;
        await hooks.Backup(folder);
        string id = Assert.Single((await rig.Send("developer", new GetClone { ProductId = rig.ProductId })).Tokens).Id;
        await rig.Send("developer", new RevokeGitToken { TokenId = id });
        string kept = (await rig.Send("developer", new CreateGitToken { Name = "New" })).Text;

        await hooks.Restore(folder);

        using HttpClient git = Client(rig);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refs(git, path, revoked)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Refs(git, path, kept)).Status);
    }

    [Fact]
    public async Task AnAddressWithTooManyBadTokensIsRefusedForAWhile()
    {
        await using Rig rig = await Rig.Create(listen: true);
        string path = await Path(rig);
        string token = (await rig.Send("developer", new CreateGitToken { Name = "Laptop" })).Text;
        using HttpClient guesser = Client(rig);
        guesser.DefaultRequestHeaders.Add("X-Test-Address", "203.0.113.7");
        using HttpClient other = Client(rig);
        other.DefaultRequestHeaders.Add("X-Test-Address", "203.0.113.8");

        for (int attempt = 0; attempt < 20; attempt++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await Refs(guesser, path, "devgit_wrong")).Status);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await Refs(guesser, path, token)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Refs(other, path, token)).Status);
        rig.Time.Pass(TimeSpan.FromMinutes(16));
        Assert.Equal(HttpStatusCode.OK, (await Refs(guesser, path, token)).Status);
    }

    [Fact]
    public async Task ThoseWithoutATokenRunOnlySoManyAtATime()
    {
        await using Rig rig = await Rig.Create(listen: true);
        await Open(rig);
        string path = await Path(rig);
        string token = (await rig.Send("developer", new CreateGitToken { Name = "Laptop" })).Text;
        IGitLimits limits = rig.Get<IGitLimits>();
        limits.Patience = TimeSpan.FromMilliseconds(100);
        using HttpClient git = Client(rig);
        git.DefaultRequestHeaders.Add("X-Test-Address", "203.0.113.7");
        IDisposable first = (await limits.Enter("hashed 203.0.113.7", false))!;
        IDisposable second = (await limits.Enter("hashed 203.0.113.7", false))!;

        Assert.Equal(HttpStatusCode.TooManyRequests, (await Refs(git, path)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Refs(git, path, token)).Status);
        IDisposable third = (await limits.Enter("other", false))!;
        IDisposable fourth = (await limits.Enter("other", false))!;
        Assert.Null(await limits.Enter("third", false));

        limits.Patience = TimeSpan.FromSeconds(30);
        Task<IDisposable?> waiting = limits.Enter("third", false);
        Assert.False(waiting.IsCompleted);
        first.Dispose();
        first.Dispose();
        Assert.NotNull(await waiting);
        second.Dispose();
        third.Dispose();
        fourth.Dispose();
    }

    [Fact]
    public async Task AReadersViewNamesLinesUnmergedChangesAndNothingInside()
    {
        await using Rig rig = await Rig.Create(listen: true);
        string merged = await rig.Merged();
        string open = await rig.Report();
        await Open(rig);
        using HttpClient git = Client(rig);

        Assert.Equal(HttpStatusCode.OK, (await Refs(git, await Path(rig))).Status);

        GitView view = Assert.Single(rig.Worker.Views);
        string line = (await rig.Send("owner", new GetProduct { ProductId = rig.ProductId })).Lines[0].Name;
        Assert.Equal(line, view.Head);
        int number = (await rig.Change(open)).Summary.Number;
        Assert.Equal([($"refs/heads/{line}", rig.LineId, null), ($"refs/heads/changes/{number}", null, open)], view.Refs.Select(item => (item.Name, item.LineId, item.ChangeId)));
        Assert.DoesNotContain(view.Refs, item => item.ChangeId == merged);
    }

    [Fact]
    public async Task ASingleProductSuiteIsClonedAtItsOwnAddressAndStillSoAfterwards()
    {
        await using Rig rig = await Rig.Create(listen: true);
        string suite = (await rig.Send("owner", new CreateSuite { Name = "Tool", UrlId = "tool", Single = new() { Kind = ProductKind.Rolling } })).Id;
        ProductSummary only = Assert.Single((await rig.Send("owner", new GetSuite { SuiteId = suite })).Products);
        Assert.Equal($"{Rig.AppUrl}/tool.git", (await rig.Send("owner", new GetClone { ProductId = only.Id })).Url);
        string token = (await rig.Send("owner", new CreateGitToken { Name = "Laptop" })).Text;
        using HttpClient git = Client(rig);

        Assert.Equal(HttpStatusCode.OK, (await Refs(git, "tool.git", token)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Refs(git, "tool/-.git", token)).Status);
        await rig.Send("owner", new SetSingleProduct { SuiteId = suite, IsSingle = false });
        Assert.Equal(HttpStatusCode.OK, (await Refs(git, "tool.git", token)).Status);
        Assert.Equal($"{Rig.AppUrl}/tool/tool.git", (await rig.Send("owner", new GetClone { ProductId = only.Id })).Url);

        // A rename breaks remotes, as it does links.
        await rig.Send("owner", new SetSuiteUrlId { SuiteId = suite, UrlId = "other" });
        Assert.Equal(HttpStatusCode.NotFound, (await Refs(git, "tool.git", token)).Status);
    }

    [Fact]
    public async Task NothingCanBePushed()
    {
        await using Rig rig = await Rig.Create(listen: true);
        await Open(rig);
        string path = await Path(rig);
        using HttpClient git = Client(rig);

        foreach (string repository in (string[])[path, "suite/nothing.git"])
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await git.GetAsync($"{repository}/info/refs?service=git-receive-pack")).StatusCode);
            using ByteArrayContent pack = new([]);
            Assert.Equal(HttpStatusCode.Forbidden, (await git.PostAsync($"{repository}/git-receive-pack", pack)).StatusCode);
            using StringContent upload = new("""{"operation":"upload","objects":[]}""", Encoding.UTF8, "application/vnd.git-lfs+json");
            Assert.Equal(HttpStatusCode.Forbidden, (await git.PostAsync($"{repository}/info/lfs/objects/batch", upload)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await git.PostAsync($"{path}/info/lfs/locks/verify", new StringContent("{}"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await git.GetAsync($"{path}/info/refs")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await git.GetAsync($"{path}/HEAD")).StatusCode);
        Assert.Empty(rig.Worker.Views);
    }

    [Theory]
    [InlineData("""[1]""", HttpStatusCode.BadRequest)]
    [InlineData("""{""", HttpStatusCode.BadRequest)]
    [InlineData("""{"operation":"download"}""", HttpStatusCode.BadRequest)]
    [InlineData("""{"operation":"download","objects":[{"oid":"../../config"}]}""", HttpStatusCode.UnprocessableEntity)]
    [InlineData("""{"operation":"download","objects":[1]}""", HttpStatusCode.UnprocessableEntity)]
    public async Task AMalformedRequestForLargeFilesIsRefused(string body, HttpStatusCode status)
    {
        await using Rig rig = await Rig.Create(listen: true);
        await Open(rig);
        using HttpClient git = Client(rig);
        using StringContent content = new(body, Encoding.UTF8, "application/vnd.git-lfs+json");

        using HttpResponseMessage response = await git.PostAsync($"{await Path(rig)}/info/lfs/objects/batch", content);

        Assert.Equal(status, response.StatusCode);
    }

    [Fact]
    public async Task LargeFilesAreOfferedAtTheirAddressToTheTokenThatAsked()
    {
        await using Rig rig = await Rig.Create(listen: true);
        string path = await Path(rig);
        string token = (await rig.Send("developer", new CreateGitToken { Name = "Laptop" })).Text;
        string here = new('a', 64);
        string gone = new('b', 64);
        rig.Worker.Answers[typeof(FindLfs)] = request => new LfsFound { Sizes = ((FindLfs)request).Ids.Where(id => id == here).ToDictionary(id => id, _ => 5L) };
        rig.Worker.Contents[here] = "hello"u8.ToArray();
        using HttpClient git = Client(rig);
        git.DefaultRequestHeaders.Authorization = Basic(token);
        using StringContent content = new($$"""{"operation":"download","objects":[{"oid":"{{here}}","size":5},{"oid":"{{gone}}","size":5}]}""", Encoding.UTF8, "application/vnd.git-lfs+json");

        using HttpResponseMessage batch = await git.PostAsync($"{path}/info/lfs/objects/batch", content);

        using JsonDocument answer = JsonDocument.Parse(await batch.Content.ReadAsStringAsync());
        JsonElement found = answer.RootElement.GetProperty("objects")[0];
        Assert.Equal($"{Rig.AppUrl}/{path}/info/lfs/objects/{here}", found.GetProperty("actions").GetProperty("download").GetProperty("href").GetString());
        Assert.Equal(git.DefaultRequestHeaders.Authorization.ToString(), found.GetProperty("actions").GetProperty("download").GetProperty("header").GetProperty("Authorization").GetString());
        Assert.Equal(404, answer.RootElement.GetProperty("objects")[1].GetProperty("error").GetProperty("code").GetInt32());

        using HttpResponseMessage file = await git.GetAsync($"{path}/info/lfs/objects/{here}");
        Assert.Equal("hello", await file.Content.ReadAsStringAsync());
        Assert.Equal("attachment", file.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal(HttpStatusCode.NotFound, (await git.GetAsync($"{path}/info/lfs/objects/{gone}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await git.GetAsync($"{path}/info/lfs/objects/..%2F..%2Fconfig")).StatusCode);
    }

    [Theory]
    [InlineData("bytes=2-", null, HttpStatusCode.PartialContent, "llo", "bytes 2-4/5")]
    [InlineData("bytes=1-2", null, HttpStatusCode.PartialContent, "el", "bytes 1-2/5")]
    [InlineData("bytes=3-99", null, HttpStatusCode.PartialContent, "lo", "bytes 3-4/5")]
    [InlineData("bytes=0-", "same", HttpStatusCode.PartialContent, "hello", "bytes 0-4/5")]
    [InlineData("bytes=2-", "\"other\"", HttpStatusCode.OK, "hello", null)]
    [InlineData("bytes=0-1,3-4", null, HttpStatusCode.OK, "hello", null)]
    [InlineData("bytes=3-1", null, HttpStatusCode.OK, "hello", null)]
    [InlineData("lines=1-2", null, HttpStatusCode.OK, "hello", null)]
    [InlineData("bytes=5-", null, HttpStatusCode.RequestedRangeNotSatisfiable, null, "bytes */5")]
    public async Task ADownloadOfALargeFileGoesOnWhereItStopped(string range, string? condition, HttpStatusCode status, string? expected, string? given)
    {
        await using Rig rig = await Rig.Create(listen: true);
        await Open(rig);
        string id = new('a', 64);
        rig.Worker.Answers[typeof(FindLfs)] = _ => new LfsFound { Sizes = new Dictionary<string, long> { [id] = 5 } };
        rig.Worker.Contents[id] = "hello"u8.ToArray();
        using HttpClient git = Client(rig);
        using HttpRequestMessage request = new(HttpMethod.Get, $"{await Path(rig)}/info/lfs/objects/{id}");
        request.Headers.TryAddWithoutValidation("Range", range);
        if (condition is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Range", condition == "same" ? $"\"{id}\"" : condition);
        }

        using HttpResponseMessage response = await git.SendAsync(request);

        string body = await response.Content.ReadAsStringAsync();
        Assert.Equal((status, given), (response.StatusCode, response.Content.Headers.ContentRange?.ToString()));
        if (expected is not null)
        {
            Assert.Equal((expected, $"\"{id}\""), (body, response.Headers.ETag?.Tag));
        }
    }

    [Fact]
    public async Task ALargeFileThatEndsEarlyIsCutOff()
    {
        await using Rig rig = await Rig.Create(listen: true);
        await Open(rig);
        string id = new('a', 64);
        rig.Worker.Answers[typeof(FindLfs)] = _ => new LfsFound { Sizes = new Dictionary<string, long> { [id] = 9 } };
        rig.Worker.Contents[id] = "hello"u8.ToArray();
        using HttpClient git = Client(rig);

        await Assert.ThrowsAsync<HttpRequestException>(async () => await git.GetByteArrayAsync($"{await Path(rig)}/info/lfs/objects/{id}"));
    }

    [Fact]
    public async Task MaintenanceRefusesGit()
    {
        await using Rig rig = await Rig.Create(listen: true);
        await Open(rig);
        string path = await Path(rig);
        using HttpClient git = Client(rig);

        rig.InMaintenance = true;

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await Refs(git, path)).Status);
    }

    private static HttpClient Client(Rig rig)
        => new() { BaseAddress = new(rig.App.Urls.First() + "/") };

    private static AuthenticationHeaderValue Basic(string token)
        => new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"git:{token}")));

    private static Task Open(Rig rig)
        => rig.Send("owner", new SetProductAccess { ProductId = rig.ProductId, Visibility = Visibility.Public, Source = Source.Everyone });

    private static async Task<string> Path(Rig rig)
        => (await rig.Send("owner", new GetClone { ProductId = rig.ProductId })).Url[(Rig.AppUrl.Length + 1)..];

    private static async Task<(HttpStatusCode Status, string Body, string Challenge)> Refs(HttpClient git, string path, string? token = null)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, $"{path}/info/refs?service=git-upload-pack");
        if (token is not null)
        {
            request.Headers.Authorization = Basic(token);
        }

        using HttpResponseMessage response = await git.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(), response.Headers.WwwAuthenticate.ToString());
    }
}
