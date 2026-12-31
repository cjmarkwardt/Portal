namespace Markwardt.Portal.Tests.Unit;

/// <summary>The rules of what is told: which kinds are on, who is left out, and what reaches a device.</summary>
public sealed class NoticeTests
{
    private readonly Mock<INoticeStore> store = new();
    private readonly Mock<IPushService> push = new();
    private readonly Mock<IUserStore> users = new();
    private readonly Mock<IAccessService> access = new();
    private readonly Mock<IAppStore> apps = new();
    private readonly FakeTime time = new();
    private readonly Screens screens;
    private readonly NoticeKinds kinds;
    private readonly Notices notices;

    public NoticeTests()
    {
        Mock<IPortalModule> module = new();
        module.SetupGet(one => one.Manifest).Returns(Make.Manifest() with
        {
            Open = true,
            NoticeKinds = [new() { Id = "needs", Name = "Needs You", StartsOn = true }, new() { Id = "activity", Name = "Activity" }],
        });
        kinds = new(new ModuleCatalog([new BuiltInModule { Instance = module.Object }]));
        screens = new(time);
        users.Setup(one => one.Find(It.IsAny<string>(), default)).ReturnsAsync((string id, CancellationToken _) => Make.User(id) with { IsDisabled = id == "disabled" });
        access.Setup(one => one.For(It.IsAny<string>(), default)).ReturnsAsync((string id, CancellationToken _) => new Access { Held = id == "admin" ? [HeldRole.Admin] : [] });
        apps.Setup(one => one.Find("notes", default)).ReturnsAsync(new AppRecord { Manifest = Make.Manifest(), Subdomain = "notes" });
        long next = 0;
        store.Setup(one => one.Add(It.IsAny<StoredNotice>(), It.IsAny<bool>(), default)).ReturnsAsync(() => ++next);
        notices = new(store.Object, kinds, screens, push.Object, users.Object, access.Object, apps.Object, Make.Config());
    }

    [Fact]
    public void OnlyWhatMattersStartsOnAndThePortalsOwnKindsAreForAdministrators()
    {
        IReadOnlyList<NoticeKind> all = kinds.For(new Access { Held = [HeldRole.Admin] });

        Assert.Equal(["accounts", "reports", "storage", "backups", "needs"], all.Where(kind => kind.StartsOn).Select(kind => kind.Id));
        Assert.Equal(["updates", "activity"], all.Where(kind => !kind.StartsOn).Select(kind => kind.Id));
        Assert.Equal(["needs", "activity"], kinds.For(new Access { Held = [] }).Select(kind => kind.Id));
    }

    [Fact]
    public async Task AKindThatIsOffAddsNoNoticeUnlessItWasAskedFor()
    {
        await notices.Send("notes", Notice("activity"), ["u1"]);
        store.Verify(one => one.Add(It.IsAny<StoredNotice>(), It.IsAny<bool>(), default), Times.Never);
        push.Verify(one => one.Queue(It.IsAny<PushMessage>()), Times.Never);

        await notices.Send("notes", Notice("activity") with { IsAsked = true }, ["u1"]);
        store.Verify(one => one.Add(It.Is<StoredNotice>(added => added.Kind == "activity"), false, default), Times.Once);
    }

    [Fact]
    public async Task WhatSomeoneChoseGoesBeforeHowTheKindStarts()
    {
        store.Setup(one => one.Choice("on", "notes", "activity", default)).ReturnsAsync(true);
        store.Setup(one => one.Choice("off", "notes", "needs", default)).ReturnsAsync(false);

        await notices.Send("notes", Notice("activity"), ["on", "u1"]);
        await notices.Send("notes", Notice("needs"), ["off", "u1"]);

        store.Verify(one => one.Add(It.IsAny<StoredNotice>(), false, default), Times.Exactly(2));
        store.Verify(one => one.Add(It.Is<StoredNotice>(added => added.UserId == "on" && added.Kind == "activity"), false, default));
        store.Verify(one => one.Add(It.Is<StoredNotice>(added => added.UserId == "u1" && added.Kind == "needs"), false, default));
    }

    [Fact]
    public async Task NothingGoesToWhoMayNotBeToldOrIsLookingAtIt()
    {
        screens.Show("looking", "tab", "notes", ["change:1"]);

        await notices.Send("notes", Notice("needs"), ["looking", "disabled"]);
        await notices.Send(NoticeKinds.Portal, Notice(NoticeKinds.Accounts), ["u1"]);

        store.Verify(one => one.Add(It.IsAny<StoredNotice>(), It.IsAny<bool>(), default), Times.Never);
    }

