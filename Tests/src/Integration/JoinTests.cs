namespace Markwardt.Portal.Tests.Integration;

/// <summary>
/// Anyone registering: what it gives, what it does not tell and how much of it there can be.
/// </summary>
public sealed class JoinTests
{
    [Fact]
    public async Task WithoutMailAnAdministratorConfirmsAnAccountByHand()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        using Browser kim = portal.Browser();
        SignInRequest signIn = new() { Email = "kim@example.test", Password = portal.Password };

        Assert.Contains("at least 12", (await kim.Post($"{portal.Url}/_portal/signup", Request(portal, "kim") with { Password = "short" })).Message);
        Assert.Contains("name", (await kim.Post($"{portal.Url}/_portal/signup", Request(portal, "kim") with { Name = " " })).Message);
        Assert.Contains("administrator has to confirm", (await kim.Do($"{portal.Url}/_portal/signup", Request(portal, "kim"))).Message);
        Assert.False((await kim.Read<MeView>($"{portal.Url}/_portal/viewer")).SignedIn);
        Assert.Equal(1, (await admin.Read<MeView>($"{portal.Url}/_portal/viewer")).Waiting);

        // Signing in says no more of an account that waits than of one that is not there.
        (HttpStatusCode waiting, string said) = await kim.Call($"{portal.Url}/_portal/session", signIn);
        (HttpStatusCode unknown, string same) = await kim.Call($"{portal.Url}/_portal/session", signIn with { Email = "nobody@example.test" });
        Assert.Equal((HttpStatusCode.Unauthorized, said), (waiting, same));
        Assert.Equal(waiting, unknown);

