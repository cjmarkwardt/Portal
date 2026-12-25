namespace Markwardt.Portal.Tests.Unit;

public sealed class AppPackageTests : IDisposable
{
    private readonly TempFolder folder = new();
    private readonly Mock<IReleaseSource> releases = new();
    private readonly Mock<ICommandRunner> commands = new();

    public AppPackageTests()
        => commands.Setup(c => c.Run("dotnet", It.IsAny<IReadOnlyList<string>>(), default))
            .ReturnsAsync((0, "Microsoft.AspNetCore.App 10.0.4 [/x]\nMicrosoft.NETCore.App 10.0.4 [/x]\n"));

    public void Dispose()
        => folder.Dispose();

    [Fact]
    public async Task AGoodPackageIsUnpacked()
    {
        PortalManifest manifest = await Fetch(Files());

        Assert.Equal("notes", manifest.Id);
        Assert.True(File.Exists(folder.File("out/App.dll")));
        Assert.False(File.Exists(folder.File("out.zip")));
    }

    [Theory]
    [InlineData("portal-app.json", null)]
    [InlineData("portal-app.json", "{}")]
    [InlineData("App.dll", null)]
    [InlineData("App.runtimeconfig.json", null)]
    [InlineData("App.runtimeconfig.json", "{}")]
    [InlineData("App.runtimeconfig.json", """{"runtimeOptions":{"framework":{"name":"Microsoft.AspNetCore.App","version":"11.0.0"}}}""")]
    public async Task ABrokenPackageIsRefused(string file, string? replacement)
    {
        Dictionary<string, byte[]> files = Files();
        if (replacement is null)
        {
            files.Remove(file);
        }
        else
        {
            files[file] = Encoding.UTF8.GetBytes(replacement);
        }

        await Assert.ThrowsAsync<PortalException>(() => Fetch(files));
    }

    [Fact]
    public async Task APackageCannotWriteOutsideItsFolder()
    {
        Dictionary<string, byte[]> files = Files();
        files["../escaped"] = [1];

        await Assert.ThrowsAsync<PortalException>(() => Fetch(files));
        Assert.False(File.Exists(folder.File("escaped")));
    }

    [Fact]
    public async Task AReleaseNeedsAPackage()
    {
        AppPackage package = new(releases.Object, commands.Object, Make.Config() with { DotnetPath = "dotnet" });

        await Assert.ThrowsAsync<PortalException>(() => package.Fetch(new ReleaseInfo { Version = "1.0.0" }, folder.File("out")));
        Assert.Equal("dotnet", package.Dotnet);
        Assert.EndsWith("dotnet", new AppPackage(releases.Object, commands.Object, Make.Config()).Dotnet);
    }

    private Dictionary<string, byte[]> Files()
        => new()
        {
            ["portal-app.json"] = Encoding.UTF8.GetBytes("""{"id":"notes","name":"Notes","entry":"App.dll"}"""),
            ["App.dll"] = [1, 2, 3],
            ["App.runtimeconfig.json"] = Encoding.UTF8.GetBytes("""{"runtimeOptions":{"frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.AspNetCore.App","version":"10.0.0"}]}}"""),
        };

    private Task<PortalManifest> Fetch(Dictionary<string, byte[]> files)
    {
        byte[] zip = Make.Zip(files);
        releases.Setup(r => r.Download(It.IsAny<ReleaseAsset>(), It.IsAny<string>(), default))
            .Returns<ReleaseAsset, string, CancellationToken>((_, path, _) => File.WriteAllBytesAsync(path, zip));
        ReleaseInfo release = new() { Version = "1.0.0", Assets = [new ReleaseAsset { Name = "app.zip", Url = "u", ApiUrl = "a", Size = zip.Length }] };
        return new AppPackage(releases.Object, commands.Object, Make.Config() with { DotnetPath = "dotnet" }).Fetch(release, folder.File("out"));
    }
}
