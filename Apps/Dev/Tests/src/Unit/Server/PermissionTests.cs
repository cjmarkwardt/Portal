namespace Markwardt.Portal.Dev.Tests;

public sealed class PermissionTests
{
    [Fact]
    public async Task EveryRowOfTheTableExplainsItself()
    {
        await using Rig rig = await Rig.Create();

        PermissionTable table = await rig.Send("owner", new GetTable { SuiteId = rig.SuiteId });

        Assert.Equal(["Anyone", "Signed in", "Reporter", "Developer", "Manager", "Owner"], table.Columns.Select(column => column.Name));
        Assert.All(table.Rows, row => Assert.False(string.IsNullOrWhiteSpace(row.Tooltip)));
    }

    [Theory]
    [InlineData("reporter", true, false, false, false)]
    [InlineData("developer", true, true, true, false)]
    [InlineData("manager", true, true, true, true)]
    [InlineData("owner", true, true, true, true)]
    public async Task ASuiteStartsWithTheRolesOfThePlan(string user, bool report, bool files, bool ai, bool releases)
    {
        await using Rig rig = await Rig.Create();

        ProductView product = await rig.Send(user, new GetProduct { ProductId = rig.ProductId });

        Assert.Equal(report, product.Can.Contains(PermissionKeys.Report));
        Assert.Equal(files, product.Can.Contains(PermissionKeys.SeeFiles));
        Assert.Equal(ai, product.Can.Contains(PermissionKeys.RunAi));
        Assert.Equal(releases, product.Can.Contains(PermissionKeys.ManageReleases));
    }

    [Theory]
    [InlineData("outsider")]
    [InlineData(null)]
    public async Task WhoHasNoRoleSeesNothingOfAProduct(string? user)
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();

        await Assert.ThrowsAsync<DevException>(() => rig.Send(user, new GetProduct { ProductId = rig.ProductId }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send(user, new GetChange { ChangeId = change }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send(user, new ListFiles { Target = new() { ProductId = rig.ProductId, LineId = rig.LineId }, Path = "" }));
        Assert.Empty(rig.Worker.Of<ListTree>());
    }

    [Fact]
    public async Task WhoMaySeeChangesButNotFilesGetsNoSource()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        await rig.Complete(change);

        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new GetChangedFiles { ChangeId = change }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new ReadFile { Target = new() { ProductId = rig.ProductId, ChangeId = change }, Path = "a.cs" }));

        Assert.Empty(rig.Worker.Of<ReadTreeFile>());
    }

    [Theory]
    [InlineData("reporter")]
    [InlineData("outsider")]
    public async Task OnlyThoseWhoMayRunAiSendPrompts(string user)
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();

        await Assert.ThrowsAsync<DevException>(() => rig.Send(user, new SendPrompt { ChangeId = change, Text = "Do it." }));

        Assert.DoesNotContain(rig.Worker.Of<StartJob>(), job => job.Kind == JobKind.Work);
    }

    [Fact]
    public async Task DisablingAPermissionDisablesThoseThatNeedIt()
    {
        await using Rig rig = await Rig.Create();

        await rig.Send("owner", new SetCell { SuiteId = rig.SuiteId, RoleId = await rig.Role("Developer"), Key = PermissionKeys.SeeFiles, State = CellState.Disabled });

        ProductView product = await rig.Send("developer", new GetProduct { ProductId = rig.ProductId });
        Assert.DoesNotContain(PermissionKeys.SeeFiles, product.Can);
        Assert.DoesNotContain(PermissionKeys.RunAi, product.Can);
    }

    [Fact]
    public async Task TheOwnerRoleCannotBeAltered()
    {
        await using Rig rig = await Rig.Create();
        string owner = await rig.Role("Owner");

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SetCell { SuiteId = rig.SuiteId, RoleId = owner, Key = PermissionKeys.SeeFiles, State = CellState.Disabled }));
    }

    [Fact]
    public async Task AnyoneCannotBeGivenTheRunningOfAi()
    {
        await using Rig rig = await Rig.Create();
        string anyone = await rig.Role("Anyone");

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SetCell { SuiteId = rig.SuiteId, RoleId = anyone, Key = PermissionKeys.RunAi, State = CellState.Enabled }));
    }

    [Fact]
    public async Task AMemberCannotChangeThePermissionsWithoutThePermissionTo()
    {
        await using Rig rig = await Rig.Create();
        string developer = await rig.Role("Developer");

        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new SetCell { SuiteId = rig.SuiteId, RoleId = developer, Key = PermissionKeys.ManageReleases, State = CellState.Enabled }));
    }

    [Fact]
    public async Task EngineKeysAreNeverGivenOut()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new SaveEngine { SuiteId = rig.SuiteId, Engine = new() { Id = "", Name = "Keyed", Provider = ProviderKind.Claude, ApiKey = "secret-key" } });

        EnginesView engines = await rig.Send("owner", new GetEngines { SuiteId = rig.SuiteId });

        Assert.All(engines.Engines, engine => Assert.Null(engine.ApiKey));
        Assert.Contains(engines.Engines, engine => engine.UsesApiKey);
    }
}
