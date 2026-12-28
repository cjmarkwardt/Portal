namespace Markwardt.Portal.Dev.Tests;

public sealed class DescriptionTests
{
    private static async Task<string> Label(Rig rig, string name)
        => (await rig.Send("owner", new SaveLabel { SuiteId = rig.SuiteId, Label = new() { Id = "", Name = name, Color = "red" } })).Id;

    private static async Task<IReadOnlyList<Label>> Labels(Rig rig)
        => (await rig.Send("owner", new GetSuite { SuiteId = rig.SuiteId })).Labels;

    private static async Task<(string Title, string[] Labels)> Described(Rig rig, string id)
    {
        ChangeSummary change = (await rig.Change(id)).Summary;
        IReadOnlyList<Label> labels = await Labels(rig);
        return (change.Title, [.. change.LabelIds.Select(label => labels.Single(item => item.Id == label).Name).Order()]);
    }

    [Fact]
    public async Task AReportIsGivenATitleAndOnlyLabelsThereAre()
    {
        await using Rig rig = await Rig.Create();
        await Label(rig, "Bug");
        string id = await rig.Report(text: "The list does not sort.");
        StartJob asked = rig.Job(id, JobKind.Title);

        await rig.Complete(id, JobKind.Title, "CHANGE-TITLE: Sort the list\nCHANGE-LABELS: bug, user interface");

        Assert.Contains("CHANGE-TITLE:", asked.Prompt, StringComparison.Ordinal);
        Assert.Contains("The labels there are: Bug.", asked.Prompt, StringComparison.Ordinal);
        Assert.EndsWith("\n\nThe list does not sort.", asked.Prompt, StringComparison.Ordinal);
        (string title, string[] labels) = await Described(rig, id);
        Assert.Equal("Sort the list", title);
        Assert.Equal(["Bug"], labels);
        Assert.Single(await Labels(rig));
    }

    [Fact]
    public async Task FinishedWorkRevisesThemAndItsReplyLosesTheLines()
    {
        await using Rig rig = await Rig.Create();
        await Label(rig, "Bug");
        await Label(rig, "Feature");
        string id = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Fix it." });
        await rig.Complete(id, summary: "Done.\n\nCHANGE-TITLE: First go\nCHANGE-LABELS: Bug");

        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Add an option too." });
        await rig.Complete(id, summary: "Added.\n**CHANGE-TITLE:** An option to sort\n**CHANGE-LABELS:** Feature");

        (string title, string[] labels) = await Described(rig, id);
        Assert.Equal("An option to sort", title);
        Assert.Equal(["Feature"], labels);
        Assert.Contains("CHANGE-LABELS:", rig.Job(id).Instructions, StringComparison.Ordinal);
        Assert.Equal(["Done.", "Added."], (await rig.Change(id)).Thread.Where(entry => entry.Kind == ThreadEntryKind.Summary).Select(entry => entry.Text));

        // The title asked for from the report is no longer wanted.
        Assert.Single(rig.Worker.Of<CancelJob>(), job => job.JobId == rig.Job(id, JobKind.Title).JobId);
    }

    [Fact]
    public async Task AReplyWithoutTheLinesLeavesTheChangeAsItWas()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Report(text: "The list does not sort.");
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Fix it." });

        await rig.Complete(id);

        (string title, string[] labels) = await Described(rig, id);
        Assert.Equal("The list does not sort.", title);
        Assert.Empty(labels);
        Assert.Empty(rig.Worker.Of<CancelJob>());
    }

    [Fact]
    public async Task WhatAPersonSetStays()
    {
        await using Rig rig = await Rig.Create();
        string mine = await Label(rig, "Mine");
        string id = await rig.Report();
        await rig.Send("developer", new SetTitle { ChangeId = id, Title = "My title" });
        await rig.Send("developer", new SetLabels { ChangeId = id, LabelIds = [mine] });
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Fix it." });

        await rig.Complete(id, summary: "Done.\nCHANGE-TITLE: Another\nCHANGE-LABELS: Bug");

        (string title, string[] labels) = await Described(rig, id);
        Assert.Equal("My title", title);
        Assert.Equal(["Mine"], labels);
        Assert.DoesNotContain("CHANGE-", rig.Job(id).Instructions, StringComparison.Ordinal);
        Assert.DoesNotContain(await Labels(rig), label => label.Name == "Bug");
    }

    [Fact]
    public async Task OnlyAFewLabelsAreTakenAndNoneIsNone()
    {
        await using Rig rig = await Rig.Create();
        foreach (string name in (string[])["One", "Two", "Three", "Four"])
        {
            await Label(rig, name);
        }

        string id = await rig.Report();

        await rig.Complete(id, JobKind.Title, "CHANGE-LABELS: unknown, <b>, one, Two, Three, Four");
        (_, string[] few) = await Described(rig, id);
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Fix it." });
        await rig.Complete(id, summary: "Done.\nCHANGE-LABELS: none");

        Assert.Equal(["One", "Three", "Two"], few);
        Assert.Empty((await Described(rig, id)).Labels);
        Assert.Equal(4, (await Labels(rig)).Count);
    }

    [Fact]
    public async Task NoLabelsAreAskedForOrMadeWhereThereAreNone()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Report();

        await rig.Complete(id, JobKind.Title, "CHANGE-TITLE: Sorting\nCHANGE-LABELS: Bug");

        Assert.DoesNotContain("CHANGE-LABELS:", rig.Job(id, JobKind.Title).Prompt, StringComparison.Ordinal);
        Assert.Equal("Sorting", (await rig.Change(id)).Summary.Title);
        Assert.Empty(await Labels(rig));
    }

    [Fact]
    public async Task AnAutoMergeGoesUnderTheRevisedTitleAndItsReplyRevisesAgain()
    {
        await using Rig rig = await Rig.Create();
        string id = (await rig.Send("developer", new ReportChange { ProductId = rig.ProductId, LineId = rig.LineId, Prompt = "Sort it.", Start = true, AutoComplete = true, AutoMerge = true })).Id;

        await rig.Complete(id, summary: "Done.\nCHANGE-TITLE: Sorting works");
        string merging = rig.Job(id, JobKind.Merge).Title;
        await rig.Complete(id, JobKind.Merge, "Merged.\nCHANGE-TITLE: Sorting by name");

        Assert.Equal(("Sorting works", "Sorting by name"), (merging, (await rig.Change(id)).Summary.Title));
    }

    [Fact]
    public async Task AScheduledChangeKeepsItsNameAndIsStillLabelled()
    {
        await using Rig rig = await Rig.Create();
        await Label(rig, "Chore");
        CycleInfo cycle = new() { Id = "", ProductId = rig.ProductId, LineId = rig.LineId, Name = "Tidy", Text = "Tidy up.", IntervalMinutes = 60 };
        await rig.Send("developer", new SaveCycle { Cycle = cycle });
        await rig.Tick();
        string id = Assert.Single((await rig.Send("owner", new ListChanges { SuiteId = rig.SuiteId })).Changes).Id;

        await rig.Complete(id, JobKind.Title, "CHANGE-TITLE: Something else\nCHANGE-LABELS: Chore");

        Assert.DoesNotContain("CHANGE-TITLE:", rig.Job(id, JobKind.Title).Prompt, StringComparison.Ordinal);
        (string title, string[] labels) = await Described(rig, id);
        Assert.Equal("Tidy 1", title);
        Assert.Equal(["Chore"], labels);
    }
}
