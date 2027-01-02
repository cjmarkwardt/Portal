namespace Markwardt.Portal.Dev.Tests;

public sealed class ModelOptionTests
{
    private readonly IReadOnlyList<ModelOption> models =
    [
        new() { Name = "opus", Efforts = ["low", "medium", "high"] },
        new() { Name = "sonnet", Efforts = ["low", "high"] },
    ];

    [Theory]
    [InlineData("opus", "opus", null)]
    [InlineData("opus 5.6", "opus", "5.6")]
    [InlineData("my model", "my model", null)]
    public void AModelSaysItsFamilyAndVersion(string name, string family, string? version)
    {
        ModelOption model = new() { Name = name };

        Assert.Equal((family, version), (model.Family, model.Version));
    }

    [Theory]
    [InlineData("sonnet", "Sonnet")]
    [InlineData("opus 5.6", "Opus 5.6")]
    [InlineData("gpt-5.5-codex", "GPT-5.5-Codex")]
    [InlineData("xhigh", "XHigh")]
    [InlineData("llama3.2:3b", "Llama3.2:3b")]
    [InlineData("", "")]
    public void ANameIsShownWithItsWordsCapitalized(string name, string shown)
        => Assert.Equal(shown, name.Capitalized);

    [Theory]
    [InlineData(null, null, "sonnet", null, "sonnet", "low")]
    [InlineData(null, null, "sonnet", "high", "sonnet", "high")]
    [InlineData(null, null, null, null, "opus", "medium")]
    [InlineData("opus", null, "sonnet", "high", "opus", "high")]
    [InlineData("gone", "gone", "sonnet", "high", "sonnet", "high")]
    public void WhatIsNotAskedForIsTheEnginesDefault(string? model, string? effort, string? defaultModel, string? defaultEffort, string runs, string at)
        => Assert.Equal((runs, at), models.Settings(model, effort, defaultModel, defaultEffort));

    [Fact]
    public void WithoutModelsToGoByWhatIsAskedForStands()
        => Assert.Equal(("any", "high"), Array.Empty<ModelOption>().Settings("any", "high", "other", "low"));

    [Theory]
    [InlineData("@strong", true, "Strong")]
    [InlineData("opus", false, "Opus")]
    [InlineData(null, false, null)]
    public void AGeneralChoiceIsToldFromANameAndShownWithoutItsMark(string? name, bool isGeneral, string? shown)
        => Assert.Equal((isGeneral, shown), (name.IsGeneral, name?.Capitalized));
}
