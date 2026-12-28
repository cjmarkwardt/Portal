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
    public async Task RolesAndSideRolesAreAddedEditedOrderedAndRemoved()
    {
        await using Rig rig = await Rig.Create();
        string developer = await rig.Role("Developer");
        string tester = (await rig.Send("owner", new SaveRole { SuiteId = rig.SuiteId, Name = "Tester", Position = 1 })).Id;
        await rig.Send("owner", new SaveRole { SuiteId = rig.SuiteId, RoleId = tester, Name = "QA", Position = 1 });
        string side = (await rig.Send("owner", new SaveSideRole { SuiteId = rig.SuiteId, Name = "Releaser", BaseRoleId = tester })).Id;
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SaveRole { SuiteId = rig.SuiteId, Name = "qa", Position = 0 }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", new SaveRole { SuiteId = rig.SuiteId, Name = "Mine", Position = 0 }));

        PermissionTable table = await rig.Send("owner", new GetTable { SuiteId = rig.SuiteId });
        Assert.Equal(["Anyone", "Signed In", "Reporter", "QA", "Developer", "Manager", "Owner", "Releaser"], table.Columns.Select(column => column.Name));
        await rig.Send("owner", new SetCell { SuiteId = rig.SuiteId, RoleId = side, Key = PermissionKeys.ManageReleases, State = CellState.Ticked });
        await rig.Send("owner", new SetMemberRoles { SuiteId = rig.SuiteId, UserId = "reporter", RoleId = tester, SideRoleIds = [side] });
        await rig.Send("reporter", new PreviewRelease { LineId = rig.LineId });

        await rig.Send("owner", new RemoveRole { SuiteId = rig.SuiteId, RoleId = tester, ReplacementRoleId = developer });
        Member member = (await rig.Send("owner", new GetMembers { SuiteId = rig.SuiteId })).Members.Single(item => item.User.Id == "reporter");
        Assert.Equal(developer, member.RoleId);
        Assert.Empty(member.SideRoleIds);
        Assert.DoesNotContain((await rig.Send("owner", new GetTable { SuiteId = rig.SuiteId })).Columns, column => column.Id == side);

        string other = (await rig.Send("owner", new SaveSideRole { SuiteId = rig.SuiteId, Name = "Helper", BaseRoleId = developer })).Id;
        await rig.Send("owner", new SetMemberRoles { SuiteId = rig.SuiteId, UserId = "reporter", RoleId = developer, SideRoleIds = [other] });
        await rig.Send("owner", new RemoveRole { SuiteId = rig.SuiteId, RoleId = other });
        Assert.Empty((await rig.Send("owner", new GetMembers { SuiteId = rig.SuiteId })).Members.Single(item => item.User.Id == "reporter").SideRoleIds);
    }

    [Fact]
    public async Task RemovingARoleMembersHaveTakesAChoiceOfWhereTheyMove()
    {
        await using Rig rig = await Rig.Create();
        string developer = await rig.Role("Developer");
        string unused = (await rig.Send("owner", new SaveRole { SuiteId = rig.SuiteId, Name = "Tester", Position = 0 })).Id;
        Assert.Equal(1, (await rig.Send("owner", new PreviewRemoveRole { SuiteId = rig.SuiteId, RoleId = developer })).Members);

        await rig.Send("owner", new RemoveRole { SuiteId = rig.SuiteId, RoleId = unused });
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new RemoveRole { SuiteId = rig.SuiteId, RoleId = developer }));
        Assert.Equal(developer, await rig.Role("Developer"));

        await rig.Send("owner", new RemoveRole { SuiteId = rig.SuiteId, RoleId = developer, ReplacementRoleId = Roles.SignedIn });
        Assert.Equal(Roles.SignedIn, (await rig.Send("owner", new GetMembers { SuiteId = rig.SuiteId })).Members.Single(item => item.User.Id == "developer").RoleId);
        Assert.Null((await rig.Send("developer", new GetSuite { SuiteId = rig.SuiteId })).RoleName);
    }

    [Fact]
    public async Task SideRolesAreDeletedWithTheRoleTheyBranchOff()
    {
        await using Rig rig = await Rig.Create();
        string developer = await rig.Role("Developer");
        string manager = await rig.Role("Manager");
        string side = (await rig.Send("owner", new SaveSideRole { SuiteId = rig.SuiteId, Name = "Releaser", BaseRoleId = developer, ProductId = rig.ProductId })).Id;
        await rig.Send("owner", new SetCell { SuiteId = rig.SuiteId, ProductId = rig.ProductId, RoleId = side, Key = PermissionKeys.ManageReleases, State = CellState.Enabled });
        await rig.Send("owner", new SetMemberRoles { SuiteId = rig.SuiteId, UserId = "reporter", RoleId = await rig.Role("Reporter"), SideRoleIds = [side] });

        RoleRemoval removal = await rig.Send("owner", new PreviewRemoveRole { SuiteId = rig.SuiteId, RoleId = developer });
        Assert.Equal(("Releaser", "App", 1), Assert.Single(removal.SideRoles.Select(item => (item.Name, item.ProductName, item.Holders))));

        await rig.Send("owner", new RemoveRole { SuiteId = rig.SuiteId, RoleId = developer, ReplacementRoleId = manager });
        SuiteState suite = await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!);
        Assert.DoesNotContain(suite.Data.Roles, role => role.Id == side);
        Assert.Empty(suite.Data.Members["reporter"].SideRoleIds);
        Assert.DoesNotContain(suite.Products.Single().Cells.Keys, cell => cell.StartsWith(side, StringComparison.Ordinal));
    }

    [Fact]
    public async Task RemovingARoleTakesAChoiceForTheLinksThatCanStillBeUsed()
    {
        await using Rig rig = await Rig.Create();
        string reporter = await rig.Role("Reporter");
        string manager = await rig.Role("Manager");
        rig.Invites.Add(new() { Id = "open", Url = "https://portal.test/open" });
        rig.Invites.Add(new() { Id = "spent", Url = "https://portal.test/spent", UsesLeft = 0, Joined = ["outsider"] });
        await rig.Store.Run(() =>
        {
            List<InviteData> invites = rig.Store.Suite(rig.SuiteId)!.Data.Invites;
            invites.Add(new() { Id = "open", RoleId = reporter, MakerId = "manager" });
            invites.Add(new() { Id = "spent", RoleId = reporter, MakerId = "manager" });
        });

        // Whoever joined by a link counts among the members before it goes.
        RoleRemoval removal = await rig.Send("owner", new PreviewRemoveRole { SuiteId = rig.SuiteId, RoleId = reporter });
        Assert.Equal((2, 1, 0), (removal.Members, removal.InviteLinks, removal.RevokedLinks));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new RemoveRole { SuiteId = rig.SuiteId, RoleId = reporter, ReplacementRoleId = Roles.SignedIn }));

        await rig.Send("owner", new RemoveRole { SuiteId = rig.SuiteId, RoleId = reporter, ReplacementRoleId = Roles.SignedIn, InviteRoleId = manager });

        // A manager may not give their own role, so the link stands on the owner who chose it and is not revoked.
        await rig.Send("owner", new GetMembers { SuiteId = rig.SuiteId });
        InviteData kept = Assert.Single(await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Data.Invites));
        Assert.Equal(("open", manager, "owner"), (kept.Id, kept.RoleId, kept.MakerId));
    }

    [Fact]
    public async Task ALinkForNewAccountsIsRevokedWhenWhoeverRemovesItsRoleMayNotInviteThem()
    {
        await using Rig rig = await Rig.Create();
        string reporter = await rig.Role("Reporter");
        rig.AddUser("owner", "create-suites");
        rig.Invites.Add(new() { Id = "link", Url = "https://portal.test/link", AllowsSignUp = true });
        rig.AddUser("manager", "invite");
        await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Data.Invites.Add(new() { Id = "link", RoleId = reporter, MakerId = "manager" }));

        RoleRemoval removal = await rig.Send("owner", new PreviewRemoveRole { SuiteId = rig.SuiteId, RoleId = reporter });
        Assert.Equal((0, 1), (removal.InviteLinks, removal.RevokedLinks));
        await rig.Send("owner", new RemoveRole { SuiteId = rig.SuiteId, RoleId = reporter, ReplacementRoleId = Roles.SignedIn });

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

        SaveSuiteSettings save = new() { SuiteId = id, Name = "Plain", StatusMinutes = 5, BackupHours = 24, BackupLocation = Path.Combine(rig.Folder, "later") };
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
    public async Task ALocalEngineIsOnlyItsOwnersUntilTheirPersonalTableSaysOtherwise()
    {
        await using Rig rig = await Rig.Create();
        await rig.Store.Run(() =>
        {
            rig.Store.Global.Computers.Add(new() { Id = "pc", UserId = "developer", Name = "PC", IsIsolationReady = true });
        });
        string engine = (await rig.Send("developer", new SaveEngine { SuiteId = rig.SuiteId, Engine = new() { Id = "", Name = "Mine", Provider = ProviderKind.Claude, IsLocal = true, ComputerId = "pc" } })).Id;
        string change = await rig.Report();
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SendPrompt { ChangeId = change, EngineId = engine, Text = "Fix it." }));

        await rig.Send("developer", new SetPersonalCell { SuiteId = rig.SuiteId, EngineId = engine, RoleId = await rig.Role("Manager"), Ticked = true });

        PermissionTable table = await rig.Send("developer", new GetPersonalTable { SuiteId = rig.SuiteId });
        Assert.Equal(["Manager", "Owner"], table.Cells.Where(cell => cell.State == CellState.Ticked).Select(cell => table.Columns.Single(column => column.Id == cell.RoleId).Name));
        Assert.Empty((await rig.Send("owner", new GetPersonalTable { SuiteId = rig.SuiteId })).Rows);
        await rig.Send("manager", new SendPrompt { ChangeId = change, EngineId = engine, Text = "Fix it." });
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
