namespace Markwardt.Portal.Dev.Tests;

public sealed class HelpTests
{
    private static void Answer(Rig rig, string text, string? problem = null)
        => rig.Runner.Answers[RunnerQueryKind.Ask] = query => new() { QueryId = query.Id, Text = text, Problem = problem, Tokens = 50 };

    private static Task<HelpView> View(Rig rig, string? user = "developer")
        => rig.Send(user, new GetHelp { SuiteId = rig.SuiteId });

    private static async Task Ask(Rig rig, string text, string user = "developer")
    {
        await rig.Send(user, new AskHelp { SuiteId = rig.SuiteId, Text = text });
        await rig.Settle();
    }

    [Theory]
    [InlineData("owner", true)]
    [InlineData("manager", true)]
    [InlineData("developer", true)]
    [InlineData("reporter", false)]
    [InlineData("outsider", false)]
    [InlineData(null, false)]
    public async Task OnlyDevelopersAndUpHaveTheChat(string? user, bool isAvailable)
    {
        await using Rig rig = await Rig.Create();

        Assert.Equal(isAvailable, (await View(rig, user)).IsAvailable);
    }

    [Fact]
    public async Task ADeveloperOnOneProductHasTheChatAndOneViewingAsAReporterDoesNot()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, ProductId = rig.ProductId, UserId = "reporter", Role = Role.Developer });

        await Ask(rig, "How?", "reporter");

        Assert.Contains("a developer on some of its products only", Assert.Single(rig.Runner.Questions).Instructions, StringComparison.Ordinal);
        Assert.False((await rig.As("developer", Role.Reporter, new GetHelp { SuiteId = rig.SuiteId })).IsAvailable);
    }

    [Fact]
    public async Task ASuiteWithoutAnAgentHasNoChat()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new RemoveAgent { SuiteId = rig.SuiteId, AgentId = rig.AgentId });

        Assert.False((await View(rig)).IsAvailable);
        await Assert.ThrowsAsync<DevException>(() => Ask(rig, "How?"));
        Assert.Empty(rig.Runner.Questions);
    }

    [Fact]
    public async Task TheDefaultAgentAnswersWithTheWebKnowingAboutDevAndTheAsker()
    {
        await using Rig rig = await Rig.Create();
        Answer(rig, """{"answer":"Press **Report**."}""");

        await Ask(rig, "  How do I report a bug?  ");

        RunnerQuery asked = Assert.Single(rig.Runner.Questions);
        Assert.Equal(rig.EngineId, asked.EngineId);
        Assert.True(asked.AllowsWeb);
        Assert.Equal("How do I report a bug?", asked.Prompt);
        Assert.Contains("role in this suite: Developer.", asked.Instructions, StringComparison.Ordinal);
        HelpView view = await View(rig);
        Assert.Equal([(false, "How do I report a bug?"), (true, "Press **Report**.")], view.Messages.Select(message => (message.IsAnswer, message.Text)));
        Assert.Equal((false, (string?)null), (view.IsAnswering, view.Problem));
    }

    [Fact]
    public async Task TheConversationGoesAlongStaysAfterARestartAndIsEachUsersOwn()
    {
        await using Rig rig = await Rig.Create();
        Answer(rig, "A line.");
        await Ask(rig, "What is a board on?");

        await rig.Restart();
        await Ask(rig, "And a release?");

        string prompt = rig.Runner.Questions[^1].Prompt!;
        Assert.Contains("Them: What is a board on?\n\nYou: A line.", prompt, StringComparison.Ordinal);
        Assert.EndsWith("And a release?", prompt, StringComparison.Ordinal);
        Assert.Equal(4, (await View(rig)).Messages.Count);
        Assert.Empty((await View(rig, "manager")).Messages);
    }

    [Fact]
    public async Task OneQuestionIsAnsweredAtATimeAndAClearedOneIsDroppedButCounted()
    {
        await using Rig rig = await Rig.Create();
        rig.Runner.IsSilent = true;
        await rig.Send("developer", new AskHelp { SuiteId = rig.SuiteId, Text = "First" });

        Assert.True((await View(rig)).IsAnswering);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new AskHelp { SuiteId = rig.SuiteId, Text = "Second" }));

        Task answering = rig.Get<IHelpDesk>().Settle();
        await rig.Send("developer", new ClearHelp { SuiteId = rig.SuiteId });
        await rig.Serve(answering);
        foreach (RunnerQuery query in rig.Runner.Questions)
        {
            ReportAnswer late = new() { QueryId = query.Id, Text = "Late.", Tokens = 30 };
            await rig.Get<IRunnerService>().Answered(rig.Runner.Id, late);
            await rig.Get<IRunnerService>().Answered(rig.Runner.Id, late);
        }

        HelpView view = await View(rig);
        Assert.Empty(view.Messages);
        Assert.False(view.IsAnswering);
        Assert.Equal(30, await rig.Store.Run(() => rig.Store.Global.Engines.Find(rig.EngineId)!.Uses.Sum(use => use.Tokens)));
    }

    [Fact]
    public async Task AQuestionThatFailsSaysWhyUntilAnotherIsAsked()
    {
        await using Rig rig = await Rig.Create();
        Answer(rig, "", "The engine is at its usage limit.");

        await Ask(rig, "How?");

        HelpView view = await View(rig);
        Assert.Equal("The engine is at its usage limit.", view.Problem);
        Assert.Single(view.Messages);

        Answer(rig, "So.");
        await Ask(rig, "How then?");

        Assert.Null((await View(rig)).Problem);
    }

    [Fact]
    public async Task AQuestionARestartInterruptedSaysToAskAgain()
    {
        await using Rig rig = await Rig.Create();
        rig.Runner.IsSilent = true;
        await rig.Send("developer", new AskHelp { SuiteId = rig.SuiteId, Text = "How?" });

        await rig.Restart();

        HelpView view = await View(rig);
        Assert.False(view.IsAnswering);
        Assert.Equal("That was not answered. Ask again.", view.Problem);
    }

    [Theory]
    [InlineData("outsider", "How?")]
    [InlineData("reporter", "How?")]
    [InlineData("developer", "   ")]
    public async Task OthersAndEmptyQuestionsAreRefused(string user, string text)
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => Ask(rig, text, user));

        Assert.Empty(rig.Runner.Questions);
    }

    [Fact]
    public void TheAiIsToldTheGuideAndTheDocumentsInNoMoreThanAQuestionIsWorth()
    {
        string instructions = new HelpGuide().Instructions(Role.Owner);

        Assert.Contains("# Using Dev", instructions, StringComparison.Ordinal);
        Assert.Contains("# Dev's runner", instructions, StringComparison.Ordinal);
        Assert.Contains("# Dev's isolation", instructions, StringComparison.Ordinal);
        Assert.Contains("\"title\": \"actions.json\"", instructions, StringComparison.Ordinal);
        // Every question carries them: some 30,000 tokens at most.
        Assert.InRange(Encoding.UTF8.GetByteCount(instructions), 20_000, 120_000);
    }

    [Fact]
    public async Task AQuestionThatWaitsForTheModelSaysSoUntilItIsTaken()
    {
        await using Rig rig = await Rig.Create();
        rig.Runner.IsSilent = true;
        await rig.Send("developer", new AskHelp { SuiteId = rig.SuiteId, Text = "How?" });
        while (rig.Runner.Questions.Count == 0)
        {
            await rig.Runner.Take();
        }

        RunnerQuery asked = Assert.Single(rig.Runner.Questions);
        rig.Runner.Answer(asked, new() { QueryId = asked.Id, Activity = "Waiting for the local model" });
        HelpView waiting = await View(rig);
        rig.Runner.Answer(asked, new() { QueryId = asked.Id, Activity = "" });
        HelpView taken = await View(rig);
        rig.Runner.Answer(asked, new() { QueryId = asked.Id, Text = "Like this." });
        await rig.Settle();

        Assert.Equal((true, "Waiting for the local model"), (waiting.IsAnswering, waiting.Activity));
        Assert.Equal((true, (string?)null), (taken.IsAnswering, taken.Activity));
        Assert.Equal("Like this.", (await View(rig)).Messages[^1].Text);
    }
}
