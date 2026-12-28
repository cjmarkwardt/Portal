namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class ActionsReaderTests
{
    private readonly ActionsReader reader = new(Mock.Of<IGit>());

    [Fact]
    public void EveryPartOfTheFileIsRead()
    {
        ActionsFile file = reader.Parse("\uFEFF" + """
            {
              "$schema": "https://example.test/actions.schema.json",
              "setup": { "script": "Scripts/Setup.cs" },
              "check": { "script": "Check.cs" },
              "publish": { "script": "Publish.cs" },
              "actions": [
                { "name": " Seed Data ", "script": "Scripts/Seed.cs", "server": true },
                { "name": "Open", "script": "open.cs", "server": false }
              ]
            }
            """);

        Assert.Null(file.Problem);
        Assert.Equal(("Scripts/Setup.cs", "Check.cs", "Publish.cs"), (file.Setup, file.Check, file.Publish));
        Assert.Equal([("Seed Data", "Scripts/Seed.cs", true), ("Open", "open.cs", false)], file.Actions.Select(action => (action.Name, action.Script, action.IsRemote)));
    }

    [Fact]
    public void AnEmptyObjectDefinesNothing()
    {
        ActionsFile file = reader.Parse("{}");

        Assert.Null(file.Problem);
        Assert.Null(file.Check);
        Assert.Empty(file.Actions);
    }

    [Theory]
    [InlineData("nothing", "not valid JSON")]
    [InlineData("[]", "not an object")]
    [InlineData("""{"chek":{"script":"a.cs"}}""", "unknown property")]
    [InlineData("""{"check":{"script":"a.cs"},"check":{"script":"b.cs"}}""", "twice")]
    [InlineData("""{"check":{"script":"a.cs","server":false}}""", "unknown property")]
    [InlineData("""{"check":{}}""", "needs a \"script\"")]
    [InlineData("""{"check":{"script":"../a.cs"}}""", "needs a \"script\"")]
    [InlineData("""{"check":{"script":"/a.cs"}}""", "needs a \"script\"")]
    [InlineData("""{"check":{"script":"a.sh"}}""", "needs a \"script\"")]
    [InlineData("""{"actions":{}}""", "not a list")]
    [InlineData("""{"actions":[{"script":"a.cs","server":true}]}""", "needs a \"name\"")]
    [InlineData("""{"actions":[{"name":"A","script":"a.cs"}]}""", "needs \"server\"")]
    [InlineData("""{"actions":[{"name":"publish","script":"a.cs","server":true}]}""", "special action")]
    [InlineData("""{"actions":[{"name":"A","script":"a.cs","server":true},{"name":"a","script":"b.cs","server":true}]}""", "Two actions")]
    [InlineData("""{"actions":[{"name":"\uD800","script":"a.cs","server":true}]}""", "not valid")]
    public void WhatIsWrongWithAFileIsSaidAndItDefinesNothing(string text, string problem)
    {
        ActionsFile file = reader.Parse(text);

        Assert.Contains(problem, file.Problem, StringComparison.Ordinal);
        Assert.Null(file.Check);
        Assert.Empty(file.Actions);
    }
}
