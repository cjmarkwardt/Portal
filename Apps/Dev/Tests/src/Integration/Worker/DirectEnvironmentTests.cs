namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class DirectEnvironmentTests
{
    // Only reads who the command is: trying a signal here would end the tests if the command were not kept apart.
    [Fact]
    public async Task ACommandHasASessionAndAParentOfItsOwn()
    {
        await using DirectEnvironment environment = new(Path.GetTempPath(), null);

        using System.Diagnostics.Process process = environment.Start(".", "cut -d' ' -f6 /proc/$$/stat; echo $PPID");
        string[] lines = (await process.StandardOutput.ReadToEndAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        await process.WaitForExitAsync();

        string own = (await File.ReadAllTextAsync("/proc/self/stat")).Split(") ")[^1].Split(' ')[3];
        Assert.Equal(0, process.ExitCode);
        Assert.Equal(2, lines.Length);
        Assert.NotEqual(own, lines[0]);
        Assert.NotEqual(Environment.ProcessId.ToString(), lines[1]);
    }

    [Fact]
    public async Task ACommandFindsTheSessionsTemporaryFolder()
    {
        await using DirectEnvironment environment = new(Path.GetTempPath(), null);

        using System.Diagnostics.Process process = environment.Start(".", "printf %s \"$LIVEAI_TEMP\"", "/some/folder");

        Assert.Equal("/some/folder", await process.StandardOutput.ReadToEndAsync());
    }
}