    [Fact]
    public async Task ADeviceIsToldWithATagOfTheThingAndTheAddressOfItsModule()
    {
        List<PushMessage> queued = [];
        push.Setup(one => one.Queue(It.IsAny<PushMessage>())).Callback<PushMessage>(queued.Add);

        await notices.Send("notes", Notice("needs") with { Title = new string('t', 300) }, ["u1", "u1"]);
        await notices.Send(NoticeKinds.Portal, Notice(NoticeKinds.Accounts) with { Path = "?dialog=admin" }, ["admin"]);

        Assert.Equal(["https://notes.example.test/changes/1", "https://portal.example.test/?dialog=admin"], queued.Select(one => one.Url));
        Assert.Equal(["notice:notes:change:1", "notice::change:1"], queued.Select(one => one.Tag));
        Assert.Equal((200, 1L), (queued[0].Title.Length, queued[0].Notice));
        await Assert.ThrowsAsync<ArgumentException>(() => notices.Send("notes", Notice("unknown"), ["u1"]));
    }

    [Fact]
    public void WhatIsOnScreenLastsOnlyWhileThePageSaysSo()
    {
        screens.Show("u1", "one", "notes", ["change:1"]);
        screens.Show("u1", "two", NoticeKinds.Portal, ["message:kim"]);

        Assert.True(screens.IsShown("u1", "notes", "change:1"));
        Assert.False(screens.IsShown("u1", "other", "change:1"));
        Assert.False(screens.IsShown("u2", "notes", "change:1"));

        // What is the portal's is seen at any address.
        Assert.True(screens.IsShown("u1", NoticeKinds.Portal, "message:kim"));

        screens.Show("u1", "one", "notes", []);
        Assert.False(screens.IsShown("u1", "notes", "change:1"));
        time.Advance(TimeSpan.FromMinutes(1));
        Assert.False(screens.IsShown("u1", NoticeKinds.Portal, "message:kim"));
    }

    [Fact]
    public async Task WhatWaitsForAdministratorsStandsUntilItIsOver()
    {
        Mock<INotices> sending = new();
        Mock<IRoleStore> roles = new();
        roles.Setup(one => one.All(default)).ReturnsAsync(new[] { ("admin", HeldRole.Admin), ("u1", new HeldRole("notes", "writer")) }.ToLookup(held => held.Item1, held => held.Item2));
        Mock<IPortalUpdater> updater = new();
        updater.SetupGet(one => one.CanUpdate).Returns(true);
        updater.SetupGet(one => one.Version).Returns("1.0.0");
        updater.Setup(one => one.Latest(default)).ReturnsAsync("2.0.0");
        Mock<ISpaces> spaces = new();
        spaces.SetupGet(one => one.All).Returns([new() { Id = "s", Name = "Disk", Path = "/disk" }]);
        spaces.SetupGet(one => one.Minimum).Returns(5);
        spaces.Setup(one => one.IsReachable(It.IsAny<Space>())).Returns(true);
        Mock<IDrives> drives = new();
        drives.Setup(one => one.Free("/disk")).Returns(1024);
        Mock<IPortalBackups> backups = new();
        store.Setup(one => one.Things(NoticeKinds.Portal, NoticeKinds.Storage, default)).ReturnsAsync(["space:s", "space:gone"]);
        AdminNotices admins = new(sending.Object, store.Object, roles.Object, updater.Object, spaces.Object, drives.Object, backups.Object);

        await admins.Check();

        sending.Verify(one => one.Send(NoticeKinds.Portal, It.Is<PortalNotice>(sent => sent.Thing == "update"), It.Is<IReadOnlyCollection<string>>(to => to.SequenceEqual(new[] { "admin" })), true, default));
        sending.Verify(one => one.Send(NoticeKinds.Portal, It.Is<PortalNotice>(sent => sent.Thing == "space:s" && sent.Kind == NoticeKinds.Storage), It.IsAny<IReadOnlyCollection<string>>(), true, default));
        sending.VerifyNoOtherCalls();
        store.Verify(one => one.Withdraw(NoticeKinds.Portal, "backup", null, null, null, default));
        store.Verify(one => one.Withdraw(NoticeKinds.Portal, "space:gone", null, null, null, default));

        updater.SetupGet(one => one.Version).Returns("2.0.0");
        drives.Setup(one => one.Free("/disk")).Returns(long.MaxValue);
        await admins.Check();

        store.Verify(one => one.Withdraw(NoticeKinds.Portal, "update", null, null, null, default));
        store.Verify(one => one.Withdraw(NoticeKinds.Portal, "space:s", null, null, null, default));
    }

    private PortalNotice Notice(string kind)
        => new() { Kind = kind, Thing = "change:1", Title = "Title", Path = "changes/1" };
}
