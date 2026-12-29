namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class RepositoryTests
{
    [Fact]
    public async Task WorkIsCheckpointedOnItsChangeAndLeavesTheLineAlone()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();

        WorkerEvent end = await worker.Do("c1", "write readme.txt Hello\\nWorld\nwrite src/a.cs class A;\nstatus halfway\ntokens 12\nsay Added a readme.");

        Assert.Equal(WorkerEventKind.Completed, end.Kind);
        Assert.Equal("Added a readme.", end.Text);
        Assert.True(end.HasChanges);
        Assert.NotNull(end.Commit);
        Assert.Contains(worker.Events, item => item is { Kind: WorkerEventKind.Status, Text: "halfway" });
        Assert.Contains(worker.Events, item => item is { Kind: WorkerEventKind.Usage, Tokens: 12 });
        Assert.Equal("Hello\nWorld", await worker.Text(worker.Change("c1"), "readme.txt"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Text(worker.Line(), "readme.txt"));
        Assert.Equal(["readme.txt", "src"], (await worker.Send(new ListTree { Suite = worker.Suite, Tree = worker.Change("c1") })).Files.Select(file => file.Name).Order());
        Assert.NotEmpty((await worker.Send(new SearchTree { Suite = worker.Suite, Tree = worker.Change("c1"), Query = "World", Contents = true })).Hits);
        ChangedFiles diff = await worker.Send(new DiffChange { Suite = worker.Suite, ProductId = "p1", ChangeId = "c1", LineId = "l1" });
        Assert.Equal(["readme.txt", "src/a.cs"], diff.Files.Select(file => file.Path).Order());
        Assert.Contains("+World", (await worker.Send(new GetPatch { Suite = worker.Suite, ProductId = "p1", ChangeId = "c1" })).Text);
    }

    [Fact]
    public async Task APathOutsideTheTreeIsRefused()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", "run ln -s /etc/hostname leak\nrun ln -s /etc folder");

        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Text(worker.Change("c1"), "../../etc/hostname"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Text(worker.Change("c1"), "folder/hostname"));
    }

    [Fact]
    public async Task ARepositoryInsideTheProductDoesNotStopTheCommit()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();

        WorkerEvent end = await worker.Do("c1", "run git init -q inner && echo x > inner/x && git -C inner add x && git -C inner -c user.name=a -c user.email=a@b commit -qm x\nrun echo y > y");

        Assert.Equal(WorkerEventKind.Completed, end.Kind);
        Assert.True(end.HasChanges);
        Assert.Equal("y\n", await worker.Text(worker.Change("c1"), "y"));
    }

    [Fact]
    public async Task UsedProductsAreThereToRead()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Send(new CreateRepository { Suite = worker.Suite, ProductId = "lib", LineId = "l1" });
        ProductSource library = new() { ProductId = "lib", Name = "Lib", LineId = "l1" };
        await worker.Do("libchange", "write api.txt one", product: library);
        await worker.Send(worker.Work("libchange", "Merge", JobKind.Merge, library) with { JobId = "merge1" });
        Assert.Equal(WorkerEventKind.Completed, (await worker.End("merge1")).Kind);

        StartJob job = worker.Work("c1", "run cat ../Lib/api.txt > copied.txt") with { Uses = [library] };
        await worker.Send(job);

        Assert.Equal(WorkerEventKind.Completed, (await worker.End(job.JobId)).Kind);
        Assert.Equal("one", await worker.Text(worker.Change("c1"), "copied.txt"));

        string destination = worker.Folder("export");
        SourceManifest manifest = await worker.Send(new ExportSources { Suite = worker.Suite, Sources = [new TreeSource { Name = "app", Tree = worker.Change("c1") }, new TreeSource { Name = "Lib", Tree = worker.Line("lib") }], Destination = destination });
        Assert.Equal("one", await File.ReadAllTextAsync(Path.Combine(destination, "Lib", "api.txt")));
        Assert.Equal(2, manifest.Files.Count);
    }

    [Fact]
    public async Task WorkDoneElsewhereIsAppliedAndImported()
    {
        await using WorkerFixture worker = await WorkerFixture.Start(false);
        string folder = worker.Folder("local");
        await File.WriteAllTextAsync(Path.Combine(folder, "a.txt"), "a");

        await worker.Send(new ImportFolder { Suite = worker.Suite, ProductId = "p1", LineId = "l1", Folder = folder });
        Assert.Equal("a", await worker.Text(worker.Line(), "a.txt"));

        File.Delete(Path.Combine(folder, "a.txt"));
        await File.WriteAllTextAsync(Path.Combine(folder, "b.txt"), "b");
        await worker.Send(new ImportFolder { Suite = worker.Suite, ProductId = "p1", LineId = "l1", ChangeId = "c1", Folder = folder });
        Assert.Equal("b", await worker.Text(worker.Change("c1"), "b.txt"));
        Assert.Equal("a", await worker.Text(worker.Line(), "a.txt"));

        string work = worker.Folder("engine");
        await File.WriteAllTextAsync(Path.Combine(work, "c.txt"), "c");
        CheckpointResult applied = await worker.Send(new ApplyWork { Suite = worker.Suite, ChangeId = "c1", Product = worker.App, Folder = work, Changed = [new SourceFile { Product = "app", Path = "c.txt", Sha256 = Convert.ToHexStringLower(SHA256.HashData("c"u8)), Size = 1 }], Deleted = ["b.txt"], Title = "Local work" });

        Assert.True(applied.HasChanges);
        Assert.Equal("c", await worker.Text(worker.Change("c1"), "c.txt"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Text(worker.Change("c1"), "b.txt"));
    }

    [Fact]
    public async Task DeletingACopyAProductAndASuiteRemovesThem()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", "write a.txt a");

        await worker.Send(new DeleteCopy { Suite = worker.Suite, ChangeId = "c1" });
        Assert.Null((await worker.Send(new Checkpoint { Suite = worker.Suite, ProductId = "p1", ChangeId = "c1", Title = "x" })).Commit);

        await worker.Do("c2", "write a.txt a");
        await worker.Send(new DeleteRepository { Suite = worker.Suite, ProductId = "p1" });
        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Send(new GetHead { Suite = worker.Suite, ProductId = "p1", LineId = "l1" }));

        await worker.Send(new DeleteSuiteData { Suite = worker.Suite });
        Assert.False(Directory.Exists(Path.Combine(worker.Suite.Location, "data")));
    }

    [Fact]
    public async Task ABackupRestoresAndReadsWithGitAlone()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", "write a.txt kept\nwrite .gitattributes *.bin filter=lfs diff=lfs merge=lfs -text\nrun head -c 6000000 /dev/urandom > big.bin");
        await worker.Do("c2", "write unmerged.txt pending");
        await worker.Send(worker.Work("c1", "Merge", JobKind.Merge) with { JobId = "merge1" });
        await worker.End("merge1");
        string backup = worker.Folder("backup");

        await worker.Send(new BackUpSuite { Suite = worker.Suite, Destination = backup });

        Assert.True(File.Exists(Path.Combine(backup, "README.md")));
        Assert.Equal(6000000, await Cloned(worker, Path.Combine(backup, "repos", "p1.git")));
        string head = (await worker.Send(new GetHead { Suite = worker.Suite, ProductId = "p1", LineId = "l1" })).Text;
        await worker.Send(new DeleteSuiteData { Suite = worker.Suite });
        await worker.Send(new RestoreSuiteData { Suite = worker.Suite, Source = backup });

        Assert.Equal(head, (await worker.Send(new GetHead { Suite = worker.Suite, ProductId = "p1", LineId = "l1" })).Text);
        Assert.Equal("kept", await worker.Text(worker.Line(), "a.txt"));
        Assert.Equal("pending", await worker.Text(worker.Change("c2"), "unmerged.txt"));
        string zip = Path.Combine(worker.Root, "line.zip");
        await worker.Send(new ZipTree { Suite = worker.Suite, Tree = worker.Line(), Destination = zip });
        using System.IO.Compression.ZipArchive archive = await System.IO.Compression.ZipFile.OpenReadAsync(zip);
        Assert.Equal(6000000, archive.Entries.Single(entry => entry.FullName.EndsWith("big.bin", StringComparison.Ordinal)).Length);
    }

    [Fact]
    public async Task AttachmentsCanBeReadByTheWorkAndAreNotCommitted()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        string attachment = Path.Combine(worker.Folder("attachments"), "notes.txt");
        await File.WriteAllTextAsync(attachment, "the notes");
        StartJob job = worker.Work("c1", "run cat ../.attachments/*-notes.txt > read.txt") with { Attachments = [new JobAttachment { Name = "notes.txt", Path = attachment }] };

        await worker.Send(job);

        Assert.Equal(WorkerEventKind.Completed, (await worker.End(job.JobId)).Kind);
        Assert.Equal("the notes", await worker.Text(worker.Change("c1"), "read.txt"));
        ChangedFiles diff = await worker.Send(new DiffChange { Suite = worker.Suite, ProductId = "p1", ChangeId = "c1", LineId = "l1" });
        Assert.Equal(["read.txt"], diff.Files.Select(file => file.Path));
    }

    // Gets the size of big.bin in a clone made with nothing but git and Git LFS, as the backup's note says.
    private static async Task<long> Cloned(WorkerFixture worker, string repository)
    {
        string home = worker.Folder("home");
        string clone = Path.Combine(home, "clone");
        foreach (string[] arguments in (string[][])[["lfs", "install", "--skip-repo"], ["clone", "--quiet", repository, clone], ["-C", clone, "switch", "--quiet", "lines/l1"]])
        {
            ProcessStartInfo start = new("git", arguments) { RedirectStandardOutput = true, RedirectStandardError = true };
            start.Environment["HOME"] = home;
            start.Environment["GIT_CONFIG_GLOBAL"] = Path.Combine(home, "config");
            start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
            using Process process = Process.Start(start)!;
            string errors = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            Assert.True(process.ExitCode == 0, errors);
        }

        return new FileInfo(Path.Combine(clone, "big.bin")).Length;
    }
}
