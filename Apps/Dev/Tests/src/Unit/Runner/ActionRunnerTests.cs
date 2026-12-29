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
        ActionRunner runner = new(paths, dotnet.Object);

        await runner.Run(client.Object, new RunnerJob { Id = "run", Kind = RunnerJobKind.Action, SuiteId = "suite", ProductId = "product", ProductFolder = "App", CopyKey = "key", Folders = ["App", "My Library"], Script = "hello.cs" }, held.Object);

        FinishJob finished = Assert.Single(sent.OfType<FinishJob>());
        Assert.True(finished.Success, finished.Error);
        Assert.Equal(["out.txt"], finished.OutputFiles);
        Assert.Equal("made", await File.ReadAllTextAsync(Path.Combine(paths.Downloads, "out.txt")));
        Assert.Contains("App True [] []", string.Concat(sent.OfType<ReportJob>().Select(report => report.Output)));
    }
}
