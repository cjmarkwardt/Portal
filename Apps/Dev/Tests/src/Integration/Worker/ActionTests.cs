namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class ActionTests
{
    private static int landed;

    private readonly string report = """
        string output = Environment.GetEnvironmentVariable("DEV_OUTPUT")!;
        Console.WriteLine($"version={Environment.GetEnvironmentVariable("DEV_VERSION")} others={Environment.GetEnvironmentVariable("DEV_PRODUCT")}{Environment.GetEnvironmentVariable("DEV_LINE")}{Environment.GetEnvironmentVariable("DEV_USES")}; secret={Environment.GetEnvironmentVariable("TOKEN")} rebuild={Environment.GetEnvironmentVariable("DEV_REBUILD")}");
        File.WriteAllText(Path.Combine(output, "made.txt"), Path.GetFileName(Environment.CurrentDirectory) + " " + Environment.GetEnvironmentVariable("DEV_VERSION"));
        """;

    [Fact]
    public async Task ACustomActionStreamsItsOutputAndHandsBackFiles()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await Land(worker, "scripts/report.cs", report);
        string output = worker.Folder("out");

        await worker.Send(new RunScript { JobId = "run1", Suite = worker.Suite, Product = worker.App, Tree = worker.Line(), Script = "scripts/report.cs", Version = "1.0.0", OutputFolder = output, Secrets = new Dictionary<string, string> { ["TOKEN"] = "hunter2hunter2" } });
        WorkerEvent end = await worker.End("run1");

        string printed = string.Concat(worker.Events.Where(item => item.JobId == "run1" && item.Kind == WorkerEventKind.Output).Select(item => item.Text));
        Assert.True(end.Success, end.Text + printed);
        Assert.Contains("version=1.0.0 others=;", printed);
        Assert.DoesNotContain("hunter2", printed);
        Assert.Equal("made.txt", Assert.Single(end.Files).Name);
        Assert.Equal("app 1.0.0", await File.ReadAllTextAsync(Path.Combine(output, "made.txt")));
        Assert.Null((await worker.Send(new ReadActions { Suite = worker.Suite, Tree = worker.Line() })).Problem);
    }

    [Fact]
    public async Task AFixedReleaseIsCheckedBeforeTheLineMovesPublishesAndCanBeRebuilt()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await Land(worker, "check.cs", "if (!File.Exists(\"ok\")) { Console.WriteLine(\"ok is missing\"); Environment.Exit(1); }");
        await Land(worker, "publish.cs", report);
        await Land(worker, "actions.json", """{"check":{"script":"check.cs"},"publish":{"script":"publish.cs"}}""");
        ActionsFile defined = await worker.Send(new ReadActions { Suite = worker.Suite, Tree = worker.Line() });
        Assert.Equal(("check.cs", "publish.cs"), (defined.Check, defined.Publish));
        BuildRelease build = new()
        {
            JobId = "build1",
            Suite = worker.Suite,
            ProductId = "p1",
            ProductName = "app",
            LineId = "l1",
            Version = "2.0.0",
            OutputFolder = worker.Folder("release"),
            Secrets = new Dictionary<string, string> { ["TOKEN"] = "hunter2hunter2" }
        };

        await worker.Send(build);
        WorkerEvent failed = await worker.End("build1");

        Assert.Equal((false, true), (failed.Success, failed.IsFixable));
        Assert.Contains("ok is missing", failed.Text, StringComparison.Ordinal);

        // What a runner's AI altered is applied as work of its own, then checked.
        string head = (await worker.Send(new GetHead { Suite = worker.Suite, ProductId = "p1", LineId = "l1" })).Text;
        CheckpointResult fix = await Apply(worker, "fix-r1", "ok", "yes");
        await worker.Send(build with { JobId = "build2", Fixed = fix.Commit, FixChangeId = "fix-r1", Head = head, Said = "Added the missing file." });
        WorkerEvent end = await worker.End("build2");

        Assert.True(end.Success, end.Text + string.Concat(worker.Events.Select(item => item.Text)));
        Assert.Contains(worker.Events, item => item is { Kind: WorkerEventKind.Fixed, Text: "Added the missing file." });
        Assert.Equal((await worker.Send(new GetHead { Suite = worker.Suite, ProductId = "p1", LineId = "l1" })).Text, end.Commit);
        Assert.Equal("yes", await worker.Text(worker.Line(), "ok"));
        WorkerFile file = Assert.Single(end.Files);
        Assert.Equal(64, file.Sha256.Length);

        await worker.Send(build with { JobId = "build3", Commit = end.Commit, OutputFolder = worker.Folder("again") });
        WorkerEvent again = await worker.End("build3");

        Assert.True(again.Success, again.Text);
        string printed = string.Concat(worker.Events.Where(item => item.JobId == "build3" && item.Kind == WorkerEventKind.Output).Select(item => item.Text));
        Assert.Contains("rebuild=1", printed);
        Assert.DoesNotContain("Checking", printed);
    }

    [Fact]
    public async Task AFailingCheckLeavesTheLineAlsoWithAFixThatDoesNotHelp()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await Land(worker, "check.cs", "Environment.Exit(1);");
        await Land(worker, "actions.json", """{"check":{"script":"check.cs"}}""");
        string head = (await worker.Send(new GetHead { Suite = worker.Suite, ProductId = "p1", LineId = "l1" })).Text;
        BuildRelease build = new() { JobId = "build1", Suite = worker.Suite, ProductId = "p1", ProductName = "app", LineId = "l1", Version = "1000.0.0", OutputFolder = worker.Folder("release") };

        await worker.Send(build);
        WorkerEvent end = await worker.End("build1");
        CheckpointResult fix = await Apply(worker, "fix-r2", "ok", "yes");
        await worker.Send(build with { JobId = "build2", Fixed = fix.Commit, FixChangeId = "fix-r2", Head = head });
        WorkerEvent fixedEnd = await worker.End("build2");

        Assert.Equal((false, false), (end.Success, fixedEnd.Success));
        Assert.Equal(head, (await worker.Send(new GetHead { Suite = worker.Suite, ProductId = "p1", LineId = "l1" })).Text);
    }

    private static async Task<CheckpointResult> Apply(WorkerFixture worker, string change, string path, string content)
        => await worker.Send(new ApplyWork
        {
            Suite = worker.Suite,
            ChangeId = change,
            Product = worker.App,
            Folder = await Place(worker, change, path, content),
            Changed = [new SourceFile { Product = "app", Path = path, Sha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content))), Size = Encoding.UTF8.GetByteCount(content) }],
            Title = path
        });

    private static async Task Land(WorkerFixture worker, string path, string content)
    {
        string change = $"land{Interlocked.Increment(ref landed)}";
        CheckpointResult applied = await Apply(worker, change, path, content);
        Assert.True(applied.HasChanges);
        Assert.Null((await worker.Merge(change)).Problem);
    }

    private static async Task<string> Place(WorkerFixture worker, string change, string path, string content)
    {
        string folder = worker.Folder($"{change}-work");
        string file = Path.Combine(folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, content);
        return folder;
    }
}
