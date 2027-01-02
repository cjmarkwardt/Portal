namespace Markwardt.Portal.Dev.Worker.Tests;

/// <summary>What is made of the use and failures of a session's helpers.</summary>
public sealed class HelperWatchTests
{
    private readonly FakePromptSession session = new();

    private readonly Mock<IEngineSink> sink = new();

    private readonly List<HelperUse> told = [];

    private readonly List<string> read = [];

    private readonly IReadOnlyList<HelperSpec> helpers;

    public HelperWatchTests()
    {
        sink.Setup(item => item.Helped(It.IsAny<HelperUse>())).Callback<HelperUse>(told.Add);
        helpers = [Helper("Reviewer", "second"), Helper("Tester", "second"), Helper("Writer", "third")];
        session.Configuration.Helpers = [.. helpers.Select(helper => new PromptHelper { Name = helper.Name, Description = helper.Purpose, Setup = new CodexSetup() })];
    }

    [Fact]
    public async Task UseIsToldByHelperAndThatOfTheOwnModelApart()
    {
        await Play(
            Told("Reviewer", Used(10)),
            Told(null, Used(5)),
            Told("Reviewer", new PromptWindowsEvent { Windows = [new() { Name = "Week", Used = 0.5, ReadAt = DateTimeOffset.UnixEpoch }] }),
            Told("Nobody", Used(100)));

        Assert.Equal([("Reviewer", 10L, 0), ("Reviewer", 0L, 1)], told.Select(use => (use.Name, use.Tokens, use.Windows.Count)));
        sink.Verify(item => item.Usage(5, It.IsAny<IReadOnlyList<UsageWindow>>()), Times.Once);
        sink.Verify(item => item.Usage(It.IsAny<long>(), It.IsAny<IReadOnlyList<UsageWindow>>()), Times.Once);
    }

    [Theory]
    [InlineData(PromptFailureKind.UsageLimit, true, false)]
    [InlineData(PromptFailureKind.Authentication, false, true)]
    public async Task AnEngineThatCannotGoOnHasAllItsHelpersLeftOut(PromptFailureKind kind, bool isLimit, bool isUnavailable)
    {
        string[] left = [];
        HelperWatch watch = new(session, helpers, Reread, sink.Object);
        session.Reply(Told("Reviewer", Failed(kind)), Told("Tester", Failed(kind)), new PromptMessageEvent { Text = "done" });

        await session.Start("go").Result;
        SpinWait.SpinUntil(() => told.Count > 0, TimeSpan.FromSeconds(20));
        left = [.. session.Configuration.Helpers.Select(helper => helper.Name)];
        await watch.DisposeAsync();

        // One engine is told of once, with what is then read of it.
        HelperUse use = Assert.Single(told);
        Assert.Equal(["Writer"], left);
        Assert.Equal((isLimit, isUnavailable), (use.IsLimit, use.IsUnavailable));
        Assert.Equal(isLimit ? ["second"] : [], read);
        Assert.Equal(isLimit ? DateTimeOffset.UnixEpoch : null, use.ResetsAt);
    }

    [Fact]
    public async Task ATaskThatFailedOtherwiseLeavesTheHelperThere()
    {
        HelperWatch watch = new(session, helpers, Reread, sink.Object);
        session.Reply(Told("Reviewer", Failed(PromptFailureKind.Unknown)), new PromptMessageEvent { Text = "done" });

        await session.Start("go").Result;
        int left = session.Configuration.Helpers.Count;
        await watch.DisposeAsync();

        Assert.Equal(3, left);
        Assert.Empty(told);
    }

    [Fact]
    public async Task ASessionThatEndsKeepsNoHelpersNorTheirKeys()
    {
        await new HelperWatch(session, helpers, Reread).DisposeAsync();

        Assert.True(session.IsDisposed);
        Assert.Empty(session.Configuration.Helpers);
    }

    [Fact]
    public async Task AFailureReadOnlyOnceTheSessionIsClosedIsToldAllTheSame()
    {
        TaskCompletionSource<IReadOnlyList<UsageWindow>?> reading = new(TaskCreationOptions.RunContinuationsAsynchronously);
        HelperWatch watch = new(session, helpers, (_, _) => reading.Task, sink.Object);
        session.Reply(Told("Reviewer", Failed(PromptFailureKind.UsageLimit)), Told("Writer", Failed(PromptFailureKind.UsageLimit)), new PromptMessageEvent { Text = "done" });
        await session.Start("go").Result;

        Task closing = watch.DisposeAsync().AsTask();
        Assert.True(SpinWait.SpinUntil(() => session.IsDisposed, TimeSpan.FromSeconds(20)));
        reading.SetResult(null);
        await closing;

        Assert.Equal(["Reviewer", "Writer"], told.Select(use => use.Name));
        Assert.Empty(session.Configuration.Helpers);
    }

    private async Task Play(params PromptEvent[] events)
    {
        HelperWatch watch = new(session, helpers, Reread, sink.Object);
        session.Reply([.. events, new PromptMessageEvent { Text = "done" }]);
        await session.Start("go").Result;
        await watch.DisposeAsync();
    }

    private Task<IReadOnlyList<UsageWindow>?> Reread(EngineSpec engine, CancellationToken cancellation)
    {
        read.Add(engine.EngineId);
        return Task.FromResult<IReadOnlyList<UsageWindow>?>([new() { Name = "Week", Percent = 100, Resets = DateTimeOffset.UnixEpoch }]);
    }

    private HelperSpec Helper(string name, string engine)
        => new() { Name = name, Purpose = "Helps", Engine = new() { EngineId = engine, Provider = ProviderKind.Codex } };

    private PromptHelperEvent Told(string? helper, PromptEvent happened)
        => new() { Id = "run", Helper = helper, Provider = PromptProvider.Codex, Happened = happened };

    private PromptEvent Used(long tokens)
        => new PromptUsageEvent { Usage = new() { OutputTokens = tokens } };

    private PromptEvent Failed(PromptFailureKind kind)
    {
        PromptException exception = new(new PromptFailure { Kind = kind, Message = "No." });
        return new PromptFailureEvent { Failure = exception.Failure, Exception = exception };
    }
}
