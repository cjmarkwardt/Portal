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
              "setup": "Scripts/Setup.cs",
              "check": "Check.cs",
              "build": "Build.cs",
              "deploy": "Deploy.cs",
              "actions": { "Seed Data": "Scripts/Seed.cs", "build": "open.cs" }
            }
            """);

        Assert.Null(file.Problem);
        Assert.Equal(("Scripts/Setup.cs", "Check.cs", "Build.cs", "Deploy.cs"), (file.Setup, file.Check, file.Build, file.Deploy));
        Assert.Equal([("Seed Data", "Scripts/Seed.cs"), ("build", "open.cs")], file.Actions.Select(action => (action.Name, action.Script)));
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
    [InlineData("""{"chek":"a.cs"}""", "unknown property")]
    [InlineData("""{"publish":"a.cs"}""", "unknown property")]
    [InlineData("""{"check":"a.cs","check":"b.cs"}""", "twice")]
    [InlineData("""{"check":{"script":"a.cs"}}""", "not the path")]
    [InlineData("""{"check":"../a.cs"}""", "not the path")]
    [InlineData("""{"build":"/a.cs"}""", "not the path")]
    [InlineData("""{"deploy":"a.sh"}""", "not the path")]
    [InlineData("""{"actions":[]}""", "not an object")]
    [InlineData("""{"actions":{"A":{"script":"a.cs"}}}""", "not the path")]
    [InlineData("""{"actions":{" ":"a.cs"}}""", "needs a name")]
    [InlineData("""{"actions":{"A":"a.cs","a":"b.cs"}}""", "Two actions")]
    [InlineData("""{"actions":{"\uD800":"a.cs"}}""", "not valid")]
    public void WhatIsWrongWithAFileIsSaidAndItDefinesNothing(string text, string problem)
    {
        ActionsFile file = reader.Parse(text);

        Assert.Contains(problem, file.Problem, StringComparison.Ordinal);
        Assert.Null(file.Check);
        Assert.Empty(file.Actions);
    }
}
