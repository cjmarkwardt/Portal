namespace Markwardt.Portal.Dev.Worker.Tests;

/// <summary>Files brought into a copy from elsewhere, and looked at while work goes on in it.</summary>
public sealed class CopyFilesTests
{
    [Fact]
    public async Task ImportingIntoACopyRemovesWhatTheFolderDroppedAndKeepsIgnoredFiles()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", "write .gitignore cache.bin\nwrite old.txt old\nwrite kept.txt one\nrun echo built > cache.bin");
        string folder = worker.Folder("elsewhere");
        await File.WriteAllTextAsync(Path.Combine(folder, ".gitignore"), "cache.bin\n");
        await File.WriteAllTextAsync(Path.Combine(folder, "kept.txt"), "two");

        await worker.Send(new ImportFolder { Suite = worker.Suite, ProductId = "p1", LineId = "l1", ChangeId = "c1", Folder = folder });

        string copy = Path.Combine(worker.Suite.Location, "data", "copies", "c1");
        string[] files = [.. Directory.GetFiles(copy, "*", SearchOption.AllDirectories).Select(file => Path.GetFileName(file)).Order(StringComparer.Ordinal)];
        Assert.Equal([".gitignore", "cache.bin", "kept.txt"], files);
        Assert.Equal("two", await worker.Text(worker.Change("c1"), "kept.txt"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Text(worker.Change("c1"), "old.txt"));
    }

    [Fact]
    public async Task LookingAtWorkUnderWayCommitsItsFilesBesideTheChange()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        StartJob job = worker.Work("c1", "write early.txt one\nstatus going\nsleep 3\nwrite late.txt two");
        await worker.Send(job);
        await worker.Until(item => item.Text == "going");

        CheckpointResult look = await worker.Send(new Checkpoint { Suite = worker.Suite, ProductId = "p1", ChangeId = "c1", Title = "Look", IsUnderWay = true });

        Assert.True(look.HasChanges);
        Assert.Equal("one", await worker.Text(new() { ProductId = "p1", Commit = look.Commit }, "early.txt"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Text(worker.Change("c1"), "early.txt"));
        Assert.Equal(WorkerEventKind.Completed, (await worker.End(job.JobId)).Kind);
        Assert.Equal("two", await worker.Text(worker.Change("c1"), "late.txt"));
    }
}
