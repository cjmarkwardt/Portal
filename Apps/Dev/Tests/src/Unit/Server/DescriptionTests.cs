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
        RigJob asked = rig.Job(id, JobKind.Title);

        await rig.Describe(id, "**Sort the list**", "bug", "user interface");

        Assert.Contains("- title: ", asked.Prompt, StringComparison.Ordinal);
        Assert.Contains("of these that fit it, or none: Bug\n", asked.Prompt, StringComparison.Ordinal);
        Assert.EndsWith(":\n> The list does not sort.", asked.Prompt, StringComparison.Ordinal);
        (string title, string[] labels) = await Described(rig, id);
        Assert.Equal("Sort the list", title);
        Assert.Equal(["Bug"], labels);
        Assert.Single(await Labels(rig));
    }

    [Fact]
    public async Task FinishedWorkRevisesThem()
    {
        await using Rig rig = await Rig.Create();
        await Label(rig, "Bug");
        await Label(rig, "Feature");
        string id = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Fix it." });
        await rig.Complete(id, report: new() { Title = "First go", Labels = ["Bug"] });

        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Add an option too." });
        await rig.Complete(id, summary: "Added.", report: new() { Title = "An option to sort", Labels = ["Feature"] });

        (string title, string[] labels) = await Described(rig, id);
        Assert.Equal("An option to sort", title);
        Assert.Equal(["Feature"], labels);
        Assert.Contains("- labels: ", rig.Job(id).Instructions, StringComparison.Ordinal);
        Assert.Equal(["Bug", "Feature"], rig.Job(id).Handed.Asks.Labels);
        Assert.Equal(["Done.", "Added."], (await rig.Change(id)).Thread.Where(entry => entry.Kind == ThreadEntryKind.Summary).Select(entry => entry.Text));

        // The title asked for from the report is no longer wanted.
        Assert.Single(rig.Runner.Cancels, job => job == rig.Job(id, JobKind.Title).JobId);
    }

    [Fact]
    public async Task AReportWithoutThemLeavesTheChangeAsItWas()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Report(text: "The list does not sort.");
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Fix it." });

        await rig.Complete(id);

        (string title, string[] labels) = await Described(rig, id);
        Assert.Equal("The list does not sort.", title);
        Assert.Empty(labels);
        Assert.Empty(rig.Runner.Cancels);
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

        await rig.Complete(id, report: new() { Title = "Another", Labels = ["Bug"] });

        (string title, string[] labels) = await Described(rig, id);
        Assert.Equal("My title", title);
        Assert.Equal(["Mine"], labels);
        Assert.DoesNotContain("- title: ", rig.Job(id).Instructions, StringComparison.Ordinal);
        Assert.Empty(rig.Job(id).Handed.Asks.Labels);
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

        await rig.Describe(id, null, "unknown", "<b>", "one", "Two", "Three", "Four");
        (_, string[] few) = await Described(rig, id);
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Fix it." });
        await rig.Complete(id, report: new() { Labels = [] });

        Assert.Equal(["One", "Three", "Two"], few);
        Assert.Empty((await Described(rig, id)).Labels);
        Assert.Equal(4, (await Labels(rig)).Count);
    }

    [Fact]
    public async Task NoLabelsAreAskedForOrMadeWhereThereAreNone()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Report();

        await rig.Describe(id, "Sorting", "Bug");

        Assert.DoesNotContain("- labels: ", rig.Job(id, JobKind.Title).Prompt, StringComparison.Ordinal);
        Assert.Equal("Sorting", (await rig.Change(id)).Summary.Title);
        Assert.Empty(await Labels(rig));
    }

    [Fact]
    public async Task AnAutoMergeGoesUnderTheRevisedTitleAndRevisesItAgain()
    {
        await using Rig rig = await Rig.Create();
        string id = (await rig.Send("developer", new AddChange { ProductId = rig.ProductId, LineId = rig.LineId, Prompt = "Sort it.", Start = true, AutoComplete = true, AutoMerge = true })).Id;

        await rig.Complete(id, report: new() { Title = "Sorting works" });
        string merging = rig.Worker.Of<PrepareUpdate>()[^1].Title;
        await rig.Complete(id, JobKind.Merge, "Merged.", new() { Title = "Sorting by name" });

        Assert.Equal(("Sorting works", "Sorting by name"), (merging, (await rig.Change(id)).Summary.Title));
    }

    [Fact]
    public async Task APickedChangeKeepsItsTitleAndIsStillLabelled()
    {
        await using Rig rig = await Rig.Create();
        await Label(rig, "Chore");
        await rig.AddCycle();
        string id = Assert.Single(await rig.Pick("Tidy the folders")).Id;

        await rig.Describe(id, "Something else", "Chore");

        Assert.DoesNotContain("- title: ", rig.Job(id, JobKind.Title).Prompt, StringComparison.Ordinal);
        (string title, string[] labels) = await Described(rig, id);
        Assert.Equal("Tidy the folders", title);
        Assert.Equal(["Chore"], labels);
    }

    [Fact]
    public async Task AnAnswerInTheWayOfAnotherVersionIsNoTitleAndIsAskedForAgain()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Report(text: "The list does not sort.");
        string first = rig.Job(id, JobKind.Title).JobId;

        await rig.Complete(id, JobKind.Title, "CHANGE-TITLE: Sort the list");
        Assert.Equal("The list does not sort.", (await rig.Change(id)).Summary.Title);
        await rig.Tick();

        Assert.NotEqual(first, rig.Job(id, JobKind.Title).JobId);
        await rig.Describe(id, "Sort the list");
        Assert.Equal("Sort the list", (await rig.Change(id)).Summary.Title);
    }
}
