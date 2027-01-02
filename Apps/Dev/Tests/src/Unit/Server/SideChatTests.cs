namespace Markwardt.Portal.Dev.Tests;

/// <summary>Questions to the AI about a change, beside its work.</summary>
public sealed class SideChatTests
{
    private static Task<SideChatView> View(Rig rig, string chat, string user = "developer")
        => rig.Send(user, new GetSideChat { ChatId = chat });

    private static async Task<IReadOnlyList<SideChatSummary>> List(Rig rig, string change, string user = "developer")
        => (await rig.Send(user, new GetSideChats { ChangeId = change })).Chats;

    private static async Task<string> Ask(Rig rig, string change, string text, string? chat = null, string user = "developer")
    {
        string id = (await rig.Send(user, new AskSideChat { ChangeId = change, ChatId = chat, Text = text })).Id;
        await rig.Runner.Take();
        return id;
    }

    [Fact]
    public async Task AQuestionIsAnsweredWhileTheWorkGoesOn()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });

        string chat = await Ask(rig, change, "What is done?");
        RigJob asked = rig.Job(change, JobKind.Chat);

        Assert.Equal((RunnerJobKind.Chat, change, $"chat-{chat}"), (asked.Handed.Kind, asked.Handed.CopyKey, asked.Handed.SessionKey));
        Assert.StartsWith("Question from [[person:developer]]", asked.Prompt, StringComparison.Ordinal);
        Assert.Contains("> What is done?", asked.Prompt, StringComparison.Ordinal);
        Assert.Contains("The files are as they were at ", asked.Prompt, StringComparison.Ordinal);
        Assert.Contains("You only read", asked.Instructions, StringComparison.Ordinal);
        Assert.NotNull(asked.Record);
        Assert.True((await View(rig, chat)).Summary.IsAnswering);

        rig.Time.Pass(TimeSpan.FromSeconds(1));
        await rig.Complete(change, JobKind.Chat, "Half of it, by [[person:developer]].");

        SideChatView view = await View(rig, chat);
        Assert.Equal((false, true, null), (view.Summary.IsAnswering, view.Summary.IsUnread, view.Problem));
        Assert.Equal([false, true], view.Messages.Select(message => message.IsAnswer));
        Assert.DoesNotContain("[[person", view.Messages[1].Text, StringComparison.Ordinal);
        Assert.NotNull(view.Messages[1].FilesTime);

        ChangeView working = await rig.Change(change);
        Assert.Equal(ChangeState.Working, working.Summary.State);
        Assert.DoesNotContain(working.Thread, entry => entry.Text.Contains("Half of it", StringComparison.Ordinal));
        await rig.Complete(change);
        Assert.Equal(ChangeState.Ready, (await rig.Change(change)).Summary.State);
    }

    [Fact]
    public async Task TheFilesReadAreTheLastSentOnesOfRunningWork()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        string work = rig.Job(change).JobId;
        rig.Time.Pass(TimeSpan.FromMinutes(10));
        IRunnerService runners = rig.Get<IRunnerService>();
        await runners.Pushed(rig.Runner.Id, work, "sent-early", await runners.Push(rig.Runner.Id, work, "sent-early", "pack"));
        await runners.Report(rig.Runner.Id, new() { JobId = work, Pushed = "sent-early" });
        DateTimeOffset sent = rig.Time.GetUtcNow();
        rig.Time.Pass(TimeSpan.FromMinutes(3));

        string chat = await Ask(rig, change, "How far is it?");
        await rig.Complete(change, JobKind.Chat, "Far.");

        Assert.Equal("sent-early", rig.Worker.Of<FindSources>()[^1].Sources[0].Tree.Commit);
        Assert.Equal(sent, (await View(rig, chat)).Messages[1].FilesTime);
    }

    [Fact]
    public async Task AChatIsItsOwnersUntilSharedForGood()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        string chat = await Ask(rig, change, "Why?");
        await rig.Complete(change, JobKind.Chat, "Because.");

        Assert.Empty(await List(rig, change, "owner"));
        await Assert.ThrowsAsync<DevException>(() => View(rig, chat, "owner"));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new ShareSideChat { ChatId = chat }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new DeleteSideChat { ChatId = chat }));
        Assert.True((await View(rig, chat)).CanShare);

        await rig.Send("developer", new ShareSideChat { ChatId = chat });

        Assert.True(Assert.Single(await List(rig, change, "owner")).IsShared);
        Assert.False((await View(rig, chat)).CanShare);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new GetSideChats { ChangeId = change }));
        await Ask(rig, change, "And then?", chat, "owner");
        Assert.Contains("[[person:owner]]", rig.Job(change, JobKind.Chat).Prompt, StringComparison.Ordinal);
        await rig.Complete(change, JobKind.Chat, "Nothing.");
        Assert.Equal(4, (await View(rig, chat)).Messages.Count);

        await rig.Send("owner", new DeleteSideChat { ChatId = chat });

        Assert.Empty(await List(rig, change));
        await rig.Runner.Take();
        Assert.Contains(rig.Runner.Controls, job => job.Kind == RunnerJobKind.ForgetConversations && job.SessionKey == $"chat-{chat}");
    }

    [Fact]
    public async Task AnAnswerIsUnreadUntilSeen()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        string chat = await Ask(rig, change, "Why?");
        rig.Time.Pass(TimeSpan.FromMinutes(1));
        await rig.Complete(change, JobKind.Chat, "Because.");

        async Task<bool> Marked(string user) => (await rig.Send(user, new ListChanges { SuiteId = rig.SuiteId })).Changes.Single(item => item.Id == change).HasUnreadAnswer;

        Assert.Equal((true, false), (await Marked("developer"), await Marked("owner")));
        await rig.Send("developer", new SeeSideChat { ChatId = chat });
        Assert.False(await Marked("developer"));
    }

    [Fact]
    public async Task OneQuestionIsAnsweredAtATimeAndAFailedOneIsAskedAgain()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        string chat = await Ask(rig, change, "First?");

        await Assert.ThrowsAsync<DevException>(() => Ask(rig, change, "Second?", chat));
        rig.Worker.Emit(rig.Job(change, JobKind.Chat).JobId, WorkerEventKind.Failed, item => item with { Text = "It broke." });
        await rig.Pump();
        Assert.Equal("It broke.", (await View(rig, chat)).Problem);

        await rig.Send("developer", new RetrySideChat { ChatId = chat });
        await rig.Runner.Take();
        await rig.Send("developer", new StopSideChat { ChatId = chat });
        Assert.Equal((false, "Stopped."), ((await View(rig, chat)).Summary.IsAnswering, (await View(rig, chat)).Problem));

        await Ask(rig, change, "Second?", chat);
        string prompt = rig.Job(change, JobKind.Chat).Prompt;
        Assert.Contains("> First?", prompt, StringComparison.Ordinal);
        Assert.Contains("> Second?", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnswersGoAlongWithAPromptAndStayWithIt()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        string chat = await Ask(rig, change, "Which way is best?");
        await rig.Complete(change, JobKind.Chat, "The second one.");
        string answer = (await View(rig, chat)).Messages[1].Id;
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SendPrompt { ChangeId = change, Text = "Do it.", AnswerIds = [answer] }));

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Do it.", AnswerIds = [answer] });
        await rig.Send("developer", new DeleteSideChat { ChatId = chat });

        string prompt = rig.Job(change).Prompt;
        Assert.Contains("Do it.", prompt, StringComparison.Ordinal);
        Assert.Contains("Which way is best?", prompt, StringComparison.Ordinal);
        Assert.Contains("The second one.", prompt, StringComparison.Ordinal);
        AttachedAnswer attached = Assert.Single((await rig.Change(change)).Thread.Single(entry => entry.Kind == ThreadEntryKind.Prompt).Answers);
        Assert.Equal(("Which way is best?", "The second one."), (attached.Question, attached.Answer));
    }

    [Fact]
    public async Task AnotherEngineIsToldWhatWasSaidAndOneThatKnowsOnlyWhatItMissed()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        string other = await rig.AddAgent("Other", "owner", [[await rig.AddEngine("Second")]]);
        string chat = await Ask(rig, change, "One?");
        await rig.Complete(change, JobKind.Chat, "Answer one.");
        await rig.Send("developer", new AskSideChat { ChangeId = change, ChatId = chat, Text = "Two?", AgentId = other });
        await rig.Runner.Take();
        RigJob second = rig.Job(change, JobKind.Chat);
        await rig.Complete(change, JobKind.Chat, "Answer two.");
        await rig.Send("developer", new AskSideChat { ChangeId = change, ChatId = chat, Text = "Three?", AgentId = rig.AgentId });
        await rig.Runner.Take();
        RigJob third = rig.Job(change, JobKind.Chat);

        Assert.Null(second.Missed);
        Assert.Contains("Answer one.", second.History, StringComparison.Ordinal);
        Assert.DoesNotContain("Answer one.", third.Missed, StringComparison.Ordinal);
        Assert.Contains("Two?", third.Missed, StringComparison.Ordinal);
        Assert.Contains("Answer two.", third.Missed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChatsGoWithTheirChangeAndTheirOwner()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        string kept = await Ask(rig, change, "Shared words?");
        await rig.Complete(change, JobKind.Chat, "Yes.");
        await rig.Send("developer", new ShareSideChat { ChatId = kept });
        await Ask(rig, change, "Owner's?", kept, "owner");
        await rig.Complete(change, JobKind.Chat, "Also.");
        string own = await Ask(rig, change, "Private words?");
        await rig.Complete(change, JobKind.Chat, "Yes.");
        SuiteState suite = rig.Store.Suite(rig.SuiteId)!;

        await rig.Get<IAccountRemoval>().Delete("developer", true);

        Assert.Null(suite.Chats.Find(own));
        Assert.Equal(["Owner's?", "Also."], suite.Chats.Find(kept)!.Entries.Select(entry => entry.Text));
        Assert.Empty(suite.Chats.Find(kept)!.Sessions);

        await rig.Send("owner", new DeleteChange { ChangeId = change });
        Assert.Empty(suite.Chats);
    }
}
