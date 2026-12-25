namespace Markwardt.Portal.Tests.Unit;

public sealed class RunnerTests : IDisposable
{
    private readonly TempFolder folder = new();
    private readonly Mock<ICommandRunner> commands = new();
    private readonly List<string> calls = [];

    public RunnerTests()
        => commands.Setup(c => c.Run("systemctl", It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .Callback<string, IReadOnlyList<string>, CancellationToken>((_, arguments, _) => calls.Add(string.Join(' ', arguments.Skip(1))))
            .ReturnsAsync((0, string.Empty));

    public void Dispose()
        => folder.Dispose();

    [Fact]
    public async Task AnAppBecomesAUnitThatRestartsByItself()
    {
        SystemdRunner runner = new(commands.Object, Make.Config(folder.Path));

        await runner.Start(Launch("/bin/true"));

        string unit = await File.ReadAllTextAsync(folder.File("units/portal-app-notes.service"));
        Assert.Contains("Restart=always", unit);
        Assert.Contains("ExecStart=\"/bin/true\" \"/srv/100%%/App.dll\"", unit);
        Assert.Equal("KEY=\"a \\\"b\\\"\"\n", await File.ReadAllTextAsync(folder.File("env")));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(folder.File("env")));
        Assert.Equal(["daemon-reload", "enable portal-app-notes.service", "restart portal-app-notes.service"], calls);

        calls.Clear();
        await runner.Remove("notes");
        Assert.Equal(["disable portal-app-notes.service", "stop portal-app-notes.service", "reset-failed portal-app-notes.service", "daemon-reload"], calls);
        Assert.False(File.Exists(folder.File("units/portal-app-notes.service")));
    }

    [Theory]
    [InlineData("ActiveState=active\nSubState=running\n", "Running")]
    [InlineData("ActiveState=activating\nSubState=auto-restart\n", "Restarting")]
    [InlineData("ActiveState=failed\nSubState=failed\n", "Failed")]
    [InlineData("ActiveState=inactive\nSubState=dead\n", "Stopped")]
    public async Task TheStateComesFromSystemd(string output, string expected)
    {
        commands.Setup(c => c.Run("systemctl", It.IsAny<IReadOnlyList<string>>(), default)).ReturnsAsync((0, output));

        Assert.Equal(expected, (await new SystemdRunner(commands.Object, Make.Config(folder.Path)).State("notes")).ToString());
    }

    [Fact]
    public async Task FailingCommandsAreReported()
    {
        commands.Setup(c => c.Run("systemctl", It.IsAny<IReadOnlyList<string>>(), default)).ReturnsAsync((1, "no bus"));

        PortalException failure = await Assert.ThrowsAsync<PortalException>(() => new SystemdRunner(commands.Object, Make.Config(folder.Path)).Start(Launch("/bin/true")));
        Assert.Contains("no bus", failure.Message);
    }

    [Fact]
    public async Task AChildThatEndsIsStartedAgain()
    {
        File.WriteAllText(folder.File("run.sh"), "echo started $KEY\n");
        using ProcessRunner runner = new(NullLogger<ProcessRunner>.Instance) { RestartDelay = TimeSpan.FromMilliseconds(20) };

        await runner.Start(Launch("/bin/sh") with { Entry = folder.File("run.sh"), Folder = folder.Path });

        Stopwatch waited = Stopwatch.StartNew();
        while (!File.Exists(folder.File("log")) || Regex.Matches(await File.ReadAllTextAsync(folder.File("log")), "started a \"b\"").Count < 2)
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(10), "The child was not started again.");
            await Task.Delay(20);
        }

        await runner.Stop("notes");
        Assert.Equal(AppState.Stopped, await runner.State("notes"));
    }

    private AppLaunch Launch(string command)
        => new()
        {
            Id = "notes",
            Dotnet = command,
            Entry = "/srv/100%/App.dll",
            Folder = "/srv/100%",
            Variables = new Dictionary<string, string> { ["KEY"] = "a \"b\"" },
            VariablesFile = folder.File("env"),
            LogFile = folder.File("log"),
        };
}
