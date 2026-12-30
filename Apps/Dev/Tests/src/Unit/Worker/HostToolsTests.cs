namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class HostToolsTests
{
    [Theory]
    [InlineData("git version 2.43.0", true, null)]
    [InlineData("git version 2.43.0", false, "Dev needs git-lfs installed")]
    [InlineData("git version 2.34.1", true, "Dev needs git 2.41 or newer installed")]
    [InlineData(null, false, "Dev needs git 2.41 or newer and git-lfs installed")]
    public async Task WhatIsMissingIsSaid(string? git, bool hasLfs, string? expected)
    {
        Mock<IMachine> host = new();
        host.Setup(machine => machine.Run(It.IsAny<MachineCommand>(), It.IsAny<CancellationToken>())).ReturnsAsync((MachineCommand command, CancellationToken _) =>
            command.Arguments[0] == "git"
                ? new CommandResult { ExitCode = git is null ? 127 : 0, Output = git ?? "" }
                : new CommandResult { ExitCode = hasLfs ? 0 : 127 });
        HostTools tools = new(host.Object);

        string? problem = await tools.Problem();

        if (expected is null)
        {
            Assert.Null(problem);
            await tools.Require();
        }
        else
        {
            Assert.StartsWith(expected, problem);
            Assert.Equal(problem, (await Assert.ThrowsAsync<WorkerException>(() => tools.Require())).Message);
        }
    }
}
