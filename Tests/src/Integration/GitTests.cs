namespace Markwardt.Portal.Tests.Integration;

/// <summary>Cloning products with the computer's git and git lfs, through a real portal and Dev's real worker.</summary>
public sealed class GitTests
{
    private static readonly string attributes = "write .gitattributes *.bin filter=lfs diff=lfs merge=lfs -text\\n\n";

    [Fact]
    public async Task AnOpenProductIsClonedAndFetchedWithoutATokenAndTakesNoPush()
    {
        await using DevPortal dev = await DevPortal.Start();
        Workspace work = await Workspace.Create(dev);
        await dev.Admin.Send(new SetProductAccess { ProductId = work.Library, Visibility = Visibility.Public, Source = Source.Everyone });
        string first = await dev.Admin.Report(work.Library, work.LibraryLine, "Files");
        await dev.Admin.Work(first, attributes + "write hello.bin large file content\nrun head -c 12000000 /dev/urandom > big.bin\nrun head -c 30000000 /dev/urandom > noise.dat\nwrite readme.txt one");
        await dev.Admin.Merge(first);
        string open = await dev.Admin.Report(work.Library, work.LibraryLine, "Draft");
        await dev.Admin.Work(open, "write draft.txt unmerged");
        string version = (await work.Release(work.LibraryLine)).Summary.Version;
        string url = (await dev.Admin.Send(new GetClone { ProductId = work.Library })).Url;
        int number = (await dev.Admin.Change(open)).Summary.Number;
        using GitClient git = await GitClient.Start(dev.Portal.Config.Port);
        string clone = Path.Combine(git.Folder, "library");

        await git.Must(git.Folder, "clone", url, "library");

        Assert.Equal("0.1", (await git.Must(clone, "branch", "--show-current")).Trim());
        Assert.Equal("one", await File.ReadAllTextAsync(Path.Combine(clone, "readme.txt")));
        Assert.Equal("large file content", await File.ReadAllTextAsync(Path.Combine(clone, "hello.bin")));
        Assert.StartsWith("version https://git-lfs", await git.Must(clone, "cat-file", "blob", "HEAD:hello.bin"));
        Assert.Equal(12000000, new FileInfo(Path.Combine(clone, "big.bin")).Length);
        Assert.Equal(30000000, new FileInfo(Path.Combine(clone, "noise.dat")).Length);
        Assert.False(File.Exists(Path.Combine(clone, "draft.txt")));
        Assert.Equal(["HEAD", "refs/heads/0.1", $"refs/heads/changes/{number}", $"refs/tags/{version}"], await Names(git, url));
        await git.Must(clone, "checkout", "--quiet", $"changes/{number}");
        Assert.Equal("unmerged", await File.ReadAllTextAsync(Path.Combine(clone, "draft.txt")));
        await git.Must(clone, "checkout", "--quiet", version);
        await git.Must(clone, "checkout", "--quiet", "0.1");

        // A later merge is fetched, and the change that went into the line is no longer named.
        await dev.Admin.Merge(open);
        await git.Must(clone, "pull", "--quiet");
        Assert.Equal("unmerged", await File.ReadAllTextAsync(Path.Combine(clone, "draft.txt")));
        Assert.Equal(["HEAD", "refs/heads/0.1", $"refs/tags/{version}"], await Names(git, url));

        await git.Must(git.Folder, "clone", "--depth=1", url, "shallow");
        Assert.Equal("1", (await git.Must(Path.Combine(git.Folder, "shallow"), "rev-list", "--count", "HEAD")).Trim());

        await File.WriteAllTextAsync(Path.Combine(clone, "mine.txt"), "mine");
        await File.WriteAllTextAsync(Path.Combine(clone, "mine.bin"), "my large file");
        await git.Must(clone, "add", ".");
        await git.Must(clone, "commit", "--quiet", "-m", "Mine");
        foreach (string[] push in (string[][])[["push", "origin", "HEAD"], ["lfs", "push", "--all", "origin"], ["push", "--no-verify", "origin", "HEAD:refs/heads/new"]])
        {
            (int code, string output) = await git.Run(clone, push);
            Assert.True(code != 0, output);
        }

        Assert.Contains("Push is not supported", (await git.Run(clone, "push", "--no-verify", "origin", "HEAD")).Output);
        Assert.Equal(["HEAD", "refs/heads/0.1", $"refs/tags/{version}"], await Names(git, url));

        await OnlyWhatIsNamedIsHandedOut(dev, work, url);
        await AClientThatGivesUpStopsGit(dev, url);
    }

