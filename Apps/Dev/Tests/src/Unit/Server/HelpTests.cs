namespace Markwardt.Portal.Dev.Tests;

public sealed class HelpTests
{
    private static void Answer(Rig rig, string text, string? problem = null)
        => rig.Worker.Answers[typeof(AskEngine)] = _ => new EngineAnswer { Text = text, Problem = problem, Tokens = 50 };

    private static Task<HelpView> View(Rig rig, string? user = "developer")
        => rig.Send(user, new GetHelp { SuiteId = rig.SuiteId });

    private static async Task Ask(Rig rig, string text, string user = "developer")
    {
        await rig.Send(user, new AskHelp { SuiteId = rig.SuiteId, Text = text });
        await rig.Get<IHelpDesk>().Settle();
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

        Assert.Contains("a developer on some of its products only", Assert.Single(rig.Worker.Of<AskEngine>()).Instructions, StringComparison.Ordinal);
        Assert.False((await rig.As("developer", Role.Reporter, new GetHelp { SuiteId = rig.SuiteId })).IsAvailable);
    }

    [Fact]
    public async Task ASuiteWithoutAnEngineHasNoChat()
    {
        await using Rig rig = await Rig.Create();
        string engine = (await rig.Send("owner", new GetEngines { SuiteId = rig.SuiteId })).DefaultEngineId!;
        await rig.Send("owner", new RemoveEngine { SuiteId = rig.SuiteId, EngineId = engine });

        Assert.False((await View(rig)).IsAvailable);
        await Assert.ThrowsAsync<DevException>(() => Ask(rig, "How?"));
        Assert.Empty(rig.Worker.Of<AskEngine>());
    }

    [Fact]
    public async Task TheDefaultEngineAnswersWithTheWebKnowingAboutDevAndTheAsker()
    {
        await using Rig rig = await Rig.Create();
        Answer(rig, "Press **Report**.");

        await Ask(rig, "  How do I report a bug?  ");

        AskEngine asked = Assert.Single(rig.Worker.Of<AskEngine>());
        Assert.Equal((await rig.Send("owner", new GetEngines { SuiteId = rig.SuiteId })).DefaultEngineId, asked.Engine.EngineId);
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

        string prompt = rig.Worker.Of<AskEngine>()[^1].Prompt;
        Assert.Contains("Them: What is a board on?\n\nYou: A line.", prompt, StringComparison.Ordinal);
        Assert.EndsWith("And a release?", prompt, StringComparison.Ordinal);
        Assert.Equal(4, (await View(rig)).Messages.Count);
        Assert.Empty((await View(rig, "manager")).Messages);
    }

    [Fact]
    public async Task OneQuestionIsAnsweredAtATimeAndAClearedOneIsDropped()
    {
        await using Rig rig = await Rig.Create();
        TaskCompletionSource held = new();
        rig.Worker.Held[typeof(AskEngine)] = held.Task;
        Answer(rig, "Late.");
        await rig.Send("developer", new AskHelp { SuiteId = rig.SuiteId, Text = "First" });

        Assert.True((await View(rig)).IsAnswering);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new AskHelp { SuiteId = rig.SuiteId, Text = "Second" }));

        Task answering = rig.Get<IHelpDesk>().Settle();
        await rig.Send("developer", new ClearHelp { SuiteId = rig.SuiteId });
        held.SetResult();
        await answering;

        HelpView view = await View(rig);
        Assert.Empty(view.Messages);
        Assert.False(view.IsAnswering);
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
        rig.Worker.Held[typeof(AskEngine)] = new TaskCompletionSource().Task;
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

        Assert.Empty(rig.Worker.Of<AskEngine>());
    }

    [Fact]
    public void TheAiIsToldTheGuideAndTheDocumentsInNoMoreThanAProgramCanBeStartedWith()
    {
        string instructions = new HelpGuide().Instructions(Role.Owner);

        Assert.Contains("# Using Dev", instructions, StringComparison.Ordinal);
        Assert.Contains("# Dev's runner", instructions, StringComparison.Ordinal);
        Assert.Contains("# Dev's worker", instructions, StringComparison.Ordinal);
        Assert.Contains("\"title\": \"actions.json\"", instructions, StringComparison.Ordinal);
        // Claude Code takes them as one argument, which Linux ends at 128 KiB, and Live AI's guidance goes with them.
        Assert.InRange(Encoding.UTF8.GetByteCount(instructions), 20_000, 100_000);
    }
}
