namespace Markwardt.Portal.Dev.Worker.Tests;

/// <summary>What a page shows of files, read from a real repository.</summary>
public sealed class TreeTests
{
    private readonly string tracked = "write .gitattributes *.bin filter=lfs diff=lfs merge=lfs -text\n";

    [Fact]
    public async Task AChangesFilesAreListedAndOnlyOneDifferenceIsReadAtATime()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", "run seq 1 50 > old.txt\nwrite gone.txt x\nwrite same.txt s\nwrite notes.txt a");
        Assert.Null((await worker.Merge("c1")).Problem);
        await worker.Do("c2", $"{tracked}run mkdir -p 'a b' && mv old.txt 'a b/né[w].txt' && echo 51 >> 'a b/né[w].txt'\nrun rm gone.txt\nwrite notes.txt b\nrun head -c 5000 /dev/urandom > big.bin\nrun head -c 20000 /dev/urandom > raw.dat\nrun seq 1 100000 > long.txt\nrun (yes line | head -c 11000000) > huge.txt");

        ChangedFiles files = await worker.Send(Diff(worker, "c2"));

        Assert.Equal(
            [
                (".gitattributes", "added", false, 1, 0), ("a b/né[w].txt", "renamed", false, 1, 0), ("big.bin", "added", true, 0, 0), ("gone.txt", "deleted", false, 0, 1),
                ("huge.txt", "added", true, 0, 0), ("long.txt", "added", false, 100000, 0), ("notes.txt", "modified", false, 1, 1), ("raw.dat", "added", true, 0, 0),
            ],
            files.Files.OrderBy(file => file.Path, StringComparer.Ordinal).Select(file => (file.Path, file.Status, file.IsBinary, file.Added, file.Removed)));
        ChangedFiles again = await worker.Send(Diff(worker, "c2") with { Known = files.Version });
        Assert.True(again is { IsSame: true, Files.Count: 0 } && again.Version == files.Version);

        FileDiff renamed = await worker.Send(File(worker, "c2", "a b/né[w].txt"));
        Assert.StartsWith("diff --git ", renamed.Text, StringComparison.Ordinal);
        Assert.Contains("rename from old.txt", renamed.Text, StringComparison.Ordinal);
        Assert.Contains("+51", renamed.Text, StringComparison.Ordinal);
        Assert.Equal(files.Files.Single(file => file.Status == "renamed").Version, renamed.Version);
        Assert.Contains("-x", (await worker.Send(File(worker, "c2", "gone.txt"))).Text, StringComparison.Ordinal);
        Assert.True(await worker.Send(File(worker, "c2", "long.txt")) is { Text: null, Version.Length: > 0 });
        Assert.True(await worker.Send(File(worker, "c2", "huge.txt")) is { Text: null, Version.Length: > 0 });
        Assert.True(await worker.Send(File(worker, "c2", "same.txt")) is { Text: null, Version: "" });

