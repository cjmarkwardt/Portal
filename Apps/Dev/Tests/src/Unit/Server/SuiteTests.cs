namespace Markwardt.Portal.Dev.Tests;

public sealed class SuiteTests
{
    [Fact]
    public async Task TheListOfSuitesCountsWhatEachViewerMaySee()
    {
        await using Rig rig = await Rig.Create();
        await rig.Report();
        string cancelled = await rig.Report();
        await rig.Send("developer", new CancelChange { ChangeId = cancelled });

        SuiteSummary seen = Assert.Single((await rig.Send("owner", new ListSuites())).Suites);
        IReadOnlyList<SuiteSummary> unseen = (await rig.Send("outsider", new ListSuites())).Suites;

        Assert.Equal((1, 1, 0), (seen.Products, seen.OpenChanges, seen.Waiting));
        Assert.All(unseen, suite => Assert.Equal(0, suite.OpenChanges));
    }

    [Fact]
    public async Task CommentsAreEditedByTheirAuthorDeletedByModeratorsAndStoppedByALock()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("reporter", new AddComment { ChangeId = change, Text = "First." });
        string comment = (await rig.Change(change)).Comments[0].Id;

        await rig.Send("reporter", new EditComment { ChangeId = change, CommentId = comment, Text = "Edited." });
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new EditComment { ChangeId = change, CommentId = comment, Text = "Theirs." }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new EditComment { ChangeId = change, CommentId = comment, Text = " " }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new LockDiscussion { ChangeId = change, Locked = true }));
        await rig.Send("developer", new LockDiscussion { ChangeId = change, Locked = true });
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new AddComment { ChangeId = change, Text = "More." }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new EditComment { ChangeId = change, CommentId = comment, Text = "Again." }));
        await rig.Send("developer", new AddComment { ChangeId = change, Text = "Closed." });

        Assert.Equal(["Edited.", "Closed."], (await rig.Change(change)).Comments.Select(item => item.Text));
        await rig.Send("developer", new DeleteComment { ChangeId = change, CommentId = comment });
        Assert.Equal("Closed.", Assert.Single((await rig.Change(change)).Comments).Text);
        Assert.Equal("Something is wrong\nWith details.", (await rig.Change(change)).Report);
    }

    [Fact]
    public async Task LabelsAreOfTheSuiteOrAProductAndLeaveChangesWhenRemoved()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        string suite = (await rig.Send("manager", new SaveLabel { SuiteId = rig.SuiteId, Label = new() { Id = "", Name = "Bug", Color = "red" }, })).Id;
        string product = (await rig.Send("manager", new SaveLabel { SuiteId = rig.SuiteId, Label = new() { Id = "", Name = "UI", Color = "#00f", ProductId = rig.ProductId } })).Id;
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new SaveLabel { SuiteId = rig.SuiteId, Label = new() { Id = suite, Name = "No", Color = "red" } }));

        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", new SaveLabel { SuiteId = rig.SuiteId, Label = new() { Id = "", Name = "bug", Color = "red", ProductId = rig.ProductId } }));

        await rig.Send("developer", new SetLabels { ChangeId = change, LabelIds = [suite, product, "unknown"] });
        Assert.Equal(2, (await rig.Change(change)).Summary.LabelIds.Count);
        Assert.Single((await rig.Send("developer", new ListChanges { SuiteId = rig.SuiteId, LabelId = product })).Changes);
        await rig.Send("manager", new RemoveLabel { SuiteId = rig.SuiteId, LabelId = suite });

        Assert.Equal([product], (await rig.Change(change)).Summary.LabelIds);
    }

    [Fact]
    public async Task InstructionsFollowTheirSwitchesAndRulesAndReachTheAi()
    {
        await using Rig rig = await Rig.Create();
        string first = (await rig.Send("owner", new SaveInstruction { SuiteId = rig.SuiteId, Name = "Style", Text = "Use tabs.", DefaultOn = true })).Id;
        string second = (await rig.Send("owner", new SaveInstruction
        {
            SuiteId = rig.SuiteId,
            Name = "Care",
            Text = "Be careful.",
            DefaultOn = false,
            MajorRules = [new() { ProductId = rig.ProductId, Major = 0, On = true }],
        })).Id;

        // A new item is on everywhere.
        Assert.All((await rig.Send("owner", new GetInstructions { SuiteId = rig.SuiteId })).Items, item => Assert.Empty(item.OffLineIds));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new SwitchInstruction { SuiteId = rig.SuiteId, InstructionId = first, LineId = rig.LineId, On = false }));
        await rig.Send("manager", new SwitchInstruction { SuiteId = rig.SuiteId, InstructionId = first, LineId = rig.LineId, On = false });
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        Assert.Contains("Be careful.", rig.Job(change).Instructions, StringComparison.Ordinal);
        Assert.DoesNotContain("Use tabs.", rig.Job(change).Instructions, StringComparison.Ordinal);

        string minor = (await rig.Send("manager", new CreateLine { ProductId = rig.ProductId, Major = 0 })).Id;
        string major = (await rig.Send("manager", new CreateLine { ProductId = rig.ProductId })).Id;

        InstructionsView view = await rig.Send("owner", new GetInstructions { SuiteId = rig.SuiteId });
        Assert.DoesNotContain(minor, view.Items.Single(item => item.Id == second).OffLineIds);
        Assert.Contains(major, view.Items.Single(item => item.Id == second).OffLineIds);
        Assert.DoesNotContain(major, view.Items.Single(item => item.Id == first).OffLineIds);
        await rig.Send("owner", new RemoveInstruction { SuiteId = rig.SuiteId, InstructionId = first });
        Assert.Single((await rig.Send("owner", new GetInstructions { SuiteId = rig.SuiteId })).Items);
    }

    [Fact]
    public async Task NewLinesStartFromThePreviousOneAndUseWhatItUses()
    {
        await using Rig rig = await Rig.Create();
        string library = (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Library", Kind = ProductKind.Maintained })).Id;
        string used = (await rig.Send("owner", new GetProduct { ProductId = library })).Lines[0].Id;
        await rig.Send("manager", new SetLineUses { LineId = rig.LineId, UsedLineIds = [used] });

        string minor = (await rig.Send("manager", new CreateLine { ProductId = rig.ProductId, Major = 0 })).Id;
        string major = (await rig.Send("manager", new CreateLine { ProductId = rig.ProductId })).Id;
        string patch = (await rig.Send("manager", new CreateLine { ProductId = rig.ProductId, Major = 0 })).Id;

        IReadOnlyList<CreateBranch> branches = rig.Worker.Of<CreateBranch>();
        Assert.Equal([rig.LineId, minor, minor], branches.Select(item => item.FromLineId));
        Assert.Equal(["1.0", "0.3", "0.2", "0.1"], (await rig.Send("owner", new GetProduct { ProductId = rig.ProductId })).Lines.Select(item => item.Name));
        Assert.Equal(used, Assert.Single((await rig.Send("manager", new GetLine { LineId = major })).Uses).LineId);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", new SetLineUses { LineId = used, UsedLineIds = [patch] }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SetProductState { ProductId = library, State = LifeState.Retired }));
    }

    [Fact]
    public async Task ALinkIsRevokedWhenItsMakerMayNoLongerGiveItsRole()
    {
        await using Rig rig = await Rig.Create();
        rig.Invites.Add(new() { Id = "link", Url = "https://portal.test/link" });
        await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Data.Invites.Add(new() { Id = "link", Role = Role.Developer, MakerId = "manager" }));
        Assert.Single((await rig.Send("owner", new GetMembers { SuiteId = rig.SuiteId })).Invites);

        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "manager", Role = Role.Developer });

        Assert.Empty((await rig.Send("owner", new GetMembers { SuiteId = rig.SuiteId })).Invites);
        Assert.Empty(await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Data.Invites));
    }

    [Fact]
    public async Task ASuiteNeedsNoBackupFolder()
    {
        await using Rig rig = await Rig.Create();
        string id = (await rig.Send("owner", new CreateSuite { Name = "Plain", Location = Path.Combine(rig.Folder, "plain") })).Id;

        await rig.Tick();
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new BackupNow { SuiteId = id }));
        SuiteSettings settings = await rig.Send("owner", new GetSuiteSettings { SuiteId = id });
        Assert.Equal(("", 0), (settings.BackupLocation, settings.Backups.Count));
        Assert.DoesNotContain(rig.Worker.Of<BackUpSuite>(), request => request.Suite.Id == id);

        SaveSuiteSettings save = new() { SuiteId = id, Name = "Plain", SourceRole = Role.Developer, IsPublic = false, StatusMinutes = 5, BackupHours = 24, BackupLocation = Path.Combine(rig.Folder, "later") };
        await rig.Send("owner", save);
        await rig.Send("owner", new BackupNow { SuiteId = id });
        await rig.Send("owner", save with { BackupLocation = "" });
        Assert.Equal("", (await rig.Send("owner", new GetSuiteSettings { SuiteId = id })).BackupLocation);
    }

    [Fact]
    public async Task AFolderDevMayNotUseIsRefusedNamingItsAccount()
    {
        // Folder modes are how this is made to happen, and Dev's server only runs on Linux.
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        await using Rig rig = await Rig.Create();
        string closed = Directory.CreateDirectory(Path.Combine(rig.Folder, "closed")).FullName;
        File.SetUnixFileMode(closed, UnixFileMode.None);

        try
        {
            DevException refused = await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new CreateSuite { Name = "Shut", Location = Path.Combine(closed, "suite") }));

            Assert.Contains($"the account {Environment.UserName}", refused.Message, StringComparison.Ordinal);
        }
        finally
        {
            File.SetUnixFileMode(closed, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public async Task ARemovedMemberLosesTheirRolesAndWhatTheySetToHappen()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("developer", new StartLoop { ChangeId = change, Text = "Again.", MaxRuns = 3 });
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Later.", Queue = true });
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new RemoveMember { SuiteId = rig.SuiteId, UserId = "developer" }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new RemoveMember { SuiteId = rig.SuiteId, UserId = "owner" }));

        await rig.Send("manager", new RemoveMember { SuiteId = rig.SuiteId, UserId = "developer" });
        await rig.Complete(change);
        await rig.Tick();

        Assert.Single(rig.Worker.Of<StartJob>(), job => job.Kind == JobKind.Work);
        Assert.Equal(ChangeState.Ready, (await rig.Change(change)).Summary.State);
        Assert.Null((await rig.Change(change)).Loop);
    }

    [Fact]
    public async Task ALocalEngineIsOnlyItsOwnersUntilShared()
    {
        await using Rig rig = await Rig.Create();
        await rig.Store.Run(() =>
        {
            rig.Store.Global.Computers.Add(new() { Id = "pc", UserId = "developer", Name = "PC", IsIsolationReady = true });
        });
        EngineInfo mine = new() { Id = "", Name = "Mine", Provider = ProviderKind.Claude, IsLocal = true, ComputerId = "pc" };
        mine = mine with { Id = (await rig.Send("developer", new SaveEngine { SuiteId = rig.SuiteId, Engine = mine })).Id };
        string change = await rig.Report();
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SendPrompt { ChangeId = change, EngineId = mine.Id, Text = "Fix it." }));

        await rig.Send("developer", new SaveEngine { SuiteId = rig.SuiteId, Engine = mine with { IsShared = true } });

        await rig.Send("manager", new SendPrompt { ChangeId = change, EngineId = mine.Id, Text = "Fix it." });
        Assert.DoesNotContain(rig.Worker.Of<StartJob>(), job => job.Kind == JobKind.Work);
    }

    [Fact]
    public async Task ASuiteWhoseDriveIsLostIsNotHeldBackByWhatIsRememberedOfIt()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new BackupNow { SuiteId = rig.SuiteId });
        string backup = (await rig.Send("owner", new GetSuiteSettings { SuiteId = rig.SuiteId })).Backups[0];
        string lost = Path.Combine(rig.Folder, "suite");
        Directory.Delete(lost, true);
        await rig.Restart();
        Assert.Empty((await rig.Send("owner", new ListSuites())).Suites);

        // The fake worker writes no backup of its own, so the records and folders are all there is.
        string id = (await rig.Send("owner", new RestoreBackup { BackupFolder = Path.Combine(rig.Folder, "backup", rig.SuiteId, backup), Location = lost })).Id;

        Assert.Equal(rig.SuiteId, id);
        Assert.Single((await rig.Send("owner", new ListSuites())).Suites);
        Assert.Equal(Path.Combine(lost), (await rig.Send("owner", new GetSuiteSettings { SuiteId = id })).Location);
    }

    [Fact]
    public async Task ARetiredSuiteTakesNoWorkAndItsReleasesAreRetired()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Merged();
        string release = (await rig.Send("manager", new MakeRelease { LineId = rig.LineId })).Id;
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SetSuiteState { SuiteId = rig.SuiteId, State = LifeState.Retired }));
        ReleaseTests.Publish(rig, rig.Worker.Of<BuildRelease>()[^1]);
        await rig.Pump();
        string token = (await rig.Send("manager", new CreateToken { ProductId = rig.ProductId, Name = "Portal" })).Text;
        await rig.Send("manager", new RemoveToken { ProductId = rig.ProductId, TokenId = (await rig.Send("manager", new GetProduct { ProductId = rig.ProductId })).Tokens[0].Id });
        Assert.NotEmpty(token);
        Assert.Empty((await rig.Send("manager", new GetProduct { ProductId = rig.ProductId })).Tokens);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", new SetSuiteState { SuiteId = rig.SuiteId, State = LifeState.Retired }));

        await rig.Send("owner", new SetSuiteState { SuiteId = rig.SuiteId, State = LifeState.Retired });

        Assert.True((await rig.Send("manager", new GetRelease { ReleaseId = release })).Summary.IsRetired);
        await Assert.ThrowsAsync<DevException>(() => rig.Report());
        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", new SetReleaseState { ReleaseId = release, Retired = false }));
        Assert.Equal(ChangeState.Released, (await rig.Change(change)).Summary.State);
    }
}
