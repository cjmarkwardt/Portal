namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class IsolationTests
{
    // Of the script, only the lines about the record are run, which need no rights: the rest would change this computer.
    [Fact]
    public async Task RunningTheSetupByHandRecordsThatTheFirewallWasOpened()
    {
        string folder = Directory.CreateTempSubdirectory("devw-").FullName;

        try
        {
            Mock<IMachine> host = new();
            host.Setup(item => item.Run(It.IsAny<MachineCommand>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((MachineCommand command, CancellationToken _) => new CommandResult { ExitCode = command.Arguments[0] == "sudo" ? 1 : 0, Output = "default,btrfs" });
            Isolation isolation = new(new() { Socket = "s", Data = folder }, host.Object, Mock.Of<IIncus>());

            IsolationSetup asked = await isolation.SetUp();
            string marker = Path.Combine(folder, "isolation-firewall");
            string[] lines = [.. (await File.ReadAllLinesAsync(Path.Combine(folder, "isolation-setup.sh"))).Where(line => line.Contains(marker, StringComparison.Ordinal))];
            using (System.Diagnostics.Process shell = System.Diagnostics.Process.Start("/bin/sh", ["-c", string.Join('\n', lines)]))
            {
                await shell.WaitForExitAsync();
                Assert.Equal(0, shell.ExitCode);
            }

            Assert.NotNull(asked.ManualCommand);
            Assert.False(asked.Checks.Single(check => check.Name == "Firewall").IsMet);
            Assert.True((await isolation.Check()).Checks.Single(check => check.Name == "Firewall").IsMet);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
