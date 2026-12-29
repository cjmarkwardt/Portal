namespace Markwardt.Portal.Dev.Tests;

/// <summary>
/// Local actions: what a script is told, and where what it hands back goes.
/// </summary>
public sealed class ActionRunnerTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("actions-").FullName;

    private readonly Mock<IDevClient> client = new();

    private readonly List<object> sent = [];

    public ActionRunnerTests()
    {
        client.Setup(item => item.Send(It.IsAny<IRequest<Done>>(), It.IsAny<CancellationToken>()))
            .Callback((IRequest<Done> request, CancellationToken _) => sent.Add(request))
            .ReturnsAsync(new Done());
    }

    public void Dispose()
        => Directory.Delete(folder, true);

    [Fact]
    public async Task Runs_the_script_with_the_agreed_variables_and_keeps_its_files_in_downloads()
    {
        string copy = Path.Combine(folder, "copy");
        Directory.CreateDirectory(Path.Combine(copy, "App"));
        Directory.CreateDirectory(Path.Combine(copy, "My Library"));
        await File.WriteAllTextAsync(Path.Combine(copy, "App", "hello.cs"), """
            Console.WriteLine($"{Path.GetFileName(Environment.CurrentDirectory)} {Directory.Exists("../My Library")} [{Environment.GetEnvironmentVariable("DEV_VERSION")}{Environment.GetEnvironmentVariable("DEV_REBUILD")}] [{Environment.GetEnvironmentVariable("DEV_PRODUCT")}{Environment.GetEnvironmentVariable("DEV_USES")}]");
            File.WriteAllText(Path.Combine(Environment.GetEnvironmentVariable("DEV_OUTPUT")!, "out.txt"), "made");
            """);
        Mock<IDotnet> dotnet = new();
        dotnet.Setup(item => item.Sdk(It.IsAny<CancellationToken>())).ReturnsAsync("dotnet");
        RunnerPaths paths = new(Path.Combine(folder, "home")) { Downloads = Path.Combine(folder, "downloads") };
        Mock<ICopy> held = new();
        held.Setup(item => item.Folder).Returns(copy);
        SourceManifest manifest = new() { Files = [] };
        client.Setup(item => item.Send(It.IsAny<IRequest<SourceManifest>>(), It.IsAny<CancellationToken>())).ReturnsAsync(manifest);
        Mock<ICopyStore> copies = new();
        copies.Setup(item => item.Prepare(client.Object, It.IsAny<RunnerJob>(), manifest, It.IsAny<IJobReporter?>(), It.IsAny<CancellationToken>())).ReturnsAsync(held.Object);
        Mock<IDesktop> desktop = new();
        desktop.Setup(item => item.Variables(It.IsAny<CancellationToken>())).ReturnsAsync(new Dictionary<string, string>());
        ActionRunner runner = new(paths, dotnet.Object, copies.Object, desktop.Object, Mock.Of<INetwork>());

        await runner.Run(client.Object, new RunnerJob { Id = "run", Kind = RunnerJobKind.Action, SuiteId = "suite", ProductId = "product", ProductFolder = "App", CopyKey = "key", Folders = ["App", "My Library"], Script = "hello.cs" });

        FinishJob finished = Assert.Single(sent.OfType<FinishJob>());
        Assert.True(finished.Success, finished.Error);
        Assert.Equal(["out.txt"], finished.OutputFiles);
        Assert.Equal("made", await File.ReadAllTextAsync(Path.Combine(paths.Downloads, "out.txt")));
        Assert.Contains("App True [] []", string.Concat(sent.OfType<ReportJob>().Select(report => report.Output)));
    }

    [Fact]
    public async Task SaysEachStepAndTurnsIpv6OffWhereItIsBroken()
    {
        (ActionRunner runner, RunnerJob job, _) = await Script("""
            Console.WriteLine($"ipv6={Environment.GetEnvironmentVariable("DOTNET_SYSTEM_NET_DISABLEIPV6")}");
            """, isBroken: true);

        await runner.Run(client.Object, job);

        Assert.True(Assert.Single(sent.OfType<FinishJob>()).Success);
        string output = string.Concat(sent.OfType<ReportJob>().Select(report => report.Output));
        Assert.Contains("IPv6 cannot reach NuGet", output);
        Assert.Contains("ipv6=1", output);
    }

    [Fact]
    public async Task FailsAScriptThatDoesNotBuildNamingTheStep()
    {
        (ActionRunner runner, RunnerJob job, _) = await Script("this is not C#");

        await runner.Run(client.Object, job);

        FinishJob finished = Assert.Single(sent.OfType<FinishJob>());
        Assert.False(finished.Success);
        Assert.StartsWith("Building failed", finished.Error);
    }

    [Fact]
    public async Task StopsRestoringAndBuildingThatTakeTooLong()
    {
        (ActionRunner runner, RunnerJob job, _) = await Script("Console.WriteLine();", limit: TimeSpan.FromMilliseconds(100));

        await runner.Run(client.Object, job);

        Assert.Contains("restoring and building may take", Assert.Single(sent.OfType<FinishJob>()).Error);
    }

    [Fact]
    public async Task EndsARunDevNoLongerTakesReportsFor()
    {
        (ActionRunner runner, RunnerJob job, string copy) = await Script("""
            await Task.Delay(TimeSpan.FromMinutes(5));
            File.WriteAllText("done", "");
            """);
        client.Setup(item => item.Send(It.IsAny<IRequest<Done>>(), It.IsAny<CancellationToken>()))
            .Returns((IRequest<Done> _, CancellationToken _) => throw new HttpRequestException("refused", null, HttpStatusCode.Unauthorized));

        await runner.Run(client.Object, job).WaitAsync(TimeSpan.FromMinutes(1));

        Assert.False(File.Exists(Path.Combine(copy, "App", "done")));
    }

    private async Task<(ActionRunner Runner, RunnerJob Job, string Copy)> Script(string code, bool isBroken = false, TimeSpan? limit = null)
    {
        string copy = Path.Combine(folder, "copy");
        Directory.CreateDirectory(Path.Combine(copy, "App"));
        await File.WriteAllTextAsync(Path.Combine(copy, "App", "run.cs"), code);
        Mock<IDotnet> dotnet = new();
        dotnet.Setup(item => item.Sdk(It.IsAny<CancellationToken>())).ReturnsAsync("dotnet");
        Mock<ICopy> held = new();
        held.Setup(item => item.Folder).Returns(copy);
        client.Setup(item => item.Send(It.IsAny<IRequest<SourceManifest>>(), It.IsAny<CancellationToken>())).ReturnsAsync(new SourceManifest { Files = [] });
        Mock<ICopyStore> copies = new();
        copies.Setup(item => item.Prepare(client.Object, It.IsAny<RunnerJob>(), It.IsAny<SourceManifest>(), It.IsAny<IJobReporter?>(), It.IsAny<CancellationToken>())).ReturnsAsync(held.Object);
        Mock<IDesktop> desktop = new();
        desktop.Setup(item => item.Variables(It.IsAny<CancellationToken>())).ReturnsAsync(new Dictionary<string, string>());
        Mock<INetwork> network = new();
        network.Setup(item => item.IsIpv6Broken(It.IsAny<CancellationToken>())).ReturnsAsync(isBroken);
        ActionRunner runner = new(new RunnerPaths(Path.Combine(folder, "home")), dotnet.Object, copies.Object, desktop.Object, network.Object, limit);
        return (runner, new() { Id = "run", Kind = RunnerJobKind.Action, SuiteId = "suite", ProductId = "product", ProductFolder = "App", CopyKey = "key", Folders = ["App"], Script = "run.cs" }, copy);
    }
}
