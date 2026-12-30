namespace Markwardt.Portal.Dev.Tests;

/// <summary>A runner having an engine write something that alters no file.</summary>
public sealed class AskRunnerTests
{
    private static async Task<(FinishJob Finished, AskEngine? Asked)> Run(Func<Task<EngineAnswer>> answer)
    {
        Mock<ILocalWorker> worker = new();
        Mock<IAccountStore> accounts = new();
        Mock<IDevClient> client = new();
        AskEngine? asked = null;
        FinishJob? finished = null;
        accounts.Setup(item => item.Find("registration", "engine", It.IsAny<CancellationToken>())).ReturnsAsync(new EngineSecret { ApiKey = "key" });
        worker.Setup(item => item.Send(It.IsAny<IRequest<EngineAnswer>>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<EngineAnswer>, CancellationToken>((request, _) => asked = (AskEngine)request)
            .Returns(answer);
        client.Setup(item => item.Send(It.IsAny<IRequest<Done>>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<Done>, CancellationToken>((request, _) => finished = request as FinishJob ?? finished)
            .ReturnsAsync(new Done());

        await new AskRunner(worker.Object, accounts.Object).Run(
            "registration",
            client.Object,
            new() { Id = "job", Kind = RunnerJobKind.Ask, SuiteId = "suite", ProductId = "product", ProductFolder = "App", CopyKey = "", EngineId = "engine", Provider = "Claude", Model = "model", Prompt = "Describe it.", Instructions = "Briefly." });

        return (finished!, asked);
    }

    [Fact]
    public async Task TheAnswerOfTheEngineEndsTheJob()
    {
        (FinishJob finished, AskEngine? asked) = await Run(() => Task.FromResult(new EngineAnswer { Text = "A title", Tokens = 12 }));

        Assert.Equal(("job", true, "A title", 12L), (finished.JobId, finished.Success, finished.Summary, (long)finished.Tokens));
        Assert.Equal(("Describe it.", "Briefly.", "key", "model"), (asked!.Prompt, asked.Instructions, asked.Engine.ApiKey, asked.Engine.Model));
    }

    [Fact]
    public async Task AnEngineAtItsLimitPausesTheJob()
    {
        (FinishJob finished, _) = await Run(() => Task.FromResult(new EngineAnswer { Problem = "Limit reached.", IsLimit = true }));

        Assert.Equal((false, true, "Limit reached."), (finished.Success, finished.Paused, finished.Error));
        Assert.Null(finished.Summary);
    }

    [Fact]
    public async Task AWorkerThatCannotBeReachedLeavesTheEngineUnasked()
    {
        (FinishJob finished, _) = await Run(() => Task.FromException<EngineAnswer>(new HttpRequestException("No worker.")));

        Assert.Equal((false, true, "No worker."), (finished.Success, finished.IsUnprompted, finished.Error));
    }
}
