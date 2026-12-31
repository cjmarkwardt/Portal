namespace Markwardt.Portal.Dev.Tests;

public sealed class DevScriptsTests
{
    [Fact]
    public async Task TheScriptIsAskedForUnderAnAddressOfThisBuild()
    {
        List<string> asked = [];
        Mock<IJSRuntime> runtime = new();
        runtime.Setup(script => script.InvokeAsync<IJSObjectReference>("import", It.IsAny<CancellationToken>(), It.IsAny<object?[]?>()))
            .Callback((string _, CancellationToken _, object?[]? arguments) => asked.Add((string)arguments![0]!))
            .ReturnsAsync(new Mock<IJSObjectReference>().Object);
        await using DevScripts scripts = new(runtime.Object);

        await scripts.Show("first");
        await scripts.Show("second");

        Assert.Equal($"./_content/Markwardt.Portal.Dev.Client/js/dev.js?v={typeof(DevScripts).Assembly.ManifestModule.ModuleVersionId:N}", Assert.Single(asked));
    }
}
