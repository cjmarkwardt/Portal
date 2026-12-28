namespace Markwardt.Portal.Dev.Tests;

public sealed class ModelCatalogTests
{
    private readonly IReadOnlyList<ModelOption> offered =
    [
        new() { Name = "opus", Efforts = ["low", "medium", "high"] },
        new() { Name = "opus 5.6", Efforts = ["low", "medium", "high"] },
        new() { Name = "opus 4.5", Efforts = ["low", "high"] },
        new() { Name = "haiku", Efforts = [] },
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

    [Fact]
    public void ANewEngineStartsWithEveryFamilyAtItsNewest()
        => Assert.Equal(["opus", "haiku"], offered.Newest().Select(model => model.Name));

    [Fact]
    public void AddingTakesANewFamilyBeforeAnotherVersion()
    {
        Assert.Equal("haiku", offered.Next([offered[0]])!.Name);
        Assert.Equal("opus 5.6", offered.Next([offered[0], offered[3]])!.Name);
        Assert.Null(offered.Next(offered));
        Assert.Equal("opus 5.6", offered.Next([offered[0]], "opus")!.Name);
    }

    [Fact]
    public void SwitchingKeepsAChoiceOfEffortsButNotAllOfThem()
    {
        Assert.Equal(["low", "medium", "high"], offered.Switch(offered[2], offered[1]).Efforts);
        Assert.Equal(["high"], offered.Switch(offered[1] with { Efforts = ["medium", "high"] }, offered[2]).Efforts);
        Assert.Equal(["low", "high"], offered.Switch(offered[1] with { Efforts = ["medium"] }, offered[2]).Efforts);
    }

    [Fact]
    public void EffortsAreAllowedInTheProvidersOrder()
    {
        ModelOption model = offered.Allow(offered[0] with { Efforts = ["high"] }, "low", true);

        Assert.Equal(["low", "high"], model.Efforts);
        Assert.Equal(["low"], offered.Allow(model, "high", false).Efforts);
    }
}
