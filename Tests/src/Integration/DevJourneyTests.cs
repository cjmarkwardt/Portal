namespace Markwardt.Portal.Tests.Integration;

/// <summary>
/// The core journeys of the Dev module, through a real portal, with the runner its module offers. Running an action on
/// the user's own computer, the other half of one of them, is in the module's own tests.
/// </summary>
public sealed class DevJourneyTests
{
    [Fact]
    public async Task ASuiteOfALibraryAndAnAppIsSetUpAndBackedUp()
    {
        await using DevPortal dev = await DevPortal.Start();
        // The worker has just been started and may not be listening yet.
        await dev.Admin.Until(async () => (await dev.Admin.Call(new GetIsolation())).Status == HttpStatusCode.OK, () => "the worker");
        Assert.True((await dev.Admin.Send(new GetIsolation())).IsSupported);
        Workspace work = await Workspace.Create(dev);

        ProductView app = await dev.Admin.Send(new GetProduct { ProductId = work.App });
        Assert.Equal(ProductKind.Rolling, app.Kind);
        Assert.Equal("0.1", Assert.Single((await dev.Admin.Send(new GetProduct { ProductId = work.Library })).Lines).Name);
        Assert.True(Directory.Exists(dev.Folder("suite")));

        string change = await dev.Admin.Report(work.Library, work.LibraryLine, "Add a note");
        await dev.Admin.Work(change, "write note.txt kept");
        await dev.Admin.Merge(change);
        await dev.Admin.Send(new BackupNow { SuiteId = work.Suite });
        Assert.Null((await dev.Admin.Send(new GetSuite { SuiteId = work.Suite })).BackupWarning);

        // The backup's repositories are read by git alone, without Dev.
        List<string> repositories = [.. Directory.EnumerateFiles(dev.Folder("backup"), "HEAD", SearchOption.AllDirectories)
            .Select(head => Path.GetDirectoryName(head)!)
            .Where(path => Directory.Exists(Path.Combine(path, "objects")))];
        Assert.NotEmpty(repositories);
        List<string> contents = [];
        foreach (string repository in repositories)
        {
            contents.Add(await Git(repository, "log", "--all", "-p"));
        }

        Assert.Contains(contents, content => content.Contains("+kept", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SomeoneSignsUpReportsAProblemAndTheFixIsMergedAndReplicated()
    {
        await using DevPortal dev = await DevPortal.Start();
        Workspace work = await Workspace.Create(dev);

        await dev.Portal.SetUpMail();
        await dev.Admin.Browser.Do($"{dev.Portal.Url}/api/admin/signup", new SignUpView { IsOpen = true, NeedsApproval = true });
        Browser stranger = dev.Keep(dev.Portal.Browser());
        await stranger.Do($"{dev.Portal.Url}/api/signup", new SignUpRequest { Name = "Kim", Email = "kim@example.test" });
        string mail = await dev.Portal.Smtp.Receive("kim@example.test", "/password?token=");
        string token = Regex.Match(mail, "/password\\?token=([A-Za-z0-9_-]+)").Groups[1].Value;
        await stranger.Do($"{dev.Portal.Url}/api/password", new NewPasswordRequest { Token = token, Password = dev.Portal.Password, Again = dev.Portal.Password });
        UserRow row = (await dev.Admin.Browser.Read<UsersView>($"{dev.Portal.Url}/api/admin/users")).Users.Single(user => user.Email == "kim@example.test");
        await dev.Admin.Browser.Do($"{dev.Portal.Url}/api/admin/users/{row.Id}/approve");
        DevUser kim = await dev.Enter(dev.Keep(await dev.Portal.SignedIn("kim@example.test")));
        await dev.Admin.Send(new AddMember { SuiteId = work.Suite, UserId = kim.Id, Role = DevRole.Reporter });
        DevUser developer = await work.Member("developer@example.test", DevRole.Developer);

        // The line the fix is replicated to later is there before the fix is.
        string next = (await dev.Admin.Send(new CreateLine { ProductId = work.Library, Major = 0 })).Id;

        string change = await kim.Report(work.Library, work.LibraryLine, "The greeting is missing\nIt should say hello.");
        await developer.Work(change, "write greeting.txt hello\nsay Added the greeting.");
        await developer.Merge(change);
        Assert.Contains("greeting.txt", await work.Files(developer, work.Library, work.LibraryLine));
        Assert.DoesNotContain("greeting.txt", await work.Files(developer, work.Library, next));
        Assert.Equal(ChangeState.Merged, (await kim.Change(change)).Summary.State);

        string copy = (await developer.Send(new Replicate { ChangeId = change, LineId = next })).Id;
        Assert.Equal(next, (await developer.Change(copy)).Summary.LineId);
        await developer.Work(copy, "write greeting.txt hello");
        await developer.Merge(copy);
        Assert.Contains("greeting.txt", await work.Files(developer, work.Library, next));
    }

    [Fact]
    public async Task TwoChangesThatConflictAreBothMerged()
    {
        await using DevPortal dev = await DevPortal.Start();
        Workspace work = await Workspace.Create(dev);

        string one = await dev.Admin.Report(work.Library, work.LibraryLine, "First note");
        string two = await dev.Admin.Report(work.Library, work.LibraryLine, "Second note");
        await dev.Admin.Work(one, "write notes.txt first\\n");
        await dev.Admin.Work(two, "write notes.txt second\\n");
        await dev.Admin.Merge(one);
        await dev.Admin.Merge(two);

        string notes = (await dev.Admin.Send(new ReadFile { Target = new() { ProductId = work.Library, LineId = work.LibraryLine }, Path = "notes.txt" })).Text!;
        Assert.Contains("first", notes);
        Assert.Contains("second", notes);
        Assert.DoesNotContain("<<<<<<<", notes);
    }

    [Fact]
    public async Task TheLibraryAndTheAppAreReleasedAndThePortalInstallsTheApp()
    {
        await using DevPortal dev = await DevPortal.Start();
        Workspace work = await Workspace.Create(dev);
        string module = dev.Folder("built.dll");
        await File.WriteAllBytesAsync(module, await Published.Fixture());

        string library = await dev.Admin.Report(work.Library, work.LibraryLine, "Add the library");
        await dev.Admin.Work(library, "write library.txt shared");
        await dev.Admin.Merge(library);
        await work.Release(work.LibraryLine);

        string app = await dev.Admin.Report(work.App, work.AppLine, "Build the module");
        await dev.Admin.Work(app, $"write Publish.cs File.Copy(@\"{module}\", Path.Combine(Environment.GetEnvironmentVariable(\"DEV_OUTPUT\")!, \"app.dll\"));\nwrite actions.json {{\"publish\":{{\"script\":\"Publish.cs\"}}}}");
        await dev.Admin.Merge(app);
        ReleaseView release = await work.Release(work.AppLine);
        Assert.Equal("app.dll", Assert.Single(release.Files).Name);
        Assert.Matches(@"^\d{4}\.\d{1,2}\.1$", release.Summary.Version);
        Assert.Equal(ChangeState.Released, (await dev.Admin.Change(app)).Summary.State);

        ProductView product = await dev.Admin.Send(new GetProduct { ProductId = work.App });
        string token = (await dev.Admin.Send(new CreateToken { ProductId = work.App, Name = "Portal" })).Text;
        IAppManager apps = dev.Portal.Services.GetRequiredService<IAppManager>();
        await Assert.ThrowsAsync<PortalException>(() => apps.Add(product.ApiUrl, "made"));
        await apps.Add(product.ApiUrl, "made", token);

        using Browser visitor = dev.Portal.Browser();
        await visitor.Do($"{dev.Portal.Url}/api/session", new SignInRequest { Email = "admin@example.test", Password = dev.Portal.Password });
        (HttpStatusCode status, _, Uri address) = await visitor.Get(dev.Portal.AppUrl("made") + "/");
        Assert.Equal((HttpStatusCode.OK, "made.portal.test"), (status, address.Host));
    }

    [Fact]
    public async Task AccessToAProductAndToAiWorkIsKeptFromThoseWithoutIt()
    {
        await using DevPortal dev = await DevPortal.Start();
        Workspace work = await Workspace.Create(dev);
        string change = await dev.Admin.Report(work.App, work.AppLine, "Keep this private");
        await dev.Admin.Work(change, "write secret.txt hidden");
        await dev.Admin.Merge(change);

        DevUser outsider = await dev.Account("outsider@example.test");
        DevUser reporter = await work.Member("reporter@example.test", DevRole.Reporter);
        DevUser developer = await work.Member("developer@example.test", DevRole.Developer);

        // What an app uses cannot be hidden from those who see the app, but the app can be.
        SetProductAccess hide = new() { ProductId = work.App, SourceRole = DevRole.Manager };
        Assert.NotEqual(HttpStatusCode.OK, (await dev.Admin.Call(hide with { ProductId = work.Library })).Status);
        await dev.Admin.Send(hide);

        FileTarget app = new() { ProductId = work.App, LineId = work.AppLine };
        foreach (DevUser without in (DevUser[])[outsider, developer])
        {
            Assert.NotEqual(HttpStatusCode.OK, (await without.Call(new ListFiles { Target = app, Path = string.Empty })).Status);
            Assert.NotEqual(HttpStatusCode.OK, (await without.Call(new ReadFile { Target = app, Path = "secret.txt" })).Status);
            Assert.NotEqual(HttpStatusCode.OK, (await without.Browser.Get($"{dev.Url}/{DevRoutes.Zip}?product={work.App}&line={work.AppLine}")).Status);
        }

        Assert.Equal(HttpStatusCode.OK, (await developer.Call(new ListFiles { Target = new() { ProductId = work.Library, LineId = work.LibraryLine }, Path = string.Empty })).Status);

        string report = await reporter.Report(work.Library, work.LibraryLine, "Something is wrong");
        (HttpStatusCode status, string body) = await reporter.Call(new SendPrompt { ChangeId = report, Text = "write x.txt x" });
        Assert.Equal(HttpStatusCode.Forbidden, status);
        Assert.Contains("error", body);
        Assert.Equal(ChangeState.Open, (await reporter.Change(report)).Summary.State);
    }

    [Fact]
    public async Task AQueuedPromptWaitsAndAnActionRunsInBetween()
    {
        await using DevPortal dev = await DevPortal.Start();
        Workspace work = await Workspace.Create(dev);
        string change = await dev.Admin.Report(work.Library, work.LibraryLine, "Two steps");
        DevUser developer = await work.Member("developer@example.test", DevRole.Developer);

        await developer.Send(new SendPrompt
        {
            ChangeId = change,
            Text = "write Show.cs Console.WriteLine(File.Exists(\"second.txt\") ? \"both\" : \"first only\");\nwrite first.txt 1\nwrite actions.json {\"actions\":[{\"name\":\"Show\",\"script\":\"Show.cs\",\"server\":true}]}\nsleep 4",
        });
        await developer.Send(new SendPrompt { ChangeId = change, Text = "sleep 8\nwrite second.txt 2", Queue = true });

        // The checkpoint after the first prompt can be run while the second is worked on.
        await developer.Until(async () => (await developer.Change(change)).CheckpointTime is not null, () => "the first checkpoint");
        RunInfo run = await Run(developer, work.Library, "Show", change);
        Assert.Contains("first only", run.Output);

        await developer.Reach(change, ChangeState.Ready);
        Assert.Empty((await developer.Change(change)).Queued);
        Assert.Contains("both", (await Run(developer, work.Library, "Show", change)).Output);
    }

    [Fact]
    public async Task AnUpdateOfTheModuleLeavesTheAiAtWork()
    {
        await using DevPortal dev = await DevPortal.Start();
        Workspace work = await Workspace.Create(dev);
        string change = await dev.Admin.Report(work.Library, work.LibraryLine, "Long work");
        await dev.Admin.Send(new SendPrompt { ChangeId = change, Text = "write before.txt 1\nsleep 8\nwrite after.txt 2" });
        await dev.Admin.Reach(change, ChangeState.Working);

        await dev.Portal.GitHub.PublishDev("v1.0.1");
        IAppManager apps = dev.Portal.Services.GetRequiredService<IAppManager>();
        await apps.Queue("dev");
        await dev.Portal.Restart();

        DevUser admin = await dev.Enter(dev.Admin.Browser);
        await admin.Reach(change, ChangeState.Ready);
        List<string> files = [.. (await admin.Send(new GetChangedFiles { ChangeId = change })).Files.Select(file => file.Path)];
        Assert.Contains("before.txt", files);
        Assert.Contains("after.txt", files);
    }

    private static async Task<RunInfo> Run(DevUser user, string product, string action, string change)
    {
        string id = (await user.Send(new RunAction { ProductId = product, Name = action, ChangeId = change })).Id;
        RunInfo run = await user.Send(new GetRun { RunId = id });
        await user.Until(async () => (run = await user.Send(new GetRun { RunId = id })).State is RunState.Succeeded or RunState.Failed, () => "the action");
        Assert.True(run.State == RunState.Succeeded, run.Output);
        return run;
    }

    private static async Task<string> Git(string repository, params string[] arguments)
    {
        ProcessStartInfo start = new("git", ["--git-dir", repository, .. arguments]) { RedirectStandardOutput = true };
        using Process process = Process.Start(start)!;
        string output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.Equal(0, process.ExitCode);
        return output;
    }

    /// <summary>A suite with a maintained library and a rolling app that uses it.</summary>
    private sealed record Workspace(DevPortal Dev, string Suite, string Library, string LibraryLine, string App, string AppLine)
    {
        public static async Task<Workspace> Create(DevPortal dev)
        {
            DevUser admin = dev.Admin;
            string suite = (await admin.Send(new CreateSuite { Name = "Suite", Location = dev.Folder("suite"), BackupLocation = dev.Folder("backup") })).Id;
            // The server runs no AI: an agent of an engine on a runner is added to the suite, which makes it the default.
            DevRunner runner = await dev.Runner(admin);
            string engine = (await admin.Send(new SaveEngine { RunnerId = runner.Id, Engine = new() { Id = string.Empty, Name = "Claude", Provider = ProviderKind.Claude, ApiKey = "key" } })).Id;
            string level = Guid.NewGuid().ToString("n");
            AgentInfo coder = new() { Id = string.Empty, Name = "Coder", DefaultLevelId = level, Levels = [new() { Id = level, Name = "Standard", Groups = [[new AgentTarget { EngineId = engine }]] }] };
            string agent = (await admin.Send(new SaveAgent { Agent = coder })).Id;
            await admin.Send(new AddSuiteAgent { SuiteId = suite, AgentId = agent, IsShared = true });
            string library = (await admin.Send(new CreateProduct { SuiteId = suite, Name = "Library", Kind = ProductKind.Maintained })).Id;
            string app = (await admin.Send(new CreateProduct { SuiteId = suite, Name = "App", Kind = ProductKind.Rolling })).Id;
            string libraryLine = (await admin.Send(new GetProduct { ProductId = library })).Lines[0].Id;
            string appLine = (await admin.Send(new GetProduct { ProductId = app })).Lines[0].Id;
            await admin.Send(new SetLineUses { LineId = appLine, UsedLineIds = [libraryLine] });
            return new(dev, suite, library, libraryLine, app, appLine);
        }

        public async Task<DevUser> Member(string email, DevRole role)
        {
            DevUser user = await Dev.Account(email);
            await Dev.Admin.Send(new AddMember { SuiteId = Suite, UserId = user.Id, Role = role });
            return user;
        }

        public async Task<IReadOnlyList<string>> Files(DevUser user, string product, string line)
            => [.. (await user.Send(new ListFiles { Target = new() { ProductId = product, LineId = line }, Path = string.Empty })).Files.Select(file => file.Name)];

        public async Task<ReleaseView> Release(string line)
        {
            DevUser admin = Dev.Admin;
            string id = (await admin.Send(new MakeRelease { LineId = line, Notes = "Notes." })).Id;
            ReleaseView view = await admin.Send(new GetRelease { ReleaseId = id });
            await admin.Until(async () => (view = await admin.Send(new GetRelease { ReleaseId = id })).Summary.State is RunState.Succeeded or RunState.Failed, () => "the release");
            Assert.True(view.Summary.State == RunState.Succeeded, view.Failure + "\n" + view.Output);
            return view;
        }
    }
}

/// <summary>What the journeys do often.</summary>
internal static class DevJourneyExtensions
{
    extension(DevUser user)
    {
        public async Task<string> Report(string product, string line, string text)
            => (await user.Send(new ReportChange { ProductId = product, LineId = line, Discussion = text, Prompt = text })).Id;
    }
}
