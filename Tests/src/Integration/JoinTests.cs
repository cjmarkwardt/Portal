namespace Markwardt.Portal.Tests.Integration;

/// <summary>
/// Anyone signing up: what it gives, what it does not tell and how much of it there can be.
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

        Assert.Contains("at least 12", (await kim.Post($"{portal.Url}/api/signup", Request(portal, "kim") with { Password = "short" })).Message);
        Assert.Contains("name", (await kim.Post($"{portal.Url}/api/signup", Request(portal, "kim") with { Name = " " })).Message);
        Assert.Contains("administrator has to confirm", (await kim.Do($"{portal.Url}/api/signup", Request(portal, "kim"))).Message);
        Assert.False((await kim.Read<MeView>($"{portal.Url}/api/me")).SignedIn);
        Assert.Equal(1, (await admin.Read<MeView>($"{portal.Url}/api/me")).Waiting);

        // Signing in says no more of an account that waits than of one that is not there.
        (HttpStatusCode waiting, string said) = await kim.Call($"{portal.Url}/api/session", signIn);
        (HttpStatusCode unknown, string same) = await kim.Call($"{portal.Url}/api/session", signIn with { Email = "nobody@example.test" });
        Assert.Equal((HttpStatusCode.Unauthorized, said), (waiting, same));
        Assert.Equal(waiting, unknown);

        UserRow row = await Row(portal, admin, "kim@example.test");
        Assert.Equal(("Unconfirmed", "kim"), (row.State, row.Name));
        Assert.Contains("confirmed account", (await admin.Post($"{portal.Url}/api/admin/users/{row.Id}/verify", new VerifyRequest { Verified = true, Name = "kim" })).Message);
        await admin.Do($"{portal.Url}/api/admin/users/{row.Id}/confirm");
        using Browser signedIn = await portal.SignedIn("kim@example.test");
        Assert.Empty((await signedIn.Read<MeView>($"{portal.Url}/api/me")).Roles);
        Assert.Equal(HttpStatusCode.Forbidden, (await signedIn.Call($"{portal.Url}/api/admin/users")).Status);
    }

    [Fact]
    public async Task TheMailedLinkConfirmsWithTheChosenPasswordAndSignUpTellsNoAddresses()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        await portal.SetUpMail();
        await portal.Account("taken@example.test", "Taken");
        using Browser kim = portal.Browser();
        using Browser other = portal.Browser();

        Reply made = await kim.Do($"{portal.Url}/api/signup", Request(portal, "kim"));
        Assert.Contains("Check your mail", made.Message);
        Assert.False((await kim.Read<MeView>($"{portal.Url}/api/me")).SignedIn);

        // An address that has an account is answered the same, gets nothing, and holds the name as a new one would.
        Reply answered = await other.Do($"{portal.Url}/api/signup", new SignUpRequest { Name = "Lee", Email = "taken@example.test", Password = "another password 1" });
        Assert.Equal((made.Message, made.Url), (answered.Message, answered.Url));
        Assert.Contains("taken", (await other.Post($"{portal.Url}/api/signup", new SignUpRequest { Name = "lee", Email = "max@example.test", Password = portal.Password })).Message);
        using Browser still = await portal.SignedIn("taken@example.test");

        string token = await Token(portal, "kim@example.test");
        Assert.DoesNotContain(portal.Smtp.Messages, message => message.Contains("To: taken@example.test", StringComparison.Ordinal));
        Assert.Equal("kim@example.test", (await other.Read<LinkView>($"{portal.Url}/api/confirm?token={token}")).Email);

        // The link alone is not enough, and it is not a way to choose a password.
        Assert.Contains("not the password", (await other.Post($"{portal.Url}/api/confirm", new ConfirmRequest { Token = token, Password = "a wrong password" })).Message);
        Assert.Equal(HttpStatusCode.BadRequest, (await other.Call($"{portal.Url}/api/password?token={token}")).Status);
        Assert.Contains("no longer works", (await other.Post($"{portal.Url}/api/password", new NewPasswordRequest { Token = token, Password = "a taken over one", Again = "a taken over one" })).Message);

        Assert.Equal("/", (await kim.Do($"{portal.Url}/api/confirm", new ConfirmRequest { Token = token, Password = portal.Password })).Url);
        MeView me = await kim.Read<MeView>($"{portal.Url}/api/me");
        Assert.Equal((true, "kim@example.test", "kim"), (me.SignedIn, me.Email, me.Name));
        Assert.Equal(HttpStatusCode.BadRequest, (await other.Call($"{portal.Url}/api/confirm?token={token}")).Status);

        // Signing up with the address of a confirmed account changes nothing of it.
        await other.Do($"{portal.Url}/api/signup", new SignUpRequest { Name = "Impostor", Email = "kim@example.test", Password = "another password 1" });
        using Browser again = await portal.SignedIn("kim@example.test");
        Assert.Equal("kim", (await again.Read<MeView>($"{portal.Url}/api/me")).Name);
    }

    [Fact]
    public async Task AnUnconfirmedAccountIsReplacedBySigningUpAgainAndForgottenAfterTwoDays()
    {
        FakeTime time = new();
        await using TestPortal portal = await TestPortal.Start(time);
        using Browser admin = await portal.Admin();
        await portal.SetUpMail();
        using Browser stranger = portal.Browser();

        await stranger.Do($"{portal.Url}/api/signup", Request(portal, "kim") with { Password = "the first password" });
        string first = await Token(portal, "kim@example.test");
        UserRow before = await Row(portal, admin, "kim@example.test");
        await admin.Do($"{portal.Url}/api/admin/users/{before.Id}/roles", new RolesRequest { Roles = [new HeldRoleView { Module = string.Empty, Id = "admin" }] });

        await stranger.Do($"{portal.Url}/api/signup", Request(portal, "kim"));

        // The later one is another account, with none of what the first was given.
        UserRow after = await Row(portal, admin, "kim@example.test");
        Assert.NotEqual(before.Id, after.Id);
        Assert.Equal(string.Empty, after.Roles);
        Assert.Equal(HttpStatusCode.BadRequest, (await stranger.Call($"{portal.Url}/api/confirm?token={first}")).Status);
        Assert.Contains("no longer exists", (await admin.Post($"{portal.Url}/api/admin/users/{before.Id}/confirm")).Message);

        time.Advance(TimeSpan.FromDays(3));
        await portal.Services.GetRequiredService<IJoinService>().Cleanup();
        using Browser later = await portal.SignedIn("admin@example.test");
        Assert.Single((await later.Read<UsersView>($"{portal.Url}/api/admin/users")).Users);
    }

    [Fact]
    public async Task WithConfirmationOffAnAccountSignsInAtOnce()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        await admin.Do($"{portal.Url}/api/admin/signup", new SignUpView { ConfirmsEmail = false, MailLimit = 50, AddressLimit = 5 });
        using Browser kim = portal.Browser();

        Assert.Equal("/", (await kim.Do($"{portal.Url}/api/signup", Request(portal, "kim"))).Url);
        Assert.True((await kim.Read<MeView>($"{portal.Url}/api/me")).SignedIn);
        using Browser other = portal.Browser();
        Assert.Contains("already an account", (await other.Post($"{portal.Url}/api/signup", Request(portal, "kim"))).Message);
        Assert.False((await Row(portal, admin, "kim@example.test")).IsVerified);

        // Turning confirmation on again leaves those made meanwhile as they are.
        await admin.Do($"{portal.Url}/api/admin/signup", new SignUpView { ConfirmsEmail = true, MailLimit = 50, AddressLimit = 5 });
        using Browser again = await portal.SignedIn("kim@example.test");
    }

    [Fact]
    public async Task SignUpsAreLimitedByAddressAndByMailInADay()
    {
        FakeTime time = new();
        await using TestPortal portal = await TestPortal.Start(time);
        using Browser admin = await portal.Admin();
        string settings = $"{portal.Url}/api/admin/signup";
        SignUpView standard = await admin.Read<SignUpView>(settings);
        Assert.Equal((true, 50, 5), (standard.ConfirmsEmail, standard.MailLimit, standard.AddressLimit));
        using Browser stranger = portal.Browser();

        await admin.Do(settings, standard with { AddressLimit = 2 });
        await stranger.Do($"{portal.Url}/api/signup", Request(portal, "a"));
        await stranger.Do($"{portal.Url}/api/signup", Request(portal, "b"));
        Assert.Contains("your network", (await stranger.Post($"{portal.Url}/api/signup", Request(portal, "c"))).Message);
        time.Advance(TimeSpan.FromHours(25));
        await stranger.Do($"{portal.Url}/api/signup", Request(portal, "c"));

        // The limit on mail counts only where mail would be sent.
        using Browser later = await portal.SignedIn("admin@example.test");
        await portal.SetUpMail();
        await later.Do(settings, standard with { MailLimit = 1, AddressLimit = 0 });
        await stranger.Do($"{portal.Url}/api/signup", Request(portal, "d"));
        Assert.Contains("Too many sign-ups", (await stranger.Post($"{portal.Url}/api/signup", Request(portal, "e"))).Message);
        await later.Do(settings, standard with { MailLimit = 0, AddressLimit = 0 });
        foreach (string name in (string[])["e", "f", "g", "h", "i", "j"])
        {
            await stranger.Do($"{portal.Url}/api/signup", Request(portal, name));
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

        await kim.Do($"{portal.Url}/api/signup", Request(portal, "kim") with { Code = invite.Code });
        await lee.Do($"{portal.Url}/api/signup", Request(portal, "lee") with { Code = invite.Code });
        Assert.Empty(await invites.Joined());

        // Signed up in time, it may be confirmed after the link expired; whoever is confirmed first gets the last use.
        time.Advance(TimeSpan.FromHours(30));
        using Browser later = await portal.SignedIn("admin@example.test");
        await later.Do($"{portal.Url}/api/admin/users/{(await Row(portal, later, "kim@example.test")).Id}/confirm");
        await later.Do($"{portal.Url}/api/admin/users/{(await Row(portal, later, "lee@example.test")).Id}/confirm");
        Assert.Equal((await Row(portal, later, "kim@example.test")).Id, Assert.Single((await invites.Joined())[invite.Id]));
        Assert.Contains("no longer works", (await lee.Post($"{portal.Url}/api/signup", Request(portal, "max") with { Code = invite.Code })).Message);
    }

    private static SignUpRequest Request(TestPortal portal, string name)
        => new() { Name = name, Email = $"{name}@example.test", Password = portal.Password };

    private static async Task<UserRow> Row(TestPortal portal, Browser admin, string email)
        => (await admin.Read<UsersView>($"{portal.Url}/api/admin/users")).Users.Single(user => user.Email == email);

    private static async Task<string> Token(TestPortal portal, string email)
        => Regex.Match(await portal.Smtp.Receive(email, "/confirm?token="), "/confirm\\?token=([A-Za-z0-9_-]+)").Groups[1].Value;
}
