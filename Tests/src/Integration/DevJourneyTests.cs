namespace Markwardt.Portal.Tests.Integration;

/// <summary>
/// The core journeys of the Dev module, through a real portal, with the runner its module offers. Running an action on
/// the user's own computer, both between queued prompts and after registering a runner, is in the module's own tests,
/// which can reach a runner without taking the ports of this computer's.
/// </summary>
public sealed class DevJourneyTests
{
    [Fact]
    public async Task ASuiteOfALibraryAndAnAppIsSetUpAndBackedUp()
    {
        await using DevPortal dev = await DevPortal.Start();
        await dev.GiveBackups(dev.Folder("backup"));
        // The worker has just been started and may not be listening yet.
        await dev.Admin.Until(async () => (await dev.Admin.Call(new GetHostProblem())).Status == HttpStatusCode.OK, () => "the worker");
        Assert.Empty((await dev.Admin.Send(new GetHostProblem())).Text);
        Workspace work = await Workspace.Create(dev);

        ProductView app = await dev.Admin.Send(new GetProduct { ProductId = work.App });
        Assert.Equal(ProductKind.Rolling, app.Kind);
        Assert.Equal("0.1", Assert.Single((await dev.Admin.Send(new GetProduct { ProductId = work.Library })).Lines).Name);
        Assert.True(Directory.Exists(Path.Combine(dev.Portal.Config.DataFolder, "spaces", "dev", "repositories", work.Suite)));

        string change = await dev.Admin.Report(work.Library, work.LibraryLine, "Add a note");
        await dev.Admin.Work(change, "write note.txt kept");
        await dev.Admin.Merge(change);
        await dev.Admin.Send(new BackupNow { SuiteId = work.Suite });
        // Everything a test has is on one drive, which the suite is warned about.
        Assert.Contains("same drive", (await dev.Admin.Send(new GetSuite { SuiteId = work.Suite })).BackupWarning);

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
    public async Task SomeoneRegistersReportsAProblemAndTheFixIsMergedAndReplicated()
    {
        await using DevPortal dev = await DevPortal.Start();
        Workspace work = await Workspace.Create(dev);

        await dev.Portal.SetUpMail();
        Browser stranger = dev.Keep(dev.Portal.Browser());
        await stranger.Do($"{dev.Portal.Url}/_portal/signup", new SignUpRequest { Name = "Kim", Email = "kim@example.test", Password = dev.Portal.Password });
        await stranger.Do($"{dev.Portal.Url}/_portal/signup/code", new CodeRequest { Code = await dev.Portal.Smtp.Code("kim@example.test") });
        DevUser kim = await dev.Enter(dev.Keep(await dev.Portal.SignedIn("kim@example.test")));
        await dev.Admin.Send(new AddMember { SuiteId = work.Suite, UserId = kim.Id, Role = DevRole.Reporter });
        DevUser developer = await work.Member("developer@example.test", DevRole.Developer);

        // The line the fix is replicated to later is there before the fix is.
        string next = (await dev.Admin.Send(new CreateLine { ProductId = work.Library, Major = 0 })).Id;

        string change = (await kim.Send(new SendReport { ProductId = work.Library, Discussion = "The greeting is missing\nIt should say hello." })).Id;
        await developer.Send(new OpenChange { ChangeId = change });
        await developer.Send(new SetLine { ChangeId = change, LineId = work.LibraryLine });
        await developer.Send(new SetMode { ChangeId = change, Mode = ChangeMode.Act });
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
    public async Task TheLibraryAndTheAppAreReleasedAndTheAppIsDownloaded()
    {
        await using DevPortal dev = await DevPortal.Start();
        Workspace work = await Workspace.Create(dev);
        string module = dev.Folder("built.dll");
        await File.WriteAllTextAsync(module, "a built file");

        string library = await dev.Admin.Report(work.Library, work.LibraryLine, "Add the library");
        await dev.Admin.Work(library, "write library.txt shared");
        await dev.Admin.Merge(library);
        await work.Release(work.LibraryLine);

        string app = await dev.Admin.Report(work.App, work.AppLine, "Build the module");
        await dev.Admin.Work(app, $"write Build.cs File.Copy(@\"{module}\", Path.Combine(Environment.GetEnvironmentVariable(\"DEV_OUTPUT\")!, \"app.dll\"));\nwrite actions.json {{\"build\":\"Build.cs\"}}");
        await dev.Admin.Merge(app);
        ReleaseView release = await work.Release(work.AppLine);
        ReleaseFile file = Assert.Single(release.Files);
        Assert.Equal("app.dll", file.Name);
        (HttpStatusCode downloaded, string content, _) = await dev.Admin.Browser.Get(file.Url);
        Assert.Equal((HttpStatusCode.OK, "a built file"), (downloaded, content));
        Assert.Matches(@"^\d{4}\.\d{1,2}\.1$", release.Summary.Version);
        Assert.Equal(ChangeState.Released, (await dev.Admin.Change(app)).Summary.State);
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

        // By default a reporter has a change's discussion, and neither the AI's work nor the files.
        ChangeView seen = await reporter.Change(change);
        Assert.Equal("Keep this private", seen.Report);
        Assert.Empty(seen.Thread);
        Assert.Empty(seen.Prepared);
        Assert.Empty(seen.Queued);
        Assert.NotEqual(HttpStatusCode.OK, (await reporter.Call(new GetChangedFiles { ChangeId = change })).Status);
        Assert.NotEqual(HttpStatusCode.OK, (await reporter.Call(new ReadFile { Target = new() { ProductId = work.App, ChangeId = change }, Path = "secret.txt" })).Status);
        Assert.NotEmpty((await developer.Change(change)).Thread);

        // A product cannot give its source to more than what it uses does, though what it uses can give its to more.
        SetProductAccess share = new() { ProductId = work.App, Visibility = Visibility.Private, Source = Source.Members };
        Assert.NotEqual(HttpStatusCode.OK, (await dev.Admin.Call(share)).Status);
        await dev.Admin.Send(share with { ProductId = work.Library });

        FileTarget app = new() { ProductId = work.App, LineId = work.AppLine };
        foreach (DevUser without in (DevUser[])[outsider, reporter])
        {
            Assert.NotEqual(HttpStatusCode.OK, (await without.Call(new ListFiles { Target = app, Path = string.Empty })).Status);
            Assert.NotEqual(HttpStatusCode.OK, (await without.Call(new ReadFile { Target = app, Path = "secret.txt" })).Status);
            Assert.NotEqual(HttpStatusCode.OK, (await without.Browser.Get($"{dev.Url}/{DevRoutes.Zip}?product={work.App}&line={work.AppLine}")).Status);
        }

        Assert.Equal(HttpStatusCode.OK, (await developer.Call(new ListFiles { Target = app, Path = string.Empty })).Status);
        Assert.Equal(HttpStatusCode.OK, (await reporter.Call(new ListFiles { Target = new() { ProductId = work.Library, LineId = work.LibraryLine }, Path = string.Empty })).Status);

        string report = (await reporter.Send(new SendReport { ProductId = work.Library, Discussion = "Something is wrong" })).Id;
        (HttpStatusCode status, string body) = await reporter.Call(new SendPrompt { ChangeId = report, Text = "write x.txt x" });
        Assert.Equal(HttpStatusCode.Forbidden, status);
        Assert.Contains("error", body);
        Assert.Equal(ChangeState.Report, (await reporter.Change(report)).Summary.State);
    }

    [Fact]
    public async Task AQueuedPromptWaitsAndTheCheckpointIsUsableInBetween()
    {
        await using DevPortal dev = await DevPortal.Start();
        Workspace work = await Workspace.Create(dev);
        string change = await dev.Admin.Report(work.Library, work.LibraryLine, "Two steps");
        DevUser developer = await work.Member("developer@example.test", DevRole.Developer);

        await developer.Send(new SendPrompt
        {
            ChangeId = change,
            Text = "write Show.cs Console.WriteLine(\"shown\");\nwrite first.txt 1\nwrite actions.json {\"actions\":{\"Show\":\"Show.cs\"}}\nsleep 4",
        });
        await developer.Send(new SendPrompt { ChangeId = change, Text = "sleep 8\nwrite second.txt 2", Queue = true });

        // The checkpoint after the first prompt has its actions and files while the second is worked on.
        await developer.Until(async () => (await developer.Change(change)).CheckpointTime is not null, () => "the first checkpoint");
        ActionList listed = await developer.Send(new GetActions { ProductId = work.Library, ChangeId = change });
        ChangedFiles early = await developer.Send(new GetChangedFiles { ChangeId = change });
        Assert.Equal("Show", Assert.Single(listed.Actions).Name);
        Assert.DoesNotContain(early.Files, file => file.Path == "second.txt");

        await developer.Reach(change, ChangeState.Ready);
        Assert.Empty((await developer.Change(change)).Queued);
        Assert.Contains((await developer.Send(new GetChangedFiles { ChangeId = change })).Files, file => file.Path == "second.txt");
    }

    [Fact]
    public async Task ARestartOfThePortalLeavesTheAiAtWork()
    {
        await using DevPortal dev = await DevPortal.Start();
        Workspace work = await Workspace.Create(dev);
        string change = await dev.Admin.Report(work.Library, work.LibraryLine, "Long work");
        await dev.Admin.Send(new SendPrompt { ChangeId = change, Text = "write before.txt 1\nsleep 8\nwrite after.txt 2" });
        await dev.Admin.Reach(change, ChangeState.Working);

        await dev.Portal.Restart();

        DevUser admin = await dev.Enter(dev.Admin.Browser);
        await admin.Reach(change, ChangeState.Ready);
        List<string> files = [.. (await admin.Send(new GetChangedFiles { ChangeId = change })).Files.Select(file => file.Path)];
        Assert.Contains("before.txt", files);
        Assert.Contains("after.txt", files);
    }

    [Fact]
    public async Task ALevelFallsBackToItsSecondEngineAtTheFirstsLimit()
    {
        await using DevPortal dev = await DevPortal.Start();
        Workspace work = await Workspace.Create(dev);
        string runner = Assert.Single((await dev.Admin.Send(new GetRunners())).Runners).Id;
        async Task<string> Engine(string name, long limit)
            => (await dev.Admin.Send(new SaveEngine { RunnerId = runner, Engine = new() { Id = string.Empty, Name = name, Provider = ProviderKind.Claude, ApiKey = "key", LimitTokens = limit } })).Id;
        string first = await Engine("First", 100);
        string second = await Engine("Second", 1000);
        string level = Guid.NewGuid().ToString("n");
        AgentInfo backed = new() { Id = string.Empty, Name = "Backed", DefaultLevelId = level, Levels = [new() { Id = level, Name = "Standard", Groups = [[new AgentTarget { EngineId = first }], [new AgentTarget { EngineId = second }]] }] };
        string agent = (await dev.Admin.Send(new SaveAgent { Agent = backed })).Id;
        await dev.Admin.Send(new AddSuiteAgent { SuiteId = work.Suite, AgentId = agent, IsShared = true });
        async Task<double> Used(string engine)
            => (await dev.Admin.Send(new GetRunners())).Runners.Single().Engines.Single(item => item.Engine.Id == engine).Engine.Usage.Single().Percent;

        string change = await dev.Admin.Report(work.Library, work.LibraryLine, "Two steps");
        await dev.Admin.Send(new SetAgent { ChangeId = change, Pick = new() { AgentId = agent, LevelId = level } });
        await dev.Admin.Work(change, "write one.txt 1\ntokens 100");
        Assert.Equal((100, 0), (await Used(first), await Used(second)));
        await dev.Admin.Work(change, "write two.txt 2");

        // The stand-in reports its tokens again when it is told of the earlier turn, now to the second engine.
        await dev.Admin.Work(change, "tokens 500\nwrite three.txt 3");
        Assert.Equal(100, await Used(first));
        Assert.True(await Used(second) >= 50);
        List<string> files = [.. (await dev.Admin.Send(new GetChangedFiles { ChangeId = change })).Files.Select(file => file.Path)];
        Assert.Equal(["one.txt", "three.txt", "two.txt"], files.Order(StringComparer.Ordinal));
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
}

/// <summary>What the journeys do often.</summary>
internal static class DevJourneyExtensions
{
    extension(DevUser user)
    {
        public async Task<string> Report(string product, string line, string text)
            => (await user.Send(new AddChange { ProductId = product, LineId = line, Discussion = text, Prompt = text, Mode = ChangeMode.Act })).Id;
    }
}
