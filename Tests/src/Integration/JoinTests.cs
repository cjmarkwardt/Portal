namespace Markwardt.Portal.Tests.Integration;

public sealed class JoinTests
{
    [Fact]
    public async Task SignUpIsOffUntilMailIsSetUpAndItIsTurnedOn()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        using Browser stranger = portal.Browser();
        SignUpRequest request = new() { Name = "Kim", Email = "kim@example.test" };

        Assert.False((await stranger.Read<MeView>($"{portal.Url}/api/me")).SignUpOpen);
        Assert.Contains("Sign-up is off", (await stranger.Post($"{portal.Url}/api/signup", request)).Message);
        Assert.Contains("Set up mail first", (await admin.Post($"{portal.Url}/api/admin/signup", new SignUpView { IsOpen = true })).Message);

        await portal.SetUpMail();
        await admin.Do($"{portal.Url}/api/admin/signup", new SignUpView { IsOpen = true });
        Assert.True((await stranger.Read<MeView>($"{portal.Url}/api/me")).SignUpOpen);
        Assert.Contains("Check your mail", (await stranger.Do($"{portal.Url}/api/signup", request)).Message);

        // Nothing is signed in before the address is confirmed.
        Assert.Equal("Unconfirmed", (await Row(portal, admin, "kim@example.test")).State);
        string link = Link(await portal.Smtp.Receive("kim@example.test", "/password?token="), "/password");
        Reply confirmed = await stranger.Do($"{portal.Url}/api/password", new NewPasswordRequest { Token = link.Split("token=")[1], Password = portal.Password, Again = portal.Password });
        Assert.Equal("/", confirmed.Url);
        MeView me = await stranger.Read<MeView>($"{portal.Url}/api/me");
        Assert.Equal(("kim@example.test", "Kim", false), (me.Email, me.Name, me.IsVerified));
        Assert.Empty(me.Roles);

