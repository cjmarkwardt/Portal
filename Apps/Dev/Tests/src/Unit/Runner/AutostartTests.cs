namespace Markwardt.Portal.Dev.Tests;

/// <summary>Keeping a runner going while its user is signed out.</summary>
public sealed class AutostartTests
{
    private readonly Mock<ICommands> commands = new();

    private readonly List<string> ran = [];

    private Task<string?> Linger(Func<string, int> exit, string state = "Linger=no")
    {
        commands.Setup(item => item.Run(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string command, IReadOnlyList<string> arguments, CancellationToken _) =>
            {
                string line = command + " " + string.Join(' ', arguments);
                ran.Add(line);
                return (exit(line), state);
            });
        return new Autostart(commands.Object, new RunnerPaths(Path.GetTempPath())).Linger();
    }

    [Fact]
    public async Task AUserWhoAlreadyLingersIsLeftAsTheyAre()
    {
        Assert.Null(await Linger(_ => 0, "Linger=yes"));

        Assert.Single(ran);
    }

    [Fact]
    public async Task LingeringIsSwitchedOnWhereTheUserMay()
    {
        Assert.Null(await Linger(_ => 0));

        Assert.Equal($"loginctl --no-ask-password enable-linger {Environment.UserName}", ran[^1]);
    }

    [Fact]
    public async Task WhereNeitherTheUserNorSudoWithoutAPasswordMayTheCommandIsGiven()
    {
        string? command = await Linger(line => line.Contains("enable-linger", StringComparison.Ordinal) ? 1 : 0);

        Assert.Equal($"sudo loginctl enable-linger {Environment.UserName}", command);
        Assert.StartsWith("sudo -n ", ran[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ItsUserGetsACommandThatRunsThisVersionWithItsOwnFolder()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        string folder = Directory.CreateTempSubdirectory("devr it's-").FullName;
        try
        {
            RunnerPaths paths = new(folder);
            await new Autostart(commands.Object, paths).WriteCommand("/bin/echo", "the program");

            (int code, string output) = await new Commands().Run(paths.Command, ["model-server", "two words"]);

            Assert.Equal((0, "the program model-server two words"), (code, output.Trim()));
            Assert.Contains("DEV_RUNNER_HOME=", await File.ReadAllTextAsync(paths.Command), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
