namespace Markwardt.Portal.Tests.Unit;

public sealed class BundleTests
{
    private readonly Mock<IReleaseSource> releases = new();
    private readonly Bundle bundle;

    public BundleTests()
    {
        bundle = new(releases.Object, Make.Config());
    }

    [Fact]
    public async Task TheModulesOfAReleaseAreItsAssemblies()
    {
        Release("tasks.dll:Tasks", "notes.dll", "Markwardt.Portal", "THIRD-PARTY-NOTICES.txt");

        IReadOnlyList<BundledModule> modules = await bundle.Modules("1.0.0");

        Assert.Equal([("notes", "notes", "notes.dll"), ("tasks", "Tasks", "tasks.dll")], modules.Select(module => (module.Id, module.Name, module.Asset)));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public async Task AReleaseIsKeptOnceItIsComplete(bool complete, int asked)
    {
        Release(complete ? ["notes.dll", "Markwardt.Portal"] : ["notes.dll"]);

        await bundle.Modules("1.0.0");
        await bundle.Modules("1.0.0");

        releases.Verify(r => r.Tagged("cjmarkwardt/Portal", "1.0.0", It.IsAny<CancellationToken>()), Times.Exactly(asked));
    }

    [Fact]
    public async Task AVersionWithoutAReleaseHasNoModules()
    {
        Assert.Empty(await bundle.Modules("1.0.0"));
        Assert.Null(await bundle.Release("1.0.0"));
    }

    // Each file is written as name or name:label.
    private void Release(params string[] files)
        => releases.Setup(r => r.Tagged("cjmarkwardt/Portal", "1.0.0", It.IsAny<CancellationToken>())).ReturnsAsync(new ReleaseInfo
        {
            Version = "1.0.0",
            Assets = [.. files.Select(file => file.Split(':')).Select(parts => new ReleaseAsset { Name = parts[0], Label = parts.ElementAtOrDefault(1), Url = "url", ApiUrl = "api", Size = 1 })],
        });
}