        // The answer is the same for an address that has an account, which hears of it by mail.
        using Browser other = portal.Browser();
        Assert.Contains("Check your mail", (await other.Do($"{portal.Url}/api/signup", request)).Message);
        await portal.Smtp.Receive("kim@example.test", "You already have an account");
        Assert.Single((await admin.Read<UsersView>($"{portal.Url}/api/admin/users")).Users, user => user.Email == "kim@example.test");
    }

    [Fact]
    public async Task ASignUpCanWaitForApprovalAndAnUnconfirmedOneIsForgotten()
    {
        FakeTime time = new();
        await using TestPortal portal = await TestPortal.Start(time);
        using Browser admin = await portal.Admin();
        await portal.SetUpMail();
        await admin.Do($"{portal.Url}/api/admin/signup", new SignUpView { IsOpen = true, NeedsApproval = true });
        using Browser stranger = portal.Browser();

        await stranger.Do($"{portal.Url}/api/signup", new SignUpRequest { Name = "Kim", Email = "kim@example.test" });
        string token = Link(await portal.Smtp.Receive("kim@example.test", "/password?token="), "/password").Split("token=")[1];
        Reply saved = await stranger.Do($"{portal.Url}/api/password", new NewPasswordRequest { Token = token, Password = portal.Password, Again = portal.Password });
        Assert.Contains("waiting for approval", saved.Message);
        Assert.Contains("waiting for approval", (await stranger.Post($"{portal.Url}/api/session", new SignInRequest { Email = "kim@example.test", Password = portal.Password })).Message);
        Assert.Equal(1, (await admin.Read<MeView>($"{portal.Url}/api/me")).Waiting);

        UserRow row = await Row(portal, admin, "kim@example.test");
        Assert.Equal("Waiting", row.State);
        await admin.Do($"{portal.Url}/api/admin/users/{row.Id}/approve");
        await portal.Smtp.Receive("kim@example.test", "Your account was approved");
        using Browser kim = await portal.SignedIn("kim@example.test");

        await stranger.Do($"{portal.Url}/api/signup", new SignUpRequest { Name = "Lee", Email = "lee@example.test" });
        Assert.Equal("Unconfirmed", (await Row(portal, admin, "lee@example.test")).State);
        time.Advance(TimeSpan.FromDays(3));
        await portal.Services.GetRequiredService<IJoinService>().Cleanup();
        Assert.Equal(["admin@example.test", "kim@example.test"], (await admin.Read<UsersView>($"{portal.Url}/api/admin/users")).Users.Select(user => user.Email).Order());
    }

    [Fact]
    public async Task AnInviteLinkMakesAccountsWhileItLasts()
    {
        FakeTime time = new();
        await using TestPortal portal = await TestPortal.Start(time);
        using Browser admin = await portal.Admin();
        string invites = $"{portal.Url}/api/admin/invites";

        string twice = Code((await admin.Do(invites, new NewInviteRequest { Uses = 2, Days = 7 })).Link!);
        using Browser first = portal.Browser();
        InviteCheck check = await first.Read<InviteCheck>($"{portal.Url}/api/invite?code={twice}");
        Assert.Equal((null, true, false, true), (check.Module, check.AllowsSignUp, check.NeedsApproval, check.AsksPassword));

        // Without mail the account is made at once, with a password.
        Assert.Contains("at least 12", (await first.Post($"{portal.Url}/api/invite/signup", new SignUpRequest { Code = twice, Name = "Kim", Email = "kim@example.test", Password = "short" })).Message);
        Assert.Equal("/", (await first.Do($"{portal.Url}/api/invite/signup", new SignUpRequest { Code = twice, Name = "Kim", Email = "kim@example.test", Password = portal.Password })).Url);
        Assert.Equal("kim@example.test", (await first.Read<MeView>($"{portal.Url}/api/me")).Email);
        using Browser second = portal.Browser();
        Assert.Contains("already an account", (await second.Post($"{portal.Url}/api/invite/signup", new SignUpRequest { Code = twice, Name = "K", Email = "kim@example.test", Password = portal.Password })).Message);

        // Someone who already has an account does not use up an administrator's invite.
        await admin.Do($"{portal.Url}/api/invite/accept", new TokenRequest { Token = twice });
        await second.Do($"{portal.Url}/api/invite/signup", new SignUpRequest { Code = twice, Name = "Lee", Email = "lee@example.test", Password = portal.Password });
        using Browser third = portal.Browser();
        Assert.Contains("no longer works", (await third.Post($"{portal.Url}/api/invite/signup", new SignUpRequest { Code = twice, Name = "Max", Email = "max@example.test", Password = portal.Password })).Message);
        InviteRow used = (await admin.Read<List<InviteRow>>(invites)).Single();
        Assert.Equal((0, "Kim, Lee"), (used.UsesLeft, string.Join(", ", used.Joined.Order())));

        string dated = Code((await admin.Do(invites, new NewInviteRequest { Days = 1, NeedsApproval = true })).Link!);
        Reply waiting = await third.Do($"{portal.Url}/api/invite/signup", new SignUpRequest { Code = dated, Name = "Max", Email = "max@example.test", Password = portal.Password });
        Assert.Contains("waiting for approval", waiting.Message);
        Assert.False((await third.Read<MeView>($"{portal.Url}/api/me")).SignedIn);
        Assert.Equal("Waiting", (await Row(portal, admin, "max@example.test")).State);
        time.Advance(TimeSpan.FromDays(2));
        Assert.Equal(HttpStatusCode.BadRequest, (await third.Call($"{portal.Url}/api/invite?code={dated}")).Status);

        string revoked = Code((await admin.Do(invites, new NewInviteRequest())).Link!);
        InviteRow open = (await admin.Read<List<InviteRow>>(invites)).Single(invite => invite.Url.EndsWith(revoked, StringComparison.Ordinal));
        await admin.Do($"{invites}/{open.Id}/revoke");
        Assert.Equal(HttpStatusCode.BadRequest, (await third.Call($"{portal.Url}/api/invite?code={revoked}")).Status);
        Assert.Contains("1 to 3650", (await admin.Post(invites, new NewInviteRequest { Days = 0 })).Message);
        Assert.Contains("at least one", (await admin.Post(invites, new NewInviteRequest { Uses = 0 })).Message);
    }

    [Fact]
    public async Task WithMailAnInvitedAccountConfirmsItsAddressFirst()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        await portal.SetUpMail();
        string code = Code((await admin.Do($"{portal.Url}/api/admin/invites", new NewInviteRequest { Uses = 1 })).Link!);
        using Browser kim = portal.Browser();

        Assert.False((await kim.Read<InviteCheck>($"{portal.Url}/api/invite?code={code}")).AsksPassword);
        Assert.Contains("Check your mail", (await kim.Do($"{portal.Url}/api/invite/signup", new SignUpRequest { Code = code, Name = "Kim", Email = "kim@example.test" })).Message);
        Assert.False((await kim.Read<MeView>($"{portal.Url}/api/me")).SignedIn);
        string token = Link(await portal.Smtp.Receive("kim@example.test", "/password?token="), "/password").Split("token=")[1];
        Assert.Equal("/", (await kim.Do($"{portal.Url}/api/password", new NewPasswordRequest { Token = token, Password = portal.Password, Again = portal.Password })).Url);
        Assert.True((await kim.Read<MeView>($"{portal.Url}/api/me")).SignedIn);
    }

    [Fact]
    public async Task UsersLookAfterTheirOwnAccount()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        string link = await portal.Services.GetRequiredService<IAccountService>().Invite("sam@example.test", []);
        await portal.Services.GetRequiredService<IAccountService>().UseLink(link.Split("token=")[1], portal.Password);
        using Browser sam = await portal.SignedIn("sam@example.test");
        UserRow row = await Row(portal, admin, "sam@example.test");
        string page = $"{portal.Url}/api/admin/users/{row.Id}";
        await admin.Do($"{page}/name", new NameRequest { Name = "Sam" });
        await admin.Do($"{page}/verify");

        // A verification is of a name, so it goes when its owner changes that.
        await sam.Do($"{portal.Url}/api/account/name", new NameRequest { Name = "Sam" });
        Assert.True((await sam.Read<MeView>($"{portal.Url}/api/me")).IsVerified);
        await sam.Do($"{portal.Url}/api/account/name", new NameRequest { Name = "Samantha" });
        MeView renamed = await sam.Read<MeView>($"{portal.Url}/api/me");
        Assert.Equal(("Samantha", false), (renamed.Name, renamed.IsVerified));

        ChangeEmailRequest move = new() { Email = "new@example.test", Password = portal.Password };
        Assert.Contains("Mail is not set up", (await sam.Post($"{portal.Url}/api/account/email", move)).Message);
        await portal.SetUpMail();
        Assert.Contains("wrong", (await sam.Post($"{portal.Url}/api/account/email", move with { Password = "a wrong password" })).Message, StringComparison.OrdinalIgnoreCase);
        await sam.Do($"{portal.Url}/api/account/email", move);
        await portal.Smtp.Receive("sam@example.test", "Your address is being changed");
        string token = Link(await portal.Smtp.Receive("new@example.test", "/email?token="), "/email").Split("token=")[1];

        // The link is of no use to another account, and the address stays until it is followed.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Call($"{portal.Url}/api/email?token={token}")).Status);
        Assert.Equal("sam@example.test", (await sam.Read<MeView>($"{portal.Url}/api/me")).Email);
        Assert.Equal("new@example.test", (await sam.Read<EmailChangeView>($"{portal.Url}/api/email?token={token}")).Email);
        await sam.Do($"{portal.Url}/api/email", new TokenRequest { Token = token });
        Assert.Equal("new@example.test", (await sam.Read<MeView>($"{portal.Url}/api/me")).Email);

        Assert.Contains("wrong", (await sam.Post($"{portal.Url}/api/account/delete", new PasswordRequest { Password = "a wrong password" })).Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("/login", (await sam.Do($"{portal.Url}/api/account/delete", new PasswordRequest { Password = portal.Password })).Url);
        Assert.False((await sam.Read<MeView>($"{portal.Url}/api/me")).SignedIn);
        Assert.Single((await admin.Read<UsersView>($"{portal.Url}/api/admin/users")).Users);
    }

    private static async Task<UserRow> Row(TestPortal portal, Browser admin, string email)
        => (await admin.Read<UsersView>($"{portal.Url}/api/admin/users")).Users.Single(user => user.Email == email);

    private static string Code(string link)
        => link.Split("code=")[1];

    private static string Link(string message, string path)
        => Regex.Match(message, $"http://\\S+{path}\\?token=[0-9a-zA-Z_-]+").Value;
}
