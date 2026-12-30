namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class ActionTests
{
    private static int landed;

    private readonly string report = """
        string output = Environment.GetEnvironmentVariable("DEV_OUTPUT")!;
        Console.WriteLine($"version={Environment.GetEnvironmentVariable("DEV_VERSION")} others={Environment.GetEnvironmentVariable("DEV_PRODUCT")}{Environment.GetEnvironmentVariable("DEV_LINE")}{Environment.GetEnvironmentVariable("DEV_USES")}; secret={Environment.GetEnvironmentVariable("TOKEN")}");
        File.WriteAllText(Path.Combine(output, "made.txt"), Path.GetFileName(Environment.CurrentDirectory) + " " + Environment.GetEnvironmentVariable("DEV_VERSION"));
        """;

    [Fact]
    public async Task AScriptStreamsItsOutputMaskingSecretsAndHandsBackFiles()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        RunScript script = worker.Script("run1", "scripts/report.cs", report) with { Version = "1.0.0", Secrets = new Dictionary<string, string> { ["TOKEN"] = "hunter2hunter2" } };

        await worker.Send(script);
        WorkerEvent end = await worker.End("run1");

        string printed = Printed(worker, "run1");
        Assert.True(end.Success, end.Text + printed);
        Assert.Contains("version=1.0.0 others=;", printed);
        Assert.DoesNotContain("hunter2", printed);
        Assert.Equal("made.txt", Assert.Single(end.Files).Name);
        Assert.Equal("app 1.0.0", await File.ReadAllTextAsync(Path.Combine(script.OutputFolder, "made.txt")));
    }

    [Fact]
    public async Task DeployRunsItsScriptInAFolderHoldingOnlyTheReleaseFiles()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        string folder = worker.Folder("deploy");
        Directory.CreateDirectory(Path.Combine(folder, "files"));
        Directory.CreateDirectory(Path.Combine(folder, "script"));
        await File.WriteAllTextAsync(Path.Combine(folder, "files", "app.bin"), "built");
        await File.WriteAllTextAsync(Path.Combine(folder, "script", "Deploy.cs"), """
            Console.WriteLine($"{string.Join(",", Directory.GetFileSystemEntries(".").Select(Path.GetFileName))} {Environment.GetEnvironmentVariable("TOKEN")}");
            """);

        await worker.Send(new RunScript
        {
            JobId = "deploy1",
            Suite = worker.Suite,
            ProductId = "p1",
            Name = "files",
            Folder = folder,
            Uses = ["script"],
            Script = "Deploy.cs",
            IsDeploy = true,
            Secrets = new Dictionary<string, string> { ["TOKEN"] = "hunter2hunter2" },
            OutputFolder = worker.Folder("deploy-out"),
        });
        WorkerEvent end = await worker.End("deploy1");

        string printed = Printed(worker, "deploy1");
        Assert.True(end.Success, end.Text + printed);
        Assert.Contains("app.bin ***", printed);
    }

    [Fact]
    public async Task AFixIsLandedOnlyOnTheLineItWasMadeFromAndSaysSoWhenAskedAgain()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await Land(worker, "actions.json", """{"build":"build.cs","deploy":"deploy.cs","actions":{"Say":"say.cs"}}""");
        ActionsFile defined = await worker.Send(new ReadActions { Suite = worker.Suite, Tree = worker.Line() });
        string head = (await worker.Send(new GetHead { Suite = worker.Suite, ProductId = "p1", LineId = "l1" })).Text;
        CheckpointResult fix = await Apply(worker, "fix-r1", "ok", "yes");
        LandFix land = new() { Suite = worker.Suite, ProductId = "p1", LineId = "l1", Commit = fix.Commit!, Head = head, ChangeId = "fix-r1" };

        ChangeMoved landed = await worker.Send(land);
        ChangeMoved again = await worker.Send(land);
        CheckpointResult late = await Apply(worker, "fix-r2", "other", "yes");
        await Land(worker, "moved.txt", "moved");
        ChangeMoved behind = await worker.Send(land with { Commit = late.Commit!, Head = fix.Commit!, ChangeId = "fix-r2" });

        Assert.Equal((null, "build.cs", "deploy.cs", "say.cs"), (defined.Problem, defined.Build, defined.Deploy, Assert.Single(defined.Actions).Script));
        Assert.Equal((true, true, false), (landed.Moved, again.Moved, behind.Moved));
        Assert.Equal("yes", await worker.Text(worker.Line(), "ok"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Text(worker.Line(), "other"));
    }

    private static string Printed(WorkerFixture worker, string jobId)
        => string.Concat(worker.Events.Where(item => item.JobId == jobId && item.Kind == WorkerEventKind.Output).Select(item => item.Text));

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
