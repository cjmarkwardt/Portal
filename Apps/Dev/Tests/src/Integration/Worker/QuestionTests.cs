namespace Markwardt.Portal.Dev.Worker.Tests;

/// <summary>Questions about a change, whose files the AI is shown.</summary>
public sealed class QuestionTests
{
    private static AskAbout About(WorkerFixture worker, string prompt, string commit)
        => new() { Suite = worker.Suite, ChangeId = "c1", SessionId = "chat-1", Products = [worker.App with { Commit = commit }], Engine = worker.Engine, Prompt = prompt, Instructions = "Only read.", Record = "All of it." };

    [Fact]
    public async Task AQuestionSeesTheStateItIsAboutAndTheCopyOfTheLastOneGoes()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        string first = (await worker.Apply("c1", new Dictionary<string, byte[]?> { ["a.txt"] = "one"u8.ToArray() })).Commit!;
        string second = (await worker.Apply("c1", new Dictionary<string, byte[]?> { ["a.txt"] = "two"u8.ToArray() })).Commit!;
        string shared = Path.Combine(worker.Suite.Location, "data", "shared", "p1");

        EngineAnswer one = await worker.Send(About(worker, "> read a.txt\n> read ../.attachments/history.md", first));
        EngineAnswer two = await worker.Send(About(worker, "> read a.txt", second));
        EngineAnswer again = await worker.Send(About(worker, "> Hello", second));

        Assert.Equal(("one\nAll of it.", "two"), (one.Text, two.Text));
        Assert.Equal("The stand-in's answer, 3 in this conversation.", again.Text);
        Assert.Equal([second], Directory.GetDirectories(shared).Select(Path.GetFileName));
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(worker.Suite.Location, "data", "build")));
        Assert.False(Directory.Exists(Path.Combine(worker.Suite.Location, "data", "copies", "c1")));

        await worker.Send(new DeleteCopy { Suite = worker.Suite, ChangeId = "c1" });
        Assert.False(Directory.Exists(Path.Combine(worker.Suite.Location, "data", "lines", "p1", "asked-c1")));
    }

    [Fact]
    public async Task AQuestionAboutALineReadsItsSharedFiles()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        string commit = (await worker.Apply("c1", new Dictionary<string, byte[]?> { ["a.txt"] = "one"u8.ToArray() })).Commit!;
        AskAbout about = About(worker, "> read a.txt", commit) with { ChangeId = null, Record = null };

        EngineAnswer answer = await worker.Send(about);
        EngineAnswer other = await worker.Send(about with { SessionId = "chat-2" });

        Assert.Equal(("one", "one"), (answer.Text, other.Text));
        Assert.Equal([commit], Directory.GetDirectories(Path.Combine(worker.Suite.Location, "data", "shared", "p1")).Select(Path.GetFileName));
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(worker.Suite.Location, "data", "build")));
    }

    [Fact]
    public async Task AFailedQuestionSaysWhy()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        string commit = (await worker.Apply("c1", new Dictionary<string, byte[]?> { ["a.txt"] = "one"u8.ToArray() })).Commit!;

        EngineAnswer failed = await worker.Send(About(worker, "> fail no idea", commit));
        EngineAnswer limited = await worker.Send(About(worker, "> limit", commit));

        Assert.Equal(("", "no idea", false), (failed.Text, failed.Problem, failed.IsLimit));
        Assert.True(limited.IsLimit);
    }
}
