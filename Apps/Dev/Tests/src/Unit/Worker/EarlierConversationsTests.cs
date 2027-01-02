namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class EarlierConversationsTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("devw-").FullName;

    private readonly List<(string Folder, string? Claude)> opened = [];

    public EarlierConversationsTests()
    {
        foreach (string kept in (string[])["sessions/c1", "liveai/Sessions", "sign-ins/one/liveai", "sign-ins/one/claude"])
        {
            Directory.CreateDirectory(Path.Combine(folder, kept));
        }
    }

    public void Dispose()
        => Directory.Delete(folder, true);

    [Theory]
    [InlineData(false, 5)]
    [InlineData(true, 0)]
    public async Task TheyStayWhileTheVersionBeforeMayComeBack(bool isUsed, int days)
    {
        await Start(isUsed, days);

        Assert.Empty(opened);
        Assert.Equal((true, true, true), (Exists("sessions"), Exists("liveai"), Exists("sign-ins/one/liveai")));
    }

    [Fact]
    public async Task TheyGoOnceThisVersionHasWorkedForADayAndTheSignInsStay()
    {
        await Start(true, 2);

        Assert.Equal([(Path.Combine(folder, "liveai"), null), (Path.Combine(folder, "sign-ins/one/liveai"), Path.Combine(folder, "sign-ins/one/claude"))], opened);
        Assert.Equal((false, false, false), (Exists("sessions"), Exists("liveai"), Exists("sign-ins/one/liveai")));
        Assert.Equal((true, true), (Exists("sign-ins/one/claude"), Exists("conversations")));
    }

    private bool Exists(string name)
        => Directory.Exists(Path.Combine(folder, name));

    private async Task Start(bool isUsed, int days)
    {
        if (isUsed)
        {
            Directory.CreateDirectory(Path.Combine(folder, "conversations"));
        }

        Mock<TimeProvider> time = new();
        time.Setup(item => item.GetUtcNow()).Returns(DateTimeOffset.UtcNow.AddDays(days));
        WorkerOptions options = new()
        {
            Socket = "s",
            Data = folder,
            Prompter = (kept, environment) =>
            {
                opened.Add((kept, environment.ClaudeConfigFolder));
                return new FakePrompter(environment);
            },
        };
        using EarlierConversations earlier = new(options, time.Object);
        await earlier.StartAsync(default);
        await earlier.ExecuteTask!;
    }
}