    [Fact]
    public async Task APrivateProductTakesATokenOfSomeoneWhoGetsItsSource()
    {
        await using DevPortal dev = await DevPortal.Start();
        Workspace work = await Workspace.Create(dev);
        string change = await dev.Admin.Report(work.App, work.AppLine, "Files");
        await dev.Admin.Work(change, attributes + "write secret.bin only for developers\nwrite code.txt private");
        await dev.Admin.Merge(change);
        DevUser developer = await work.Member("developer@example.test", DevRole.Developer);
        DevUser reporter = await work.Member("reporter@example.test", DevRole.Reporter);
        CloneView address = await developer.Send(new GetClone { ProductId = work.App });
        Assert.True(address.NeedsToken);
        string url = address.Url;
        string nothing = url.Replace(".git", "-nothing.git", StringComparison.Ordinal);
        string token = (await developer.Send(new CreateGitToken { Name = "Laptop" })).Text;
        string other = (await reporter.Send(new CreateGitToken { Name = "Laptop" })).Text;

        // Without a token nothing tells what is there from what is not, and no login of a browser stands in for one.
        using GitClient anonymous = await GitClient.Start(dev.Portal.Config.Port);
        (int Code, string Output) refused = await anonymous.Run(anonymous.Folder, "ls-remote", url);
        (int Code, string Output) missing = await anonymous.Run(anonymous.Folder, "ls-remote", nothing);
        Assert.NotEqual(0, refused.Code);
        Assert.Contains("could not read Username", refused.Output);
        Assert.Equal(refused, (missing.Code, missing.Output.Replace("-nothing.git", ".git", StringComparison.Ordinal)));
        Assert.Equal(HttpStatusCode.Unauthorized, await Refs(developer.Browser, url));
        Assert.Equal(HttpStatusCode.Unauthorized, await Refs(dev.Admin.Browser, url));

        using GitClient keeping = await GitClient.Start(dev.Portal.Config.Port, other);
        (int Code, string Output) kept = await keeping.Run(keeping.Folder, "ls-remote", url);
        (int Code, string Output) none = await keeping.Run(keeping.Folder, "ls-remote", nothing);
        Assert.Contains("not found", kept.Output);
        Assert.Equal(kept, (none.Code, none.Output.Replace("-nothing.git", ".git", StringComparison.Ordinal)));

        using GitClient git = await GitClient.Start(dev.Portal.Config.Port, token);
        string clone = Path.Combine(git.Folder, "app");
        await git.Must(git.Folder, "clone", url, "app");
        Assert.Equal("main", (await git.Must(clone, "branch", "--show-current")).Trim());
        Assert.Equal("private", await File.ReadAllTextAsync(Path.Combine(clone, "code.txt")));
        Assert.Equal("only for developers", await File.ReadAllTextAsync(Path.Combine(clone, "secret.bin")));
        Assert.StartsWith("version https://git-lfs", await git.Must(clone, "cat-file", "blob", "HEAD:secret.bin"));

        // The large file of the private product is not to be had at the address of an open one.
        await dev.Admin.Send(new SetProductAccess { ProductId = work.Library, Visibility = Visibility.Public, Source = Source.Everyone });
        string open = (await dev.Admin.Send(new GetClone { ProductId = work.Library })).Url;
        string id = Convert.ToHexStringLower(SHA256.HashData("only for developers"u8));
        using HttpRequestMessage across = new(HttpMethod.Get, $"{open}/info/lfs/objects/{id}");
        Assert.Equal(HttpStatusCode.NotFound, (await dev.Admin.Browser.Send(across)).Status);

        // A disabled account's token stops, and goes on once the account is enabled again.
        await dev.Admin.Browser.Do($"{dev.Portal.Url}/_portal/admin/users/{developer.Id}/disable");
        Assert.NotEqual(0, (await git.Run(clone, "fetch")).Code);
        await dev.Admin.Browser.Do($"{dev.Portal.Url}/_portal/admin/users/{developer.Id}/enable");
        await git.Must(clone, "fetch");

        DevUser again = await dev.Enter(dev.Keep(await dev.Portal.SignedIn("developer@example.test")));
        await again.Send(new RevokeGitToken { TokenId = Assert.Single((await again.Send(new GetClone { ProductId = work.App })).Tokens).Id });
        (int revoked, string said) = await git.Run(clone, "fetch");
        Assert.NotEqual(0, revoked);
        Assert.Contains("Authentication failed", said);

        using GitClient banned = await GitClient.Start(dev.Portal.Config.Port, (await again.Send(new CreateGitToken { Name = "Desktop" })).Text);
        await banned.Must(banned.Folder, "ls-remote", url);
        await dev.Admin.Send(new BanUser { SuiteId = work.Suite, UserId = developer.Id });
        Assert.Contains("not found", (await banned.Run(banned.Folder, "ls-remote", url)).Output);

        // A disabled module refuses git as it does everything.
        await dev.Admin.Browser.Do($"{dev.Portal.Url}/_portal/admin/modules/dev/disable");
        Assert.Contains("503", (await anonymous.Run(anonymous.Folder, "ls-remote", open)).Output);
    }

