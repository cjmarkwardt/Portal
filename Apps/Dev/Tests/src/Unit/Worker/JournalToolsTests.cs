namespace Markwardt.Portal.Dev.Worker.Tests;

/// <summary>The tools an AI has for journals.</summary>
public sealed class JournalToolsTests
{
    private readonly Mock<IJournalDesk> desk = new();

    private readonly List<JournalCall> calls = [];

    /// <summary>Has every call answered.</summary>
    public JournalToolsTests()
        => Answer(new() { Text = "Done." });

    [Theory]
    [InlineData(JournalAccess.None, "")]
    [InlineData(JournalAccess.Read, "read_journal open_note")]
    [InlineData(JournalAccess.Write, "read_journal open_note write_note remove_note")]
    public void TheyFollowWhatTheWorkMayDo(JournalAccess access, string names)
        => Assert.Equal(names, string.Join(' ', new JournalTools(desk.Object, "job", access).Tools.Select(tool => tool.Name)));

    [Fact]
    public async Task EachAsksForWhatItSays()
    {
        Assert.Equal("Done.", await Call("read_journal", "{}"));
        await Call("read_journal", """{"journal":"line"}""");
        await Call("open_note", """{"id":"a"}""");
        await Call("write_note", """{"journal":"suite","text":"New","details":"More"}""");
        await Call("write_note", """{"id":"a","details":""}""");
        await Call("remove_note", """{"id":"a"}""");

        Assert.Equal(
            [
                new() { Id = "", Action = JournalAction.Read },
                new() { Id = "", Action = JournalAction.Read, Journal = "line" },
                new() { Id = "", Action = JournalAction.Open, NoteId = "a" },
                new() { Id = "", Action = JournalAction.Write, Journal = "suite", Text = "New", Details = "More" },
                new() { Id = "", Action = JournalAction.Write, NoteId = "a", Details = "" },
                new() { Id = "", Action = JournalAction.Remove, NoteId = "a" },
            ],
            calls.Select(call => call with { Id = "" }));
        Assert.Equal(calls.Count, calls.Select(call => call.Id).Distinct().Count());
    }

    [Fact]
    public async Task ARefusalReachesTheAi()
    {
        Answer(new() { Problem = "The journal is full." });

        InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Call("write_note", """{"journal":"line","text":"New"}"""));

        Assert.Equal("The journal is full.", refused.Message);
    }

    private void Answer(JournalAnswer answer)
        => desk.Setup(item => item.Ask("job", It.IsAny<JournalCall>(), It.IsAny<CancellationToken>()))
            .Callback<string, JournalCall, CancellationToken>((_, call, _) => calls.Add(call))
            .ReturnsAsync(answer);

    private async Task<string> Call(string name, string arguments)
        => (await new JournalTools(desk.Object, "job", JournalAccess.Write).Tools.Single(tool => tool.Name == name).Handler(new() { Arguments = JsonDocument.Parse(arguments).RootElement }, CancellationToken.None)).Text;
}