        UserRow row = await Row(portal, admin, "kim@example.test");
        Assert.Equal(("Unconfirmed", "kim"), (row.State, row.Name));
        Assert.Contains("confirmed account", (await admin.Post($"{portal.Url}/_portal/admin/users/{row.Id}/verify", new VerifyRequest { Verified = true, Name = "kim" })).Message);
        await admin.Do($"{portal.Url}/_portal/admin/users/{row.Id}/confirm");
        using Browser signedIn = await portal.SignedIn("kim@example.test");
        Assert.Empty((await signedIn.Read<MeView>($"{portal.Url}/_portal/viewer")).Roles);
        Assert.Equal(HttpStatusCode.Forbidden, (await signedIn.Call($"{portal.Url}/_portal/admin/users")).Status);
    }

    [Fact]
    public async Task TheMailedCodeConfirmsInTheBrowserThatAskedAndRegisteringTellsNoAddresses()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        await portal.SetUpMail();
        await portal.Account("taken@example.test", "Taken");
        using Browser kim = portal.Browser();
        using Browser other = portal.Browser();
        using Browser third = portal.Browser();
        string register = $"{portal.Url}/_portal/signup";
        string enter = $"{portal.Url}/_portal/signup/code";

        Reply made = await kim.Do(register, Request(portal, "kim"));
        Assert.Contains("Enter the code", made.Message);
        Assert.True(made.NeedsCode);
        Assert.False((await kim.Read<MeView>($"{portal.Url}/_portal/viewer")).SignedIn);

        // An address that has an account is answered the same, cookie included, gets nothing, and holds the name as a new one would.
        Assert.Equal(made, await other.Do(register, new SignUpRequest { Name = "Lee", Email = "taken@example.test", Password = "another password 1" }));
        Assert.Equal(Cookies(portal, kim), Cookies(portal, other));
        Assert.Contains("taken", (await third.Post(register, new SignUpRequest { Name = "lee", Email = "max@example.test", Password = portal.Password })).Message);
        using Browser still = await portal.SignedIn("taken@example.test");

        string code = await portal.Smtp.Code("kim@example.test");
        Assert.DoesNotContain(portal.Smtp.Messages, message => message.Contains("To: taken@example.test", StringComparison.Ordinal));
        Assert.DoesNotContain(portal.Smtp.Messages, message => message.Contains("/_portal/", StringComparison.Ordinal) || message.Contains("token=", StringComparison.Ordinal));

        // It works only in the browser that asked: another with a code of its own says wrong, and one with none says so.
        Assert.Contains("wrong", (await other.Post(enter, new CodeRequest { Code = code })).Message);
        Assert.Contains("no longer works", (await third.Post(enter, new CodeRequest { Code = code })).Message);
        Assert.Contains("wrong", (await kim.Post(enter, new CodeRequest { Code = Wrong(code) })).Message);
        Assert.Null((await kim.Do(enter, new CodeRequest { Code = $" {code} " })).Url);
        MeView me = await kim.Read<MeView>($"{portal.Url}/_portal/viewer");
        Assert.Equal((true, "kim@example.test", "kim"), (me.SignedIn, me.Email, me.Name));
        Assert.Contains("no longer works", (await kim.Post(enter, new CodeRequest { Code = code })).Message);

        // Registering with the address of a confirmed account changes nothing of it.
        await other.Do(register, new SignUpRequest { Name = "Impostor", Email = "kim@example.test", Password = "another password 1" });
        using Browser again = await portal.SignedIn("kim@example.test");
        Assert.Equal("kim", (await again.Read<MeView>($"{portal.Url}/_portal/viewer")).Name);
    }

    [Fact]
    public async Task AnUnconfirmedAccountIsReplacedByRegisteringAgainAndForgottenAfterTwoDays()
    {
        FakeTime time = new();
        await using TestPortal portal = await TestPortal.Start(time);
        using Browser admin = await portal.Admin();
        await portal.SetUpMail();
        using Browser stranger = portal.Browser();
        using Browser owner = portal.Browser();

        await stranger.Do($"{portal.Url}/_portal/signup", Request(portal, "kim") with { Password = "the first password" });
        string first = await portal.Smtp.Code("kim@example.test");
        UserRow before = await Row(portal, admin, "kim@example.test");
        await admin.Do($"{portal.Url}/_portal/admin/users/{before.Id}/roles", new RolesRequest { Roles = [new HeldRoleView { Module = string.Empty, Id = "admin" }] });

        await owner.Do($"{portal.Url}/_portal/signup", Request(portal, "kim"));

        // The later one is another account, with none of what the first was given, and the first code confirms neither.
        UserRow after = await Row(portal, admin, "kim@example.test");
        Assert.NotEqual(before.Id, after.Id);
        Assert.Equal(string.Empty, after.Roles);
        Assert.Contains("wrong", (await stranger.Post($"{portal.Url}/_portal/signup/code", new CodeRequest { Code = first })).Message);
        Assert.Contains("no longer exists", (await admin.Post($"{portal.Url}/_portal/admin/users/{before.Id}/confirm")).Message);

        time.Advance(TimeSpan.FromDays(3));
        await portal.Services.GetRequiredService<IJoinService>().Cleanup();
        using Browser later = await portal.SignedIn("admin@example.test");
        Assert.Single((await later.Read<UsersView>($"{portal.Url}/_portal/admin/users")).Users);
    }

    [Fact]
    public async Task ACodeLastsTenMinutesAndAllowsFiveTries()
    {
        FakeTime time = new();
        await using TestPortal portal = await TestPortal.Start(time);
        await portal.SetUpMail();
        using Browser kim = portal.Browser();
        string enter = $"{portal.Url}/_portal/signup/code";

        await kim.Do($"{portal.Url}/_portal/signup", Request(portal, "kim"));
        string late = await portal.Smtp.Code("kim@example.test");
        time.Advance(TimeSpan.FromMinutes(10));
        Assert.Contains("no longer works", (await kim.Post(enter, new CodeRequest { Code = late })).Message);

        await kim.Do($"{portal.Url}/_portal/signup", Request(portal, "kim"));
        string tried = await portal.Smtp.Code("kim@example.test", 2);
        for (int attempt = 0; attempt < 5; attempt++)
        {
            Assert.Contains("wrong", (await kim.Post(enter, new CodeRequest { Code = Wrong(tried) })).Message);
        }

        Assert.Contains("no longer works", (await kim.Post(enter, new CodeRequest { Code = tried })).Message);

        // A new code is how one goes on.
        await kim.Do($"{portal.Url}/_portal/signup", Request(portal, "kim"));
        time.Advance(TimeSpan.FromMinutes(9));
        await kim.Do(enter, new CodeRequest { Code = await portal.Smtp.Code("kim@example.test", 3) });
    }

    [Fact]
    public async Task NewCodesAreLimitedAlikeWithOrWithoutAnAccount()
    {
        FakeTime time = new();
        await using TestPortal portal = await TestPortal.Start(time);
        await portal.SetUpMail();
        await portal.Account("sam@example.test");
        using Browser asker = portal.Browser();

        foreach (string email in (string[])["sam@example.test", "nobody@example.test"])
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                await asker.Do($"{portal.Url}/_portal/forgot", new EmailRequest { Email = email });
            }

            Assert.Contains("Too many codes", (await asker.Post($"{portal.Url}/_portal/forgot", new EmailRequest { Email = email })).Message);
        }

        time.Advance(TimeSpan.FromHours(1));
        await asker.Do($"{portal.Url}/_portal/forgot", new EmailRequest { Email = "sam@example.test" });
    }

    [Fact]
    public async Task WithConfirmationOffAnAccountSignsInAtOnce()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        await admin.Do($"{portal.Url}/_portal/admin/signup", new SignUpView { ConfirmsEmail = false, MailLimit = 50, AddressLimit = 5 });
        using Browser kim = portal.Browser();

        Assert.Null((await kim.Do($"{portal.Url}/_portal/signup", Request(portal, "kim"))).Url);
        Assert.True((await kim.Read<MeView>($"{portal.Url}/_portal/viewer")).SignedIn);
        using Browser other = portal.Browser();
        Assert.Contains("already an account", (await other.Post($"{portal.Url}/_portal/signup", Request(portal, "kim"))).Message);
        Assert.False((await Row(portal, admin, "kim@example.test")).IsVerified);

        // Turning confirmation on again leaves those made meanwhile as they are.
        await admin.Do($"{portal.Url}/_portal/admin/signup", new SignUpView { ConfirmsEmail = true, MailLimit = 50, AddressLimit = 5 });
        using Browser again = await portal.SignedIn("kim@example.test");
    }

    [Fact]
    public async Task SignUpsAreLimitedByAddressAndByMailInADay()
    {
        FakeTime time = new();
        await using TestPortal portal = await TestPortal.Start(time);
        using Browser admin = await portal.Admin();
        string settings = $"{portal.Url}/_portal/admin/signup";
        SignUpView standard = await admin.Read<SignUpView>(settings);
        Assert.Equal((true, 50, 5), (standard.ConfirmsEmail, standard.MailLimit, standard.AddressLimit));
        using Browser stranger = portal.Browser();

        await admin.Do(settings, standard with { AddressLimit = 2 });
        await stranger.Do($"{portal.Url}/_portal/signup", Request(portal, "a"));
        await stranger.Do($"{portal.Url}/_portal/signup", Request(portal, "b"));
        Assert.Contains("your network", (await stranger.Post($"{portal.Url}/_portal/signup", Request(portal, "c"))).Message);
        time.Advance(TimeSpan.FromHours(25));
        await stranger.Do($"{portal.Url}/_portal/signup", Request(portal, "c"));

        // The limit on mail counts only where mail would be sent.
        using Browser later = await portal.SignedIn("admin@example.test");
        await portal.SetUpMail();
        await later.Do(settings, standard with { MailLimit = 1, AddressLimit = 0 });
        await stranger.Do($"{portal.Url}/_portal/signup", Request(portal, "d"));
        Assert.Contains("Too many registrations", (await stranger.Post($"{portal.Url}/_portal/signup", Request(portal, "e"))).Message);
        await later.Do(settings, standard with { MailLimit = 0, AddressLimit = 0 });
        foreach (string name in (string[])["e", "f", "g", "h", "i", "j"])
        {
            await stranger.Do($"{portal.Url}/_portal/signup", Request(portal, name));
        }
    }

    [Fact]
    public async Task AModulesInviteHoldsAUseOnlyOnceTheAccountIsConfirmed()
    {
        FakeTime time = new();
        await using TestPortal portal = await TestPortal.Start(time, modules: new ModuleCatalog([Published.Open()]));
        using Browser admin = await portal.Admin();
        IInviteService invites = portal.Services.GetRequiredService<IInviteService>();
        Invite invite = await invites.Create("open", new PortalInviteOptions { Uses = 1, Expires = time.GetUtcNow().AddDays(1) });
        using Browser kim = portal.Browser();
        using Browser lee = portal.Browser();

        await kim.Do($"{portal.Url}/_portal/signup", Request(portal, "kim") with { Invite = invite.Code });
        await lee.Do($"{portal.Url}/_portal/signup", Request(portal, "lee") with { Invite = invite.Code });
        Assert.Empty(await invites.Joined());

        // Signed up in time, it may be confirmed after the link expired; whoever is confirmed first gets the last use.
        time.Advance(TimeSpan.FromHours(30));
        using Browser later = await portal.SignedIn("admin@example.test");
        await later.Do($"{portal.Url}/_portal/admin/users/{(await Row(portal, later, "kim@example.test")).Id}/confirm");
        await later.Do($"{portal.Url}/_portal/admin/users/{(await Row(portal, later, "lee@example.test")).Id}/confirm");
        Assert.Equal((await Row(portal, later, "kim@example.test")).Id, Assert.Single((await invites.Joined())[invite.Id]));
        Assert.Contains("no longer works", (await lee.Post($"{portal.Url}/_portal/signup", Request(portal, "max") with { Invite = invite.Code })).Message);
    }

    private static SignUpRequest Request(TestPortal portal, string name)
        => new() { Name = name, Email = $"{name}@example.test", Password = portal.Password };

    private static async Task<UserRow> Row(TestPortal portal, Browser admin, string email)
        => (await admin.Read<UsersView>($"{portal.Url}/_portal/admin/users")).Users.Single(user => user.Email == email);

    // What a browser holds, by name: which of two got which value does not matter.
    private static string Cookies(TestPortal portal, Browser browser)
        => string.Join(' ', browser.Handler.CookieContainer.GetCookies(new Uri(portal.Url)).Select(cookie => cookie.Name).Order());

    private static string Wrong(string code)
        => code == "000000" ? "000001" : "000000";
}
