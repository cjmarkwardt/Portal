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
    public void WhatTheEngineHasStaysListedWithItsFamily()
    {
        IReadOnlyList<ModelOption> listed = offered.Listed([new() { Name = "opus 3" }, offered[0], new() { Name = "old" }]);

        Assert.Equal(["opus", "opus 5.6", "opus 4.5", "opus 3", "haiku", "old"], listed.Select(model => model.Name));
    }

    [Fact]
    public void ModelsAreSwitchedOnAndOffInTheListedOrder()
    {
        IReadOnlyList<ModelOption> chosen = offered.Enable([offered[3]], offered[1], true);

        Assert.Equal(["opus 5.6", "haiku"], chosen.Select(model => model.Name));
        Assert.Equal(offered[1].Efforts, chosen[0].Efforts);
        Assert.Equal(["haiku"], offered.Enable(chosen, chosen[0], false).Select(model => model.Name));
    }

    [Fact]
    public void EffortsAreAllowedInTheProvidersOrder()
    {
        ModelOption model = offered.Allow(offered[0] with { Efforts = ["high"] }, "low", true);

        Assert.Equal(["low", "high"], model.Efforts);
        Assert.Equal(["low"], offered.Allow(model, "high", false).Efforts);
    }
}
