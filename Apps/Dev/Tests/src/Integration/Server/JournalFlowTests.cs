namespace Markwardt.Portal.Dev.Tests;

/// <summary>Journals as the AI uses them, from a real worker through a real runner to the module.</summary>
public sealed class JournalFlowTests
{
    [Fact]
    public async Task WorkAndASideChatUseTheSameJournals()
    {
        await using LiveRig live = await LiveRig.Create();
        Rig rig = live.Rig;
        string change = await rig.Report(text: "Look around");

        await live.Work(change, "journal write line Written by the work\njournal write nowhere Lost");
        string chat = (await rig.Send("developer", new AskSideChat { ChangeId = change, Text = "journal write product Written by the chat\njournal read line" })).Id;
        SideChatView? view = null;
        await live.Until(async () => !(view = await rig.Send("developer", new GetSideChat { ChatId = chat })).Summary.IsAnswering, "the answer");

        string answer = view!.Messages[^1].Text;
        Assert.Contains("Added as ", answer, StringComparison.Ordinal);
        Assert.Contains("from this change, not merged): Written by the work", answer, StringComparison.Ordinal);
        Assert.Contains("Name the journal: line, major, product, suite.", (await rig.Change(change)).Thread.Last(entry => entry.Kind == ThreadEntryKind.Summary).Text, StringComparison.Ordinal);
        JournalNote note = Assert.Single((await rig.Send("developer", new GetJournal { SuiteId = rig.SuiteId, ProductId = rig.ProductId })).Notes);
        Assert.Equal(("Written by the chat", (await rig.Change(change)).Summary.Number), (note.Text, note.Origin?.Number));
    }
}
