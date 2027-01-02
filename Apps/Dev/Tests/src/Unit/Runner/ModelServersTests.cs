namespace Markwardt.Portal.Dev.Tests;

/// <summary>The commands that start model servers, which only the runner's own command sets.</summary>
public sealed class ModelServersTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("devr-").FullName;

    private RunnerPaths Paths => new(folder);

    public void Dispose()
        => Directory.Delete(folder, true);

    [Theory]
    [InlineData("http://localhost:11434")]
    [InlineData("http://127.0.0.1:11434/v1")]
    [InlineData("http://LOCALHOST:11434/")]
    [InlineData(null)]
    public async Task AServerIsFoundHoweverItsAddressIsWritten(string? server)
    {
        ModelServers servers = new(Paths);

        await servers.Set("http://localhost:11434/v1/", " ollama serve ");

        Assert.Equal("ollama serve", await servers.Find(server));
        Assert.Null(await servers.Find("http://localhost:1234"));
    }

    [Fact]
    public async Task TheCommandSetsListsAndRemovesThem()
    {
        StringWriter output = new();
        Cli cli = new(Paths, output);

        Assert.Equal(0, await cli.Run(["model-server", "http://localhost:1234", "lms server start"]));
        Assert.Equal("lms server start", await new ModelServers(Paths).Find("http://localhost:1234"));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Paths.ModelServers));
        }

        Assert.Equal(0, await cli.Run(["model-server"]));
        Assert.Contains("http://localhost:1234  lms server start", output.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, await cli.Run(["model-server", "http://localhost:1234", ""]));
        Assert.Null(await new ModelServers(Paths).Find("http://localhost:1234"));
    }

    [Fact]
    public async Task WhatIsNoAddressIsRefused()
    {
        StringWriter output = new();

        Assert.Equal(1, await new Cli(Paths, output).Run(["model-server", "localhost", "ollama serve"]));
        Assert.Contains("not the address of a model server", output.ToString(), StringComparison.Ordinal);
    }
}
