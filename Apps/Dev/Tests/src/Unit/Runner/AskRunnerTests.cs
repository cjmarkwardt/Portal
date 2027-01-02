namespace Markwardt.Portal.Dev.Tests;

/// <summary>A runner having an engine write something that alters no file.</summary>
public sealed class AskRunnerTests
{
    private static async Task<(FinishJob Finished, AskEngine? Asked, IReadOnlyList<string?> Activities)> Run(Func<Task<EngineAnswer>> answer, string provider = "Claude", bool isUnavailable = false, params WorkerEvent[] told)
    {
        Mock<ILocalWorker> worker = new();
        Mock<IAccountStore> accounts = new();
        Mock<IDevClient> client = new();
        AskEngine? asked = null;
        FinishJob? finished = null;
        List<string?> activities = [];
        accounts.Setup(item => item.Find("registration", "engine", It.IsAny<CancellationToken>())).ReturnsAsync(new EngineSecret { ApiKey = "key" });
        worker.Setup(item => item.Send(It.IsAny<IRequest<EngineAnswer>>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<EngineAnswer>, CancellationToken>((request, _) => asked = (AskEngine)request)
            .Returns(answer);
        client.Setup(item => item.Send(It.IsAny<IRequest<Done>>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<Done>, CancellationToken>((request, _) =>
            {
                finished = request as FinishJob ?? finished;
                if (request is ReportJob said)
                {
                    activities.Add(said.Activity);
                }
            })
            .ReturnsAsync(new Done());

        bool isUsable = await new AskRunner(new("unused"), worker.Object, accounts.Object, Mock.Of<IModelServers>(), Mock.Of<IStateFetcher>(), new ScriptedFeed(told), Mock.Of<IJournalRelay>()).Run(
            "registration",
            client.Object,
            new() { Id = "job", Kind = RunnerJobKind.Ask, SuiteId = "suite", ProductId = "product", ProductFolder = "App", CopyKey = "", EngineId = "engine", Provider = provider, Model = "model", Prompt = "Describe it.", Instructions = "Briefly." });

        Assert.Equal(!isUnavailable, isUsable);
        return (finished!, asked, activities);
    }

    [Fact]
    public async Task TheAnswerOfTheEngineEndsTheJob()
    {
        (FinishJob finished, AskEngine? asked, _) = await Run(() => Task.FromResult(new EngineAnswer { Text = "A title", Tokens = 12, Model = "haiku 5.5" }));

        Assert.Equal(("job", true, "A title", 12L), (finished.JobId, finished.Success, finished.Summary, (long)finished.Tokens));
        Assert.Equal(("Describe it.", "Briefly.", "key", "model"), (asked!.Prompt, asked.Instructions, asked.Engine.ApiKey, asked.Engine.Model));
        Assert.Equal("haiku 5.5", finished.Model);
    }

    [Fact]
    public async Task AnEngineAtItsLimitPausesTheJob()
    {
        (FinishJob finished, _, _) = await Run(() => Task.FromResult(new EngineAnswer { Problem = "Limit reached.", IsLimit = true }));

        Assert.Equal((false, true, "Limit reached."), (finished.Success, finished.Paused, finished.Error));
        Assert.Null(finished.Summary);
    }

    [Fact]
    public async Task AnEngineThatIsSignedOutIsLookedAtAnew()
    {
        (FinishJob finished, _, _) = await Run(() => Task.FromResult(new EngineAnswer { Problem = "Signed out.", IsUnavailable = true }), isUnavailable: true);

        Assert.Equal((false, false, "Signed out."), (finished.Success, finished.Paused, finished.Error));
    }

    [Fact]
    public async Task AWorkerThatCannotBeReachedLeavesTheEngineUnasked()
    {
        (FinishJob finished, _, _) = await Run(() => Task.FromException<EngineAnswer>(new HttpRequestException("No worker.")));

        Assert.Equal((false, true, "No worker."), (finished.Success, finished.IsUnprompted, finished.Error));
    }

    [Theory]
    [InlineData("Local", 3)]
    [InlineData("Claude", 1)]
    public async Task AQuestionThatWaitsForALocalModelSaysSo(string provider, int said)
    {
        (FinishJob finished, AskEngine? asked, IReadOnlyList<string?> activities) = await Run(
            async () =>
            {
                await Task.Delay(200);
                return new() { Text = "A title" };
            },
            provider,
            false,
            new() { Number = 1, JobId = "job", Kind = WorkerEventKind.Queued, Text = "Waiting for the local model" },
            new() { Number = 2, JobId = "job", Kind = WorkerEventKind.Started });

        Assert.True(finished.Success);
        Assert.Equal("job", asked!.JobId);
        Assert.Equal(new[] { "Working", "Waiting for the local model", "Working" }.Take(said), activities);
    }
}
