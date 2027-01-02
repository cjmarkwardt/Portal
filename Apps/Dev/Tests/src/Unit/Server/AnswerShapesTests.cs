namespace Markwardt.Portal.Dev.Tests;

public sealed class AnswerShapesTests
{
    [Fact]
    public void AShapeSaysWhatBelongsInEachPropertyAndWhichAreNeeded()
    {
        AnswerShape shape = AnswerShape.Of<LabelAdvice>(new Dictionary<string, IReadOnlyList<string>> { ["labels.edits"] = ["Bug"] });

        JsonElement labels = shape.Schema.GetProperty("properties").GetProperty("labels");
        JsonElement label = labels.GetProperty("items");
        Assert.Equal("object", shape.Schema.GetProperty("type").GetString());
        Assert.Equal("The suggestions, none where the labels already serve.", labels.GetProperty("description").GetString());
        Assert.Equal("The color it is to have, as #rrggbb.", label.GetProperty("properties").GetProperty("color").GetProperty("description").GetString());
        Assert.Equal(["name", "color", "reason"], label.GetProperty("required").EnumerateArray().Select(name => name.GetString()));
        Assert.Equal(["Bug"], shape.Allowed["labels.edits"]);
    }

    [Theory]
    [InlineData("""{"answer":"So."}""", "So.")]
    [InlineData("""{"answer":null}""", null)]
    [InlineData("{}", null)]
    [InlineData("So.", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void OnlyAnAnswerInTheShapeIsRead(string? text, string? expected)
        => Assert.Equal(expected, AnswerShape.Read<HelpAnswer>(text)?.Answer);
}
