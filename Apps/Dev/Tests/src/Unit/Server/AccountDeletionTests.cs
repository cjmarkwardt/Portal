namespace Markwardt.Portal.Dev.Tests;

/// <summary>What deleting or disabling an account does to what it has in Dev.</summary>
public sealed class AccountDeletionTests
{
    [Fact]
    public async Task ItsOwnThingsGoAndWithoutItsContentWhatItWroteStays()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "developer", Role = Role.Host });
        RunnerRig runner = await RunnerRig.Register(rig, "developer", "Mine");
        string engine = await rig.AddEngine("Mine", "developer", runner.Id);
        string agent = await rig.AddAgent("Own", "developer", [[engine]]);
        string change = await rig.Report();
        await rig.Send("developer", new AddComment { ChangeId = change, Text = "Kept words." });
        await rig.Send("developer", new SavePrompt { ChangeId = change, Text = "Nobody saw this." });
        await rig.Send("developer", new AskHelp { SuiteId = rig.SuiteId, Text = "How?" });
        await rig.Settle();

        await Delete(rig, "developer", false);

        GlobalState global = rig.Store.Global;
        SuiteState suite = rig.Store.Suite(rig.SuiteId)!;
        Assert.DoesNotContain(global.Engines, item => item.OwnerId == "developer");
        Assert.Null(global.Agents.Find(agent));
        Assert.Equal((true, "", "", ""), (global.Runners.Find(runner.Id)!.IsRemoved, global.Runners.Find(runner.Id)!.UserId, global.Runners.Find(runner.Id)!.Name, global.Runners.Find(runner.Id)!.MachineId));
        Assert.DoesNotContain(global.RunnerNames, item => item.Id.StartsWith("developer/", StringComparison.Ordinal));
        Assert.False(suite.Data.Members.ContainsKey("developer"));
        Assert.DoesNotContain("developer", suite.Data.TrackerIds);
        Assert.Null(suite.Help.Find("developer"));
        Assert.DoesNotContain(suite.Changes.Find(change)!.Prepared, prompt => prompt.IsPrivate);
        Assert.Equal("Kept words.", Assert.Single(suite.Changes.Find(change)!.Comments).Text);
        Assert.NotEmpty(suite.Changes.Find(change)!.Report);

        // What is another's stays.
        Assert.NotNull(global.Engines.Find(rig.EngineId));
        Assert.NotNull(global.Runners.Find(rig.Runner.Id));
    }

    [Fact]
    public async Task WithItsContentWhatItWroteGoesAndWhatOthersBuiltOnStays()
    {
        await using Rig rig = await Rig.Create();
        string file = await Attach(rig, "reporter", "theirs.txt");
        string alone = await rig.Reported(text: "Only mine\nNobody else wrote here.");
        string shared = await rig.Reported(text: "Answered\nBy another.");
        await rig.Send("developer", new AddComment { ChangeId = shared, Text = "An answer." });
        string change = await rig.Report();
        await rig.Send("reporter", new AddComment { ChangeId = change, Text = "Quoted words.", AttachmentIds = [file] });
        string comment = (await rig.Change(change)).Comments[^1].Id;
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Do what is quoted.", QuoteIds = [comment] });
        await rig.Complete(change);
        ChangeData worked = rig.Store.Suite(rig.SuiteId)!.Changes.Find(change)!;
        Assert.NotEmpty(worked.Sessions);
        string path = Path.Combine(rig.Spaces.At("attachments", rig.SuiteId), file);
        Assert.True(File.Exists(path));

        await Delete(rig, "reporter", true);

        SuiteState suite = rig.Store.Suite(rig.SuiteId)!;
        ChangeData kept = suite.Changes.Find(change)!;
        Assert.Null(suite.Changes.Find(alone));
        Assert.Equal("", suite.Changes.Find(shared)!.Report);
        Assert.Equal("An answer.", Assert.Single(suite.Changes.Find(shared)!.Comments).Text);
        Assert.Empty(kept.Comments);
        Assert.Empty(kept.Sessions);
        Assert.All(kept.Thread, entry => Assert.DoesNotContain(entry.Quotes, quote => quote.AuthorId == "reporter"));
        Assert.Contains(kept.Thread, entry => entry.Text == "Do what is quoted.");
        Assert.Null(suite.Attachments.Find(file));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task ItIsDoneAgainToASuiteRestoredFromBeforeIt()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("reporter", new AddComment { ChangeId = change, Text = "To be forgotten." });

        // Nothing may run while a suite is restored, and a report has its title made.
        await rig.Describe(change, "Title");
        string backup = await rig.BackUp();

        await Delete(rig, "reporter", true);
        await rig.Admin(new RestoreSuiteBackup { SuiteId = rig.SuiteId, Backup = backup });

        Assert.Empty(rig.Store.Suite(rig.SuiteId)!.Changes.Find(change)!.Comments);
        Assert.False(rig.Store.Suite(rig.SuiteId)!.Data.Members.ContainsKey("reporter"));
        Assert.Contains("reporter", await File.ReadAllTextAsync(Path.Combine(rig.Spaces.At("backups"), "deleted-accounts.json")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARestoredListOfAllOfDevHasItDeletedAgainWhenThePortalAsks()
    {
        await using Rig rig = await Rig.Create();
        IPortalModuleHooks hooks = rig.Get<IPortalModuleHooks>();
        RunnerRig runner = await RunnerRig.Register(rig, "developer", "Mine");
        string engine = await rig.AddEngine("Mine", "developer", runner.Id);
        string folder = Directory.CreateDirectory(Path.Combine(rig.Folder, "portal-backup")).FullName;
        await hooks.Backup(folder);
        await Delete(rig, "developer", false);

        await hooks.Restore(folder);
        Assert.NotNull(await rig.Store.Run(() => rig.Store.Global.Engines.Find(engine)));
        await hooks.DeleteAccount("developer", false);

        Assert.Null(await rig.Store.Run(() => rig.Store.Global.Engines.Find(engine)));
    }

    [Fact]
    public async Task ItIsAskedForAgainWhereASuiteCannotBeReached()
    {
        await using Rig rig = await Rig.Create();
        rig.Spaces.Away.Add("repositories");

        DevException refused = await Assert.ThrowsAsync<DevException>(() => Delete(rig, "reporter", true));
        Assert.Equal(503, refused.Status);

        rig.Spaces.Away.Clear();
        await rig.Get<IPortalModuleHooks>().DeleteAccount("reporter", true);
        Assert.False(rig.Store.Suite(rig.SuiteId)!.Data.Members.ContainsKey("reporter"));
    }

    [Fact]
    public async Task ADisabledAccountStopsWhatItSetToHappenAndItsEnginesAreNotUsed()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("developer", new StartLoop { ChangeId = change, Text = "Again.", MaxRuns = 3 });
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Later.", Queue = true });

        rig.Disabled.Add("developer");
        rig.Disabled.Add("outsider");
        await rig.Get<IPortalModuleHooks>().SetDisabled("developer", true);
        await rig.Complete(change);
        await rig.Tick();

        ChangeView view = await rig.Change(change);
        Assert.Null(view.Loop);
        Assert.Empty(view.Queued);
        Assert.Single(rig.Runner.Jobs, job => job.Kind == JobKind.Work);

        MembersView members = await rig.Send("owner", new GetMembers { SuiteId = rig.SuiteId });
        Assert.Equal("developer", members.Members.Single(member => member.User.Id == "developer").User.Name);
        Assert.DoesNotContain(members.Addable, person => person.Id is "developer" or "outsider");
    }

    [Fact]
    public async Task ASuiteWithNoOwnerWhoMaySignInIsMarkedForPortalAdmins()
    {
        await using Rig rig = await Rig.Create();
        rig.AddUser("admin", true);

        Assert.Equal(["The suite Suite is left without an owner."], await rig.Get<IPortalModuleHooks>().DeletionWarnings("owner"));
        Assert.Empty(await rig.Get<IPortalModuleHooks>().DeletionWarnings("manager"));
        Assert.False(Assert.Single((await rig.Send("admin", new ListSuites())).Suites).IsOwnerless);

        rig.Disabled.Add("owner");
        await rig.Get<IPortalModuleHooks>().SetDisabled("owner", true);

        Assert.True(Assert.Single((await rig.Send("admin", new ListSuites())).Suites).IsOwnerless);
        Assert.True((await rig.Send("admin", new GetSuite { SuiteId = rig.SuiteId })).IsOwnerless);
        Assert.False(Assert.Single((await rig.Send("manager", new ListSuites())).Suites).IsOwnerless);
    }

    [Fact]
    public async Task APersonIsShownWithTheRoleTheyHaveInTheSuiteAndNoneOtherwise()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("reporter", new AddComment { ChangeId = change, Text = "One." });
        await rig.Send("developer", new AddComment { ChangeId = change, Text = "Two." });
        await rig.Send("owner", new RemoveMember { SuiteId = rig.SuiteId, UserId = "reporter" });

        IReadOnlyList<Comment> comments = (await rig.Change(change)).Comments;

        Assert.Equal([Role.None, Role.Developer], comments.Select(comment => comment.Author.Role));
    }

    [Fact]
    public async Task AnExportHoldsWhatTheAccountHasAndNothingOfAnothers()
    {
        await using Rig rig = await Rig.Create();
        string file = await Attach(rig, "reporter", "theirs.txt");
        string change = await rig.Reported(text: "Mine\nWritten by me.");
        await rig.Send("reporter", new AddComment { ChangeId = change, Text = "My comment.", AttachmentIds = [file] });
        await rig.Send("developer", new AddComment { ChangeId = change, Text = "Another's comment." });
        string theirs = await rig.AddEngine("Own", "reporter", provider: ProviderKind.Codex);
        string helper = (await rig.Send("reporter", new SaveAgent { Agent = rig.Named("Theirs", [[theirs]]) })).Id;
        await rig.Send("reporter", new SaveAgent { Agent = rig.Named("Helped", [[theirs]]) with { Helpers = [new() { AgentId = helper, Purpose = "Reviews" }] } });
        Written export = new();

        await rig.Get<IPortalModuleHooks>().Export("reporter", export);

        Assert.Contains("My comment.", export.Text("comments.json"), StringComparison.Ordinal);
        Assert.DoesNotContain("Another's comment.", export.Text("comments.json"), StringComparison.Ordinal);
        Assert.Contains("Written by me.", export.Text("reports.json"), StringComparison.Ordinal);
        Assert.Equal("Hidden.", export.Text($"attachments/{file}/theirs.txt"));
        Assert.DoesNotContain("Claude", export.Text("engines.json"), StringComparison.Ordinal);
        Assert.Contains("Reviews", export.Text("agents.json"), StringComparison.Ordinal);
    }

    private static async Task Delete(Rig rig, string user, bool withContent)
    {
        await rig.Get<IPortalModuleHooks>().DeleteAccount(user, withContent);
        rig.RemoveUser(user);
    }

    private static async Task<string> Attach(Rig rig, string user, string name)
    {
        using MemoryStream content = new("Hidden."u8.ToArray());
        Caller caller = new() { User = rig.AddUser(user), AppUrl = Rig.AppUrl, PortalUrl = "https://portal.test/" };
        return (await rig.Get<IAttachments>().Upload(rig.SuiteId, name, content, caller)).Id;
    }

    private sealed class Written : IPortalExport
    {
        private readonly ConcurrentDictionary<string, Kept> files = new();

        public Task<Stream> Create(string path, CancellationToken cancellation = default)
            => Task.FromResult<Stream>(files[path] = new Kept());

        public string Text(string path)
            => Encoding.UTF8.GetString(files[path].ToArray());

        private sealed class Kept : MemoryStream;
    }
}
