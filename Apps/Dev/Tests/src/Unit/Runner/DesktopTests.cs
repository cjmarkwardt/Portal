namespace Markwardt.Portal.Dev.Tests;

/// <summary>
/// What a runner started before anyone signed in learns of the desktop.
/// </summary>
public sealed class DesktopTests
{
    private readonly Mock<ICommands> commands = new();

    public DesktopTests()
        => commands.Setup(item => item.Run("systemctl", It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((0, "HOME=/home/someone\nDISPLAY=:1\nXAUTHORITY=/run/user/1000/auth\n"));

    [Fact]
    public async Task Takes_the_display_from_the_session_when_the_runner_has_none()
    {
        IReadOnlyDictionary<string, string> found = await new Desktop(commands.Object, _ => null).Variables();

        if (OperatingSystem.IsLinux())
        {
            Assert.Equal(["DISPLAY=:1", "XAUTHORITY=/run/user/1000/auth"], found.Select(item => $"{item.Key}={item.Value}").Order(StringComparer.Ordinal));
        }
    }

    [Fact]
    public async Task Leaves_a_runner_with_a_display_as_it_is()
        => Assert.Empty(await new Desktop(commands.Object, name => name == "DISPLAY" ? ":0" : null).Variables());
}
