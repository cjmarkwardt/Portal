namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class SecretFilterTests
{
    private readonly SecretFilter filter = new(new Dictionary<string, string> { ["KEY"] = "sekret-value" });

    [Theory]
    [InlineData("key sekret-value end")]
    [InlineData("key sekr|et-value end")]
    [InlineData("key s|e|k|r|e|t|-|v|a|l|u|e| end")]
    public void ASecretSplitBetweenPiecesIsStillMasked(string pieces)
    {
        string shown = string.Concat(pieces.Split('|').Select(filter.Pass)) + filter.Rest();

        Assert.Equal("key *** end", shown);
    }

    [Fact]
    public void OnlyAnEndThatMayStartASecretIsHeldBack()
    {
        Assert.Equal("all of it\n", filter.Pass("all of it\n"));
        Assert.Equal("the ", filter.Pass("the sek"));
        Assert.Equal("sek", filter.Rest());
    }
}
