namespace Markwardt.Portal.Tests.Integration;

/// <summary>Notices through a real portal: the list, preferences, what replaces and what takes back what.</summary>
public sealed class NoticeTests
{
    [Fact]
    public async Task AnAdministratorIsToldOfAWaitingAccountUntilItIsApproved()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        using Browser stranger = portal.Browser();

        await stranger.Do($"{portal.Url}/_portal/signup", new SignUpRequest { Name = "Kim", Email = "kim@example.test", Password = portal.Password });

        NoticeRow told = Assert.Single(await List(portal, admin));
        Assert.Equal(("Account Waiting For Approval", "Kim (kim@example.test)", false), (told.Title, told.Text, told.IsRead));
        Assert.StartsWith("?dialog=admin&at=users%2F", told.Url);
        Assert.Contains("\"notices\":1", (await admin.Call($"{portal.Url}/_portal/me")).Body);

        string kim = told.Url[(told.Url.IndexOf("%2F", StringComparison.Ordinal) + 3)..];
        await admin.Do($"{portal.Url}/_portal/admin/users/{kim}/confirm");
        Assert.Empty(await List(portal, admin));
    }

    [Fact]
    public async Task ReportedMessagesAreToldMarkedReadAndTakenBackOnceSettled()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        (string sam, Browser samBrowser) = await portal.Person("Sam");
        (string lee, Browser leeBrowser) = await portal.Person("Lee");
        using Browser first = samBrowser, second = leeBrowser;
        await portal.Write(samBrowser, lee, "one");
        await portal.Write(samBrowser, lee, "two");
        foreach (MessageRow message in (await portal.Conversation(leeBrowser, sam)).Messages)
        {
            await leeBrowser.Do($"{portal.Url}/_portal/messages/{message.Id}/report");
        }

        IReadOnlyList<NoticeRow> told = await List(portal, admin);
        Assert.Equal(2, told.Count);
        await admin.Do($"{portal.Url}/_portal/notices/{told[0].Id}/read");

        // Someone else's notice is not theirs to mark.
        await samBrowser.Do($"{portal.Url}/_portal/notices/{told[1].Id}/read");
        Assert.Equal([true, false], (await List(portal, admin)).Select(row => row.IsRead));
        await admin.Do($"{portal.Url}/_portal/notices/read");
        Assert.All(await List(portal, admin), row => Assert.True(row.IsRead));

        IReadOnlyList<ReportRow> reports = await admin.Read<IReadOnlyList<ReportRow>>($"{portal.Url}/_portal/admin/reports");
        await admin.Do($"{portal.Url}/_portal/admin/reports/{reports[0].Id}/settle");
        Assert.Single(await List(portal, admin));

        // Deleting the role takes back what it let them be told.
        string other = await portal.Account("other@example.test", "Other", HeldRole.Admin);
        using Browser another = await portal.SignedIn("other@example.test");
        await portal.Write(samBrowser, lee, "three");
        await leeBrowser.Do($"{portal.Url}/_portal/messages/{(await portal.Conversation(leeBrowser, sam)).Messages[^1].Id}/report");
        Assert.Single(await List(portal, another));
        await portal.Services.GetRequiredService<IAccountService>().SetRoles(other, []);
        Assert.Equal(0, await portal.Services.GetRequiredService<IDatabase>().Scalar<long>("SELECT COUNT(*) FROM notices WHERE user_id = $id", [("$id", other)]));
    }

    [Fact]
    public async Task PreferencesAreOnesOwnAndAKindTurnedOffAddsNothing()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        (_, Browser kim) = await portal.Person("Kim");
        using Browser person = kim;
        string preferences = $"{portal.Url}/_portal/notices/preferences";

        Assert.Empty((await kim.Read<NoticePreferencesView>(preferences)).Kinds);
        Assert.Contains("no such kind", (await kim.Post(preferences, new NoticeChoiceRequest { Module = string.Empty, Id = "accounts", IsOn = true })).Message);
        IReadOnlyList<NoticeKindRow> kinds = (await admin.Read<NoticePreferencesView>(preferences)).Kinds;
        Assert.Equal(["updates"], kinds.Where(kind => !kind.IsOn).Select(kind => kind.Id));

        await admin.Do(preferences, new NoticeChoiceRequest { Module = string.Empty, Id = "accounts", IsOn = false });
        await admin.Do(preferences, new NoticeChoiceRequest { Module = string.Empty, Id = "updates", IsOn = true });
        kinds = (await admin.Read<NoticePreferencesView>(preferences)).Kinds;
        Assert.Equal(["accounts"], kinds.Where(kind => !kind.IsOn).Select(kind => kind.Id));

        using Browser stranger = portal.Browser();
        await stranger.Do($"{portal.Url}/_portal/signup", new SignUpRequest { Name = "Lee", Email = "lee@example.test", Password = portal.Password });
        Assert.Empty(await List(portal, admin));
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.Call($"{portal.Url}/_portal/notices")).Status);
        using Browser local = portal.Local();
        Assert.Equal(HttpStatusCode.Forbidden, (await local.Call($"http://127.0.0.1:{portal.Config.LocalPort}/_portal/notices")).Status);
    }

    [Fact]
    public async Task AModulesNoticesReplaceEachOtherLeadToItsAddressAndAreSeenOnScreen()
    {
        await using TestPortal portal = await TestPortal.Start(modules: ModuleCatalog.BuiltIn());
        using Browser admin = await portal.Admin();
        string id = (await portal.Services.GetRequiredService<IUserStore>().FindByEmail("admin@example.test"))!.Id;
        IPortal module = portal.Services.GetRequiredKeyedService<IPortal>("dev");
        PortalNotice notice = new() { Kind = "needs", Thing = "change:1", Title = "Change", Text = "One", Path = "changes/1", Scope = "suite", Names = ["someone"] };

        await module.Notices.Send(notice, [id]);
        await module.Notices.Send(notice with { Text = "Two" }, [id]);
        await module.Notices.Send(notice with { Thing = "change:2", Path = "changes/2" }, [id]);

        // A newer one takes the place of the unread one of the same thing.
        IReadOnlyList<NoticeRow> told = await List(portal, admin);
        Assert.Equal([("One", $"{portal.AppUrl("dev")}/changes/2"), ("Two", $"{portal.AppUrl("dev")}/changes/1")], told.Select(row => (row.Text, row.Url)));

        // What a page of the module shows is read, and nothing new is added while it is on screen.
        await admin.Do($"{portal.AppUrl("dev")}/_portal/screen", new ScreenRequest { Tab = "tab", Things = ["change:1"] });
        await module.Notices.Send(notice with { Text = "Three" }, [id]);
        Assert.Equal([false, true], (await List(portal, admin)).Select(row => row.IsRead));
        Assert.Contains("not understood", (await admin.Post($"{portal.Url}/_portal/screen", new ScreenRequest { Tab = string.Empty })).Message);

        await Assert.ThrowsAsync<ArgumentException>(() => module.Notices.Withdraw());
        await module.Notices.Withdraw(scope: "suite");
        Assert.Empty(await List(portal, admin));

        // One that names a deleted account goes with it.
        string named = await portal.Account("named@example.test", "Named");
        await module.Notices.Send(notice with { Thing = "change:3", Names = [named] }, [id]);
        Assert.Single(await List(portal, admin));
        await admin.Do($"{portal.Url}/_portal/admin/users/{named}/delete", new DeleteAccountRequest());
        Assert.Empty(await List(portal, admin));
    }

    [Fact]
    public async Task AStandingNoticeIsToldOnceAndOnlyTheNewestAreKept()
    {
        await using TestPortal portal = await TestPortal.Start();
        string id = await portal.Account("kim@example.test", "Kim");
        INoticeStore store = portal.Services.GetRequiredService<INoticeStore>();
        StoredNotice notice = new() { UserId = id, Module = string.Empty, Kind = "storage", Thing = "space:s", Title = "Storage Warning", Text = "Full.", Path = "?dialog=admin" };

        long first = (await store.Add(notice, true))!.Value;
        await store.Read(id, first);
        Assert.Null(await store.Add(notice, true));
        Assert.NotNull(await store.Add(notice with { Text = "Gone." }, true));

        for (int number = 0; number < store.Most + 5; number++)
        {
            await store.Add(notice with { Thing = $"thing:{number}" });
        }

        Assert.Equal(store.Most, (await store.List(id)).Count);
    }

    private static async Task<IReadOnlyList<NoticeRow>> List(TestPortal portal, Browser browser)
        => (await browser.Read<NoticesView>($"{portal.Url}/_portal/notices")).Notices;
}
