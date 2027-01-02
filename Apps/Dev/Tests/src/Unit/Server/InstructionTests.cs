namespace Markwardt.Portal.Dev.Tests;

public sealed class InstructionTests
{
    [Fact]
    public async Task TheAiIsGivenTheInstructionsOfTheKindOfWorkItDoes()
    {
        await using Rig rig = await Rig.Create();
        await Save(rig, InstructionKind.Work, "Use tabs.");
        await Save(rig, InstructionKind.Work, "Only here.", rig.ProductId);
        await Save(rig, InstructionKind.Merge, "Be careful.");
        await Save(rig, InstructionKind.Update, "Keep both.");
        await Save(rig, InstructionKind.Reports, "Short titles.");
        string change = await rig.Report();
        string titling = rig.Job(change, JobKind.Title).Instructions;

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });

        RigJob work = rig.Job(change);
        Assert.Contains("Use tabs.", work.Instructions, StringComparison.Ordinal);
        Assert.Contains("Only here.", work.Instructions, StringComparison.Ordinal);
        Assert.DoesNotContain("Be careful.", work.Instructions, StringComparison.Ordinal);
        Assert.DoesNotContain("Keep both.", work.Instructions, StringComparison.Ordinal);
        Assert.Contains("Short titles.", titling, StringComparison.Ordinal);
        Assert.DoesNotContain("Use tabs.", titling, StringComparison.Ordinal);

        await rig.Complete(change);
        await rig.Send("developer", new SetComplete { ChangeId = change, Complete = true });
        await rig.Send("developer", new MergeChange { ChangeId = change });

        RigJob merge = rig.Job(change, JobKind.Merge);
        Assert.Contains("Use tabs.", merge.Instructions, StringComparison.Ordinal);
        Assert.Contains("Be careful.", merge.Instructions, StringComparison.Ordinal);
        Assert.True(merge.MayReject);
    }

    [Fact]
    public async Task InstructionsAreReadByThoseWhoRunAiWorkAndEditedByManagers()
    {
        await using Rig rig = await Rig.Create();
        await Save(rig, InstructionKind.Work, "Use tabs.");
        await Save(rig, InstructionKind.Work, "Only here.", rig.ProductId);

        InstructionsView product = await rig.Send("developer", new GetInstructions { SuiteId = rig.SuiteId, ProductId = rig.ProductId });
        Assert.Equal("Only here.", product.Texts[InstructionKind.Work]);
        Assert.Equal("Use tabs.", product.Suite[InstructionKind.Work]);
        Assert.False(product.CanEdit);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new SaveInstruction { SuiteId = rig.SuiteId, Kind = InstructionKind.Work, Text = "Mine." }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new GetInstructions { SuiteId = rig.SuiteId }));

        await Save(rig, InstructionKind.Work, " ");

        Assert.Empty((await rig.Send("manager", new GetInstructions { SuiteId = rig.SuiteId })).Texts);
    }

    [Fact]
    public async Task ARejectedChangeIsMergedOnlyByAManagerUntilItsFilesAreAlteredAgain()
    {
        await using Rig rig = await Rig.Create();
        await Save(rig, InstructionKind.Merge, "Reject secrets.");
        string change = await Completed(rig);
        await rig.Send("developer", new MergeChange { ChangeId = change });
        rig.Worker.Emit(rig.Job(change, JobKind.Merge).JobId, WorkerEventKind.Failed, item => item with { Text = "Rejected: It leaks.", Report = new() { Rejection = "It leaks." } });
        await rig.Pump();

        ChangeView rejected = await rig.Change(change);
        Assert.Equal((ChangeState.Failed, "It leaks."), (rejected.Summary.State, rejected.RejectionReason));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new MergeChange { ChangeId = change }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new MergeChange { ChangeId = change, Despite = true }));

        // Being marked incomplete and complete again does not lift it, and it does not merge by itself.
        await rig.Send("developer", new SetComplete { ChangeId = change, Complete = false });
        await rig.Send("developer", new SetComplete { ChangeId = change, Complete = true });
        await rig.Send("developer", new SetAuto { ChangeId = change, AutoComplete = false, AutoMerge = true });
        Assert.Equal(ChangeState.Complete, (await rig.Change(change)).Summary.State);

        await rig.Send("manager", new MergeChange { ChangeId = change, Despite = true });

        Assert.False(rig.Job(change, JobKind.Merge).MayReject);
        await rig.Complete(change, JobKind.Merge);
        Assert.Equal((ChangeState.Merged, (string?)null), ((await rig.Change(change)).Summary.State, (await rig.Change(change)).RejectionReason));
    }

    [Fact]
    public async Task AMergeByARunnerThatCannotSayItWasRejectedIsDoneAgain()
    {
        await using Rig rig = await Rig.Create();
        await Save(rig, InstructionKind.Merge, "Reject secrets.");
        string change = await Completed(rig);
        await rig.Send("developer", new MergeChange { ChangeId = change });
        string first = rig.Job(change, JobKind.Merge).JobId;

        await rig.Get<IRunnerService>().Finish(rig.Runner.Id, new() { JobId = first, Success = true, Summary = "REJECT: It leaks.", Tokens = 40 });
        await rig.Pump();

        Assert.NotEqual(ChangeState.Merged, (await rig.Change(change)).Summary.State);
        Assert.NotEqual(first, rig.Job(change, JobKind.Merge).JobId);
        Assert.Equal(40, await rig.Store.Run(() => rig.Store.Global.Engines.Find(rig.EngineId)!.Uses.Sum(use => use.Tokens)));
        await rig.Complete(change, JobKind.Merge);
        Assert.Equal(ChangeState.Merged, (await rig.Change(change)).Summary.State);
    }

    [Fact]
    public async Task AlteringTheFilesOfARejectedChangeHasItLookedAtAfresh()
    {
        await using Rig rig = await Rig.Create();
        await Save(rig, InstructionKind.Merge, "Reject secrets.");
        string change = await Completed(rig);
        await rig.Send("developer", new MergeChange { ChangeId = change });
        rig.Worker.Emit(rig.Job(change, JobKind.Merge).JobId, WorkerEventKind.Failed, item => item with { Text = "Rejected: It leaks.", Report = new() { Rejection = "It leaks." } });
        await rig.Pump();

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Take the secret out." });
        await rig.Complete(change);

        Assert.Null((await rig.Change(change)).RejectionReason);
    }

    [Fact]
    public async Task WhatWasSwitchedOnOfTheNamedItemsIsCarriedIntoTheInstructionsForWork()
    {
        await using Rig rig = await Rig.Create();
        SuiteState suite = rig.Store.Suite(rig.SuiteId)!;
        await rig.Store.Run(() => suite.Data.Instructions =
        [
            new() { Id = "a", Name = "Style", Text = "Use tabs.", DefaultOn = true },
            new() { Id = "b", Name = "Never", Text = "Not this.", DefaultOn = false, OffLineIds = [rig.LineId] },
        ]);

        await rig.Store.Run(() => rig.Get<IAccessUpgrade>().Apply(suite));

        Assert.Equal("## Style\nUse tabs.", suite.Data.Guides[InstructionKind.Work]);
    }

    private static async Task<string> Completed(Rig rig)
    {
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        await rig.Complete(change);
        await rig.Send("developer", new SetComplete { ChangeId = change, Complete = true });
        return change;
    }

    private static Task Save(Rig rig, InstructionKind kind, string text, string? productId = null)
        => rig.Send("manager", new SaveInstruction { SuiteId = rig.SuiteId, ProductId = productId, Kind = kind, Text = text });
}
