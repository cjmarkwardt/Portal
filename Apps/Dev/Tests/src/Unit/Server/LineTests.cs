namespace Markwardt.Portal.Dev.Tests;

public sealed class LineTests
{
    private static Task Set(Rig rig, string lineId, LifeState state, string user = "manager")
        => rig.Send(user, new SetLineState { LineId = lineId, State = state });

    private static async Task<IReadOnlyList<LineSummary>> Lines(Rig rig)
        => (await rig.Send("owner", new GetProduct { ProductId = rig.ProductId })).Lines;

    // A second product with one line, which the rig's line uses.
    private static async Task<(string ProductId, string LineId)> Library(Rig rig)
    {
        string product = (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Library", Kind = ProductKind.Maintained })).Id;
        string line = (await rig.Send("owner", new GetProduct { ProductId = product })).Lines[0].Id;
        await rig.Send("manager", new SetLineUses { LineId = rig.LineId, UsedLineIds = [line] });
        return (product, line);
    }

    [Fact]
    public async Task ALineIsRetiredAndRestored()
    {
        await using Rig rig = await Rig.Create();

        await Set(rig, rig.LineId, LifeState.Retired);

        Assert.Equal(LifeState.Retired, Assert.Single(await Lines(rig)).State);
        LineView line = await rig.Send("owner", new GetLine { LineId = rig.LineId });
        Assert.Equal((LifeState.Retired, LifeState.Retired), (line.State, line.Line.State));
        Assert.Empty((await rig.Send("owner", new SuggestLines { ProductId = rig.ProductId, Version = "0.1" })).Lines);

        await Set(rig, rig.LineId, LifeState.Active);

        Assert.Equal(LifeState.Active, Assert.Single(await Lines(rig)).State);
        await rig.Report();
    }

    [Fact]
    public async Task NothingNewStartsOnARetiredLine()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await Set(rig, rig.LineId, LifeState.Retired);

        await Assert.ThrowsAsync<DevException>(() => rig.Report());
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", new MakeRelease { LineId = rig.LineId, Notes = "" }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", new SetLineUses { LineId = rig.LineId, UsedLineIds = [] }));

        // What only keeps track goes on.
        await rig.Send("developer", new AddComment { ChangeId = change, Text = "Noted." });
    }

    [Fact]
    public async Task AChangeLeavesARetiredLineAndNoneMovesOntoIt()
    {
        await using Rig rig = await Rig.Create();
        string moved = await rig.Report();
        string next = (await rig.Send("manager", new CreateLine { ProductId = rig.ProductId, Major = 0 })).Id;
        await Set(rig, rig.LineId, LifeState.Retired);

        await rig.Send("developer", new SetLine { ChangeId = moved, LineId = next });

        Assert.Equal(next, (await rig.Change(moved)).Summary.LineId);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new SetLine { ChangeId = moved, LineId = rig.LineId }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new Replicate { ChangeId = moved, LineId = rig.LineId }));
    }

    [Fact]
    public async Task AMajorLineIsRetiredAndRestoredWithAllItsMinorLines()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("manager", new CreateLine { ProductId = rig.ProductId, Major = 0 });
        await rig.Send("manager", new CreateLine { ProductId = rig.ProductId, Major = null });
        SetMajorState retire = new() { ProductId = rig.ProductId, Major = 0, State = LifeState.Retired };

        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", retire));
        await rig.Send("manager", retire);

        Assert.Equal([("1.0", LifeState.Active), ("0.2", LifeState.Retired), ("0.1", LifeState.Retired)], (await Lines(rig)).Select(line => (line.Name, line.State)));

        await rig.Send("manager", retire with { State = LifeState.Active });

        Assert.All(await Lines(rig), line => Assert.Equal(LifeState.Active, line.State));
    }

    [Fact]
    public async Task AMajorLineWithAMinorLineInUseStaysWhole()
    {
        await using Rig rig = await Rig.Create();
        (string library, string _) = await Library(rig);
        string used = (await rig.Send("manager", new CreateLine { ProductId = library, Major = 0 })).Id;
        await rig.Send("manager", new SetLineUses { LineId = rig.LineId, UsedLineIds = [used] });

        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", new SetMajorState { ProductId = library, Major = 0, State = LifeState.Retired }));

        Assert.All((await rig.Send("owner", new GetProduct { ProductId = library })).Lines, line => Assert.Equal(LifeState.Active, line.State));
    }

    [Fact]
    public async Task OnlyManagersRetireLines()
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => Set(rig, rig.LineId, LifeState.Retired, "developer"));
    }

    [Fact]
    public async Task ARollingProductsLineIsNotRetired()
    {
        await using Rig rig = await Rig.Create(ProductKind.Rolling);

        await Assert.ThrowsAsync<DevException>(() => Set(rig, rig.LineId, LifeState.Retired));
    }

    [Fact]
    public async Task ALineWithAIWorkUnderWayIsNotRetired()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });

        await Assert.ThrowsAsync<DevException>(() => Set(rig, rig.LineId, LifeState.Retired));

        await rig.Complete(change);
        await Set(rig, rig.LineId, LifeState.Retired);
    }

    [Fact]
    public async Task ALineInUseIsNotRetiredAndOneThatUsesARetiredLineIsNotRestored()
    {
        await using Rig rig = await Rig.Create();
        (_, string used) = await Library(rig);

        DevException refused = await Assert.ThrowsAsync<DevException>(() => Set(rig, used, LifeState.Retired));
        Assert.Contains("App 0.1", refused.Message, StringComparison.Ordinal);

        await Set(rig, rig.LineId, LifeState.Retired);
        await Set(rig, used, LifeState.Retired);
        await Assert.ThrowsAsync<DevException>(() => Set(rig, rig.LineId, LifeState.Active));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", new CreateLine { ProductId = rig.ProductId, Major = 0 }));

        await Set(rig, used, LifeState.Active);
        await Set(rig, rig.LineId, LifeState.Active);
    }

    [Fact]
    public async Task WhatOnlyARetiredLineUsesCanBeRetired()
    {
        await using Rig rig = await Rig.Create();
        (string library, _) = await Library(rig);
        await Set(rig, rig.LineId, LifeState.Retired);

        await rig.Send("owner", new SetProductState { ProductId = library, State = LifeState.Retired });

        await Assert.ThrowsAsync<DevException>(() => Set(rig, rig.LineId, LifeState.Active));
    }

    [Fact]
    public async Task ACycleOfARetiredLineMakesNoChanges()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("developer", new SaveCycle { Cycle = new() { Id = "", ProductId = rig.ProductId, LineId = rig.LineId, Name = "Tidy", Text = "Tidy up.", IntervalMinutes = 1 } });
        await Set(rig, rig.LineId, LifeState.Retired);

        await rig.Tick();

        CycleInfo cycle = Assert.Single((await rig.Send("owner", new GetProduct { ProductId = rig.ProductId })).Cycles);
        Assert.Equal(("Its line is retired.", 0), (cycle.Problem, cycle.Runs));
    }
}
