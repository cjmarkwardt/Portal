namespace Markwardt.Portal.Dev.Tests;

/// <summary>Side chats of a line, which belong to no change.</summary>
public sealed class LineChatTests
{
    private static async Task<string> Ask(Rig rig, string text, string? chat = null, string user = "developer", string? agent = null)
    {
        string id = (await rig.Send(user, new AskSideChat { LineId = rig.LineId, ChatId = chat, Text = text, AgentId = agent })).Id;
        await rig.Runner.Take();
        return id;
    }

    private static RigJob Asked(Rig rig)
        => rig.Runner.Jobs.Last(job => job.Kind == JobKind.Chat);

    private static async Task<SideChatMessage> Answer(Rig rig, string chat, string text, string user = "developer")
    {
        await rig.Complete(Asked(rig), text);
        return (await rig.Send(user, new GetSideChat { ChatId = chat })).Messages[^1];
    }

    [Fact]
    public async Task AQuestionIsAnsweredFromTheLinesFilesWithoutAChange()
    {
        await using Rig rig = await Rig.Create();

        string chat = await Ask(rig, "What is here?");

        RigJob asked = Asked(rig);
        Assert.Equal((RunnerJobKind.Chat, "", $"chat-{chat}", chat), (asked.Handed.Kind, asked.ChangeId, asked.Handed.SessionKey, asked.ChatId));
        Assert.Null(asked.Record);
        Assert.Contains("You only read", asked.Instructions, StringComparison.Ordinal);
        Assert.Equal(rig.EngineId, asked.Engine.EngineId);
        rig.Time.Pass(TimeSpan.FromMinutes(1));
        SideChatMessage answer = await Answer(rig, chat, "An app.");
        Assert.Equal(("An app.", true), (answer.Text, answer.IsAnswer));
        Assert.NotNull(answer.FilesTime);
    }

    [Fact]
    public async Task ItIsPrivateUntilSharedAndMarksTheLineWhileUnread()
    {
        await using Rig rig = await Rig.Create();
        string chat = await Ask(rig, "Why?");
        rig.Time.Pass(TimeSpan.FromMinutes(1));
        await rig.Complete(Asked(rig), "Because.");

        async Task<int> Count(string user) => (await rig.Send(user, new GetSideChats { LineId = rig.LineId })).Chats.Count;
        async Task<bool> Marked(string user) => (await rig.Send(user, new GetLine { LineId = rig.LineId })).HasUnreadAnswer;
        Assert.Equal((1, 0, true, false), (await Count("developer"), await Count("owner"), await Marked("developer"), await Marked("owner")));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new GetSideChat { ChatId = chat }));
        await Assert.ThrowsAsync<DevException>(() => Count("reporter"));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new AskSideChat { LineId = rig.LineId, Text = "Why?" }));

        await rig.Send("developer", new SeeSideChat { ChatId = chat });
        await rig.Send("developer", new ShareSideChat { ChatId = chat });

        Assert.Equal((1, false), (await Count("owner"), await Marked("developer")));
    }

    [Fact]
    public async Task ItUsesTheDefaultForSideChatsUnlessAnotherIsPicked()
    {
        await using Rig rig = await Rig.Create();
        (string second, string third) = (await rig.AddEngine("Second"), await rig.AddEngine("Third"));
        string chats = await rig.AddAgent("Chats", "owner", [[second]]);
        string other = await rig.AddAgent("Other", "owner", [[third]]);
        await rig.Send("owner", new SaveAgentDefault { SuiteId = rig.SuiteId, Default = new() { Use = DefaultUse.SideChats, Groups = [[chats]] } });

        await Ask(rig, "One?");
        string usual = Asked(rig).Engine.EngineId;
        await Ask(rig, "Two?", agent: other);

        Assert.Equal((second, third), (usual, Asked(rig).Engine.EngineId));
        SideChatList list = await rig.Send("developer", new GetSideChats { LineId = rig.LineId });
        Assert.Equal([[chats]], list.DefaultAgentIds);
        Assert.Contains(list.Agents, agent => agent.Id == other);
    }

    [Fact]
    public async Task AnswersGoAlongWithANewChangesFirstPrompt()
    {
        await using Rig rig = await Rig.Create();
        string chat = await Ask(rig, "Which way is best?");
        string first = (await Answer(rig, chat, "The second one.")).Id;
        await Ask(rig, "How long?", chat);
        string second = (await Answer(rig, chat, "An hour.")).Id;
        AddChange add = new() { ProductId = rig.ProductId, LineId = rig.LineId, Prompt = "Do it.", Start = true, AnswerIds = [first, second] };
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", add));

        string change = (await rig.Send("developer", add)).Id;
        await rig.Send("developer", new DeleteSideChat { ChatId = chat });

        string prompt = rig.Job(change).Prompt;
        foreach (string part in (string[])["Do it.", "Which way is best?", "The second one.", "How long?", "An hour."])
        {
            Assert.Contains(part, prompt, StringComparison.Ordinal);
        }

        Assert.Equal(["The second one.", "An hour."], (await rig.Change(change)).Thread.Single(entry => entry.Kind == ThreadEntryKind.Prompt).Answers.Select(answer => answer.Answer));
    }

    [Fact]
    public async Task AnAnswerOfAChangesChatIsNoLines()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        string chat = (await rig.Send("developer", new AskSideChat { ChangeId = change, Text = "Why?" })).Id;
        await rig.Runner.Take();
        string answer = (await Answer(rig, chat, "Because.")).Id;

        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new AddChange { ProductId = rig.ProductId, LineId = rig.LineId, Prompt = "Do it.", AnswerIds = [answer] }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new AskSideChat { LineId = rig.LineId, ChatId = chat, Text = "And?" }));
        Assert.Empty((await rig.Send("developer", new GetSideChats { LineId = rig.LineId })).Chats);
    }

    [Fact]
    public async Task ARetiredLineIsAskedNothingAndItsChatsStayReadable()
    {
        await using Rig rig = await Rig.Create();
        string chat = await Ask(rig, "Why?");
        await Answer(rig, chat, "Because.");
        await rig.Send("owner", new SetLineState { LineId = rig.LineId, State = LifeState.Retired });

        await Assert.ThrowsAsync<DevException>(() => Ask(rig, "And?", chat));
        Assert.Equal(2, (await rig.Send("developer", new GetSideChat { ChatId = chat })).Messages.Count);
    }
}