        // Only the file altered further has another version.
        await worker.Do("c2", "write notes.txt c");
        ChangedFiles further = await worker.Send(Diff(worker, "c2") with { Known = files.Version });
        Assert.False(further.IsSame);
        Assert.Equal(["notes.txt"], further.Files.Where(file => files.Files.Single(old => old.Path == file.Path).Version != file.Version).Select(file => file.Path));
    }

    [Fact]
    public async Task APatchLeavesOutWhatBinaryFilesHold()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", "run head -c 50000 /dev/urandom > raw.dat\nwrite a.txt words");

        string patch = (await worker.Send(new GetPatch { Suite = worker.Suite, ProductId = "p1", ChangeId = "c1", LineId = "l1" })).Text;

        Assert.Contains("+words", patch, StringComparison.Ordinal);
        Assert.Contains("raw.dat", patch, StringComparison.Ordinal);
        Assert.InRange(patch.Length, 1, 1000);

        await worker.Do("c1", "run seq 1 100000 > long.txt");
        patch = (await worker.Send(new GetPatch { Suite = worker.Suite, ProductId = "p1", ChangeId = "c1", LineId = "l1" })).Text;
        Assert.EndsWith("[The rest of the changes is left out.]", patch, StringComparison.Ordinal);
        Assert.InRange(patch.Length, 200_000, 200_100);
    }

    [Fact]
    public async Task AFolderShowsWhatItHoldsWithTheSizesOfLargeFiles()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", $"{tracked}run mkdir -p art/inner && head -c 5000 /dev/urandom > art/big.bin && cp art/big.bin art/inner/other.bin && echo hi > art/a.txt");

        FileList files = await worker.Send(new ListTree { Suite = worker.Suite, Tree = worker.Change("c1"), Path = "art" });

        Assert.Equal([("art/inner", true, 0L), ("art/a.txt", false, 3L), ("art/big.bin", false, 5000L)], files.Files.Select(file => (file.Path, file.IsFolder, file.Size)));
    }

    [Fact]
    public async Task AWholeFileIsWrittenAsItIsOneKeptByPointerAsWhatItPointsTo()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", $"{tracked}run mkdir art && head -c 900000 /dev/urandom > art/big.bin && yes line | head -c 800000 > long.txt");

        byte[] large = await worker.Download(worker.Change("c1"), "art/big.bin");
        byte[] text = await worker.Download(worker.Change("c1"), "long.txt");

        Assert.Equal(900000, large.Length);
        Assert.Equal(800000, text.Length);
        Assert.StartsWith("line\nline\n", Encoding.UTF8.GetString(text), StringComparison.Ordinal);
        await Assert.ThrowsAsync<HttpRequestException>(() => worker.Download(worker.Change("c1"), "art"));
        await Assert.ThrowsAsync<HttpRequestException>(() => worker.Download(worker.Change("c1"), "gone.txt"));
    }

    [Fact]
    public async Task ASearchEndsAtWhatItShowsAndLeavesOutBigFiles()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", "run mkdir many && for index in $(seq 1 300); do echo \"Needle $index\" > many/file$index.txt; done\nrun (echo rare; yes padding | head -c 11000000) > 'huge (1).txt'\nrun printf 'one\\r\\nRare: x:1:y\\r\\n' > small.txt");

        async Task<IReadOnlyList<SearchHit>> Find(string query, bool contents) => (await worker.Send(new SearchTree { Suite = worker.Suite, Tree = worker.Change("c1"), Query = query, Contents = contents })).Hits;

        Assert.Equal(200, (await Find("needle", true)).Count);
        Assert.Equal(200, (await Find("FILE", false)).Count);
        Assert.Equal(("small.txt", 2, "Rare: x:1:y"), (await Find("rare", true)).Select(hit => (hit.Path, hit.Line!.Value, hit.Text!)).Single());
        Assert.Equal("huge (1).txt", Assert.Single(await Find("huge", false)).Path);
        Assert.Empty(await Find("nowhere to be found", true));
    }

    [Fact]
    public async Task AZipHoldsFilesAsTheyAreWithLargeOnesWholeAndLinksAsLinks()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", $"{tracked}run mkdir -p 'a b' && head -c 3000000 /dev/urandom > big.bin && cp big.bin 'a b/same.bin' && ln -s big.bin link && printf '#!/bin/sh\\n' > run.sh && chmod +x run.sh && : > empty && head -c 12000000 /dev/urandom > 'a b/raw.dat'\nrun for index in $(seq 1 3000); do echo $index > \"a b/$index\"; done");

        using ZipArchive zip = await worker.Zip(worker.Change("c1"));

        Assert.Equal(3007, zip.Entries.Count);
        Assert.Equal((3000000L, 3000000L, 12000000L, 0L), (zip.GetEntry("big.bin")!.Length, zip.GetEntry("a b/same.bin")!.Length, zip.GetEntry("a b/raw.dat")!.Length, zip.GetEntry("empty")!.Length));
        Assert.Equal("big.bin", await Text(zip, "link"));
        Assert.Equal("2999\n", await Text(zip, "a b/2999"));
        Assert.Equal((0xA1FF, 0x81ED, 0x81A4), (Mode(zip, "link"), Mode(zip, "run.sh"), Mode(zip, "big.bin")));

        // Read to its end, which checks the sum of each.
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            await using Stream content = await entry.OpenAsync();
            await content.CopyToAsync(Stream.Null);
        }
    }

    [Fact]
    public async Task AZipOfWhatIsNotThereIsRefused()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();

        await Assert.ThrowsAsync<HttpRequestException>(() => worker.Zip(worker.Change("none")));
    }

    [Fact]
    public async Task HowFarAChangeIsBehindFollowsItsLineAndItself()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", "write a.txt a");
        await worker.Do("c2", "write b.txt b");
        await worker.Do("c3", "write c.txt c");

        async Task<string> Missing() => string.Join(',', (await worker.Send(new CountBehind { Suite = worker.Suite, ProductId = "p1", LineId = "l1", ChangeIds = ["c2"] })).Changes["c2"].Order());

        Assert.Equal("", await Missing());
        await worker.Merge("c1");
        Assert.Equal("c1", await Missing());
        Assert.Equal("c1", await Missing());
        await worker.Merge("c3");
        Assert.Equal("c1,c3", await Missing());
        await worker.Update("c2");
        Assert.Equal("", await Missing());
    }

    private static DiffChange Diff(WorkerFixture worker, string changeId)
        => new() { Suite = worker.Suite, ProductId = "p1", ChangeId = changeId, LineId = "l1" };

    private static DiffFile File(WorkerFixture worker, string changeId, string path)
        => new() { Suite = worker.Suite, ProductId = "p1", ChangeId = changeId, LineId = "l1", Path = path };

    private static int Mode(ZipArchive zip, string path)
        => (zip.GetEntry(path)!.ExternalAttributes >> 16) & 0xFFFF;

    private static async Task<string> Text(ZipArchive zip, string path)
    {
        using StreamReader reader = new(await zip.GetEntry(path)!.OpenAsync());
        return await reader.ReadToEndAsync();
    }
}
