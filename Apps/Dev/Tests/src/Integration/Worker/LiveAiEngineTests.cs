namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class LiveAiEngineTests
{
    [Fact]
    public async Task AChangeKeepsTheConversationOfEachEngineItGoesTo()
    {
        string folder = Directory.CreateTempSubdirectory("devw-").FullName;

        try
        {
            WorkerOptions options = new() { Socket = "s", Data = folder, IsDirect = true, IsStandIn = false };
            DataFiles files = new(options);
            Mock<ISettingsStore> settings = new();
            settings.Setup(item => item.Current).Returns(new WorkerSettings());
            await using LiveAiEngine engine = new(options, files, settings.Object, new ProviderCli(), Mock.Of<IUsageResets>(), new SignInFolders(options));

            await Open(engine, "first");
            StoredSession? first = files.Read<StoredSession>("sessions/c1/first.json");
            await Open(engine, "first");

            Assert.NotNull(first);
            Assert.Equal(first.Id, files.Read<StoredSession>("sessions/c1/first.json")?.Id);

            await Open(engine, "second");

            // A level's engines take turns, so each keeps what it said.
            Assert.Equal(["sessions/c1/first.json", "sessions/c1/second.json"], files.List("sessions/c1").Order());
            await engine.Forget("c1");
            Assert.Empty(files.List("sessions/c1"));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    // Nothing is sent, so no engine is asked anything.
    private async Task Open(LiveAiEngine engine, string id)
    {
        EngineTask task = new() { Kind = EngineTaskKind.Work, ChangeId = "c1", Engine = new EngineSpec { EngineId = id, Provider = ProviderKind.Claude } };
        await using IEngineSession session = await engine.Open(task, Mock.Of<IEngineSink>());
    }
}