    private static async Task<IReadOnlyList<string>> Names(GitClient git, string url)
        => [.. (await git.Must(git.Folder, "ls-remote", url)).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split('\t')[1])];

    private static async Task<HttpStatusCode> Refs(Browser browser, string url)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, $"{url}/info/refs?service=git-upload-pack");
        return (await browser.Send(request)).Status;
    }

    private static HttpRequestMessage Want(string url, string commit)
    {
        string want = $"want {commit} side-band-64k\n";
        HttpRequestMessage request = new(HttpMethod.Post, $"{url}/git-upload-pack")
        {
            Content = new ByteArrayContent(Encoding.ASCII.GetBytes($"{want.Length + 4:x4}{want}00000009done\n"))
        };
        request.Content.Headers.ContentType = new("application/x-git-upload-pack-request");
        request.Headers.Add("Git-Protocol", "version=2");
        return request;
    }

    // A commit of the repository that no name reaches, such as what is being prepared, is not handed to who knows of it.
    private static async Task OnlyWhatIsNamedIsHandedOut(DevPortal dev, Workspace work, string url)
    {
        string repository = Assert.Single(Directory.GetDirectories(dev.Portal.Config.DataFolder, $"{work.Library}.git", SearchOption.AllDirectories));
        using GitClient git = await GitClient.Start(dev.Portal.Config.Port);
        string tree = (await git.Must(repository, "--git-dir=.", "rev-parse", "refs/heads/lines/" + work.LibraryLine + "^{tree}")).Trim();
        string hidden = (await git.Must(repository, "--git-dir=.", "commit-tree", tree, "-m", "Hidden")).Trim();
        await git.Must(repository, "--git-dir=.", "update-ref", "refs/looking/hidden", hidden);

        using HttpRequestMessage request = Want(url, hidden);
        (HttpStatusCode status, string body, _) = await dev.Admin.Browser.Send(request);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("not our ref", body);
    }

    private static async Task AClientThatGivesUpStopsGit(DevPortal dev, string url)
    {
        using GitClient git = await GitClient.Start(dev.Portal.Config.Port);
        string head = (await git.Must(git.Folder, "ls-remote", url, "refs/heads/0.1")).Split('\t')[0];
        for (int attempt = 0; attempt < 3; attempt++)
        {
            using Browser client = dev.Portal.Browser();
            using HttpRequestMessage request = Want(url, head);
            using HttpResponseMessage response = await client.Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            await using Stream pack = await response.Content.ReadAsStreamAsync();
            await pack.ReadExactlyAsync(new byte[1024]);
        }

        // Each had a repository of its own to be served from, and a git that wrote into it.
        Stopwatch waited = Stopwatch.StartNew();
        while (Served(dev).Count > 0 || Running(dev).Count > 0)
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(30), $"Still there: {string.Join(' ', Served(dev).Concat(Running(dev)))}");
            await Task.Delay(100);
        }

        await git.Must(git.Folder, "ls-remote", url);
    }

    private static IReadOnlyList<string> Served(DevPortal dev)
        => [.. Directory.GetDirectories(dev.Portal.Config.DataFolder, "served", SearchOption.AllDirectories).SelectMany(Directory.GetDirectories)];

    private static IReadOnlyList<string> Running(DevPortal dev)
        => [.. Directory.GetDirectories("/proc").Select(folder =>
        {
            try
            {
                return File.ReadAllText(Path.Combine(folder, "cmdline")).Replace('\0', ' ');
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return string.Empty;
            }
        }).Where(command => command.Contains("upload-pack", StringComparison.Ordinal) && command.Contains(dev.Portal.Config.DataFolder, StringComparison.Ordinal))];
}
