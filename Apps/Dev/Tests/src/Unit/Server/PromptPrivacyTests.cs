namespace Markwardt.Portal.Dev.Tests;

/// <summary>A saved prompt is its writer's alone until they share it.</summary>
public sealed class PromptPrivacyTests
{
    [Fact]
    public async Task ASavedPromptIsSeenOnlyByWhoeverSavedItUntilShared()
    {
        await using Rig rig = await Rig.Create();
        (string change, string prompt) = await Saved(rig);

        Assert.Empty(await Prepared(rig, change, "owner"));
        Assert.Empty(await Prepared(rig, change, "manager"));
        Prompt own = Assert.Single(await Prepared(rig, change, "developer"));
        Assert.Equal((false, true, true), (own.IsShared, own.CanShare, own.CanEdit));

        await rig.Send("developer", new SharePrompt { ChangeId = change, PromptId = prompt, Shared = true });

        Prompt seen = Assert.Single(await Prepared(rig, change, "owner"));
        Assert.Equal((true, false, true), (seen.IsShared, seen.CanShare, seen.CanEdit));

        Assert.False(Assert.Single(await Prepared(rig, change, "developer")).CanShare);
    }

    [Fact]
    public async Task ASharedPromptStaysShared()
    {
        await using Rig rig = await Rig.Create();
        (string change, string prompt) = await Saved(rig);

        // A private one is left as it is.
        await rig.Send("developer", new SharePrompt { ChangeId = change, PromptId = prompt, Shared = false });
        Assert.Empty(await Prepared(rig, change, "owner"));

        await rig.Send("developer", new SharePrompt { ChangeId = change, PromptId = prompt, Shared = true });
        await rig.Send("developer", new SharePrompt { ChangeId = change, PromptId = prompt, Shared = true });

        foreach (string user in (string[])["developer", "owner", "manager"])
        {
            await Assert.ThrowsAsync<DevException>(() => rig.Send(user, new SharePrompt { ChangeId = change, PromptId = prompt, Shared = false }));
        }

        Assert.Single(await Prepared(rig, change, "owner"));
    }

    [Fact]
    public async Task OthersCannotEditLockSendOrRemoveAPrivatePrompt()
    {
        await using Rig rig = await Rig.Create();
        (string change, string prompt) = await Saved(rig);

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SavePrompt { ChangeId = change, PromptId = prompt, Text = "Mine now." }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new LockPrompt { ChangeId = change, PromptId = prompt }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SendPrompt { ChangeId = change, PromptId = prompt }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new RemovePrompt { ChangeId = change, PromptId = prompt }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SharePrompt { ChangeId = change, PromptId = prompt, Shared = true }));

        Assert.Equal("Secretly refactor it.", Assert.Single(await Prepared(rig, change, "developer")).Text);
    }

    [Fact]
    public async Task ASharedPromptIsEditedByOthers()
    {
        await using Rig rig = await Rig.Create();
        (string change, string prompt) = await Saved(rig);
        await rig.Send("developer", new SharePrompt { ChangeId = change, PromptId = prompt, Shared = true });

        await rig.Send("owner", new SavePrompt { ChangeId = change, PromptId = prompt, Text = "Refactor it." });

        Assert.Equal("Refactor it.", Assert.Single(await Prepared(rig, change, "developer")).Text);
    }

    [Fact]
    public async Task APrivatePromptAndItsFilesAreNotFoundByOthers()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Discussed();
        string file = await Attach(rig, "developer", "secret.txt");
        await rig.Send("developer", new SavePrompt { ChangeId = change, Text = "Xyzzy the parser.", AttachmentIds = [file] });

        Assert.Empty((await rig.Send("owner", new ListChanges { SuiteId = rig.SuiteId, Text = "xyzzy" })).Changes);
        Assert.Single((await rig.Send("developer", new ListChanges { SuiteId = rig.SuiteId, Text = "xyzzy" })).Changes);
        await Assert.ThrowsAsync<DevException>(() => rig.Get<IAttachments>().Find(file, By(rig, "owner")));
        Assert.Equal("secret.txt", (await rig.Get<IAttachments>().Find(file, By(rig, "developer"))).Name);
    }

    [Fact]
    public async Task SendingASavedPromptSharesItWithTheWork()
    {
        await using Rig rig = await Rig.Create();
        (string change, string prompt) = await Saved(rig);

        await rig.Send("developer", new SendPrompt { ChangeId = change, PromptId = prompt });
        await rig.Tick();

        Assert.Contains("Secretly refactor it.", rig.Job(change).Prompt);
        ChangeView view = await rig.Change(change, "owner");
        Assert.Contains(view.Thread, entry => entry.Text?.Contains("Secretly refactor it.", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task ThePromptAChangeIsAddedWithIsSharedForGood()
    {
        await using Rig rig = await Rig.Create();

        string change = await rig.Report();

        Prompt seen = Assert.Single(await Prepared(rig, change, "owner"));
        Assert.Equal((true, false), (seen.IsShared, seen.CanShare));
        Prompt own = Assert.Single(await Prepared(rig, change, "developer"));
        Assert.False(own.CanShare);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new SharePrompt { ChangeId = change, PromptId = own.Id, Shared = false }));
    }

    [Fact]
    public async Task ASuitesSearchLeavesOutOthersPrivatePrompts()
    {
        await using Rig rig = await Rig.Create();
        await Saved(rig);

        Assert.DoesNotContain("Secretly", await Found(rig, "owner"), StringComparison.Ordinal);
        Assert.Contains("Secretly", await Found(rig, "developer"), StringComparison.Ordinal);
    }

    private static Caller By(Rig rig, string user)
        => new() { User = rig.AddUser(user), AppUrl = Rig.AppUrl, PortalUrl = "https://portal.test/" };

    private static async Task<string> Attach(Rig rig, string user, string name)
    {
        using MemoryStream content = new("Hidden."u8.ToArray());
        return (await rig.Get<IAttachments>().Upload(rig.SuiteId, name, content, By(rig, user))).Id;
    }

    private static async Task<(string Change, string Prompt)> Saved(Rig rig)
    {
        string change = await rig.Discussed();
        await rig.Send("developer", new SavePrompt { ChangeId = change, Text = "Secretly refactor it." });
        return (change, (await rig.Change(change, "developer")).Prepared.Single().Id);
    }

    private static async Task<IReadOnlyList<Prompt>> Prepared(Rig rig, string change, string user)
        => (await rig.Change(change, user)).Prepared;

    private static async Task<string> Found(Rig rig, string user)
        => JsonSerializer.Serialize(await rig.Send(user, new Search { SuiteId = rig.SuiteId, Text = "secretly" }), DevJson.Options);
}
