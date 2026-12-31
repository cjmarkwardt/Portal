namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class ProviderCliTests
{
    [Theory]
    [InlineData(ProviderKind.Claude, "auth status", null, null)]
    [InlineData(ProviderKind.Claude, "nothing", null, "Claude is not logged in on the server.")]
    [InlineData(ProviderKind.Claude, "nothing", "a-key", null)]
    [InlineData(ProviderKind.Codex, "login status|debug models", null, null)]
    [InlineData(ProviderKind.Codex, "debug models", null, "Codex is not logged in on the server.")]
    [InlineData(ProviderKind.Codex, "login status", null, "The models of Codex could not be read on the server.")]
    public async Task OnlyASignedInToolIsTrustedForItsModels(ProviderKind provider, string succeeds, string? apiKey, string? problem)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        string folder = Directory.CreateTempSubdirectory("devw-").FullName;

        try
        {
            string tool = Path.Combine(folder, "tool");
            string script = $"#!/bin/sh\ncase \"$*\" in {string.Join('|', succeeds.Split('|').Select(arguments => $"'{arguments}'"))}) exit 0;; esac\nexit 1\n";

            // Written by another process: while this one holds a script open, a process another test starts inherits it, and it cannot run.
            using Process writer = Process.Start("/bin/sh", ["-c", "printf '%s' \"$1\" > \"$2\" && chmod u+x \"$2\"", "sh", script, tool]);
            await writer.WaitForExitAsync();

            Assert.Equal(problem, await new ProviderCli().Problem(provider, tool, apiKey, "the server"));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public async Task AMissingToolIsSaidToBeMissing()
        => Assert.Equal("Codex is not installed on the server.", await new ProviderCli().Problem(ProviderKind.Codex, "no-such-tool-anywhere", null, "the server"));
}
