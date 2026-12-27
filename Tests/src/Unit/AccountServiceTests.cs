namespace Markwardt.Portal.Tests.Unit;

public sealed class AccountServiceTests
{
    private readonly Mock<IUserStore> users = new();
    private readonly Mock<IRoleStore> roles = new();
    private readonly Mock<ISessionStore> sessions = new();
    private readonly Mock<ITokenStore> tokens = new();
    private readonly Mock<IEmailChangeStore> emails = new();
    private readonly Mock<IInviteStore> invites = new();
    private readonly Mock<IAccountGate> gate = new();
    private readonly Mock<IPasswords> passwords = new();
    private readonly Mock<ILoginThrottle> throttle = new();
    private readonly Mock<IMailService> mail = new();
    private readonly Mock<IConnectionRegistry> connections = new();
    private readonly Mock<ISettingsStore> settings = new();
    private readonly AccountService accounts;

    public AccountServiceTests()
    {
        throttle.Setup(t => t.IsAllowed(It.IsAny<string>(), It.IsAny<string>())).Returns(true);
        users.Setup(u => u.Roles(It.IsAny<string>(), default)).ReturnsAsync([]);
        roles.Setup(r => r.List(default)).ReturnsAsync([new Role { Id = 1, Name = "Admin" }, new Role { Id = 2, Name = "Editors" }]);
        roles.Setup(r => r.Members(2, default)).ReturnsAsync(["u1"]);
        gate.Setup(g => g.Enter(It.IsAny<CancellationToken>())).ReturnsAsync(Mock.Of<IDisposable>());
        accounts = new(users.Object, roles.Object, sessions.Object, tokens.Object, emails.Object, invites.Object, gate.Object, passwords.Object, throttle.Object, mail.Object, connections.Object, settings.Object, Make.Config());
    }

    [Fact]
    public async Task SigningInNeedsTheRightPasswordAndAnActiveAccount()
    {
        User user = Make.User();
        users.Setup(u => u.FindByEmail(user.Email, default)).ReturnsAsync(user);
        passwords.Setup(p => p.Verify("hash", "right")).Returns(true);
        sessions.Setup(s => s.Create(user.Id, default)).ReturnsAsync("cookie");

        Assert.Equal("cookie", await accounts.SignIn(user.Email, "right", "1.1.1.1"));
        await Assert.ThrowsAsync<PortalException>(() => accounts.SignIn(user.Email, "wrong", "1.1.1.1"));
        users.Setup(u => u.FindByEmail(user.Email, default)).ReturnsAsync(user with { IsDisabled = true });
        await Assert.ThrowsAsync<PortalException>(() => accounts.SignIn(user.Email, "right", "1.1.1.1"));
        throttle.Verify(t => t.Fail(user.Email, "1.1.1.1"), Times.Exactly(2));
    }

    [Fact]
    public async Task ThrottledSignInIsNotEvenTried()
    {
        throttle.Setup(t => t.IsAllowed(It.IsAny<string>(), It.IsAny<string>())).Returns(false);

        await Assert.ThrowsAsync<PortalException>(() => accounts.SignIn("a@b.com", "x", "1.1.1.1"));
        passwords.Verify(p => p.Verify(It.IsAny<string?>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task InvitingMailsALinkAndReturnsIt()
    {
        tokens.Setup(t => t.Create(It.IsAny<string>(), TimeSpan.FromDays(7), default)).ReturnsAsync("abc");

        string link = await accounts.Invite(" new@example.test ", [2]);

        Assert.Equal("https://portal.example.test/password?token=abc", link);
        users.Verify(u => u.Add(It.Is<User>(user => user.Email == "new@example.test" && user.PasswordHash == null), default));
        mail.Verify(m => m.Queue(It.Is<OutgoingMail>(message => message.To == "new@example.test" && message.Text!.Contains(link)), default));
        await Assert.ThrowsAsync<PortalException>(() => accounts.Invite("not an address", []));
    }

    [Fact]
    public async Task ResetByMailIsNotForAdministratorsOrStrangers()
    {
        User admin = Make.User("admin");
        User member = Make.User("member");
        users.Setup(u => u.FindByEmail(admin.Email, default)).ReturnsAsync(admin);
        users.Setup(u => u.FindByEmail(member.Email, default)).ReturnsAsync(member);
        users.Setup(u => u.Roles("admin", default)).ReturnsAsync([new Role { Id = 1, Name = "Admin" }]);
        tokens.Setup(t => t.Create(It.IsAny<string>(), TimeSpan.FromHours(1), default)).ReturnsAsync("abc");

        await accounts.RequestReset(admin.Email);
        await accounts.RequestReset("who@example.test");
        mail.Verify(m => m.Queue(It.IsAny<OutgoingMail>(), default), Times.Never);
        await accounts.RequestReset(member.Email);
        mail.Verify(m => m.Queue(It.Is<OutgoingMail>(message => message.To == member.Email), default), Times.Once);
    }

    [Fact]
    public async Task TheLastAdministratorStaysWhileLocalAdminIsOff()
    {
        settings.Setup(s => s.Get("local_admin", default)).ReturnsAsync("off");
        users.Setup(u => u.Find("u1", default)).ReturnsAsync(Make.User());
        users.Setup(u => u.Roles("u1", default)).ReturnsAsync([new Role { Id = 1, Name = "Admin" }]);
        users.Setup(u => u.CountOtherAdmins("u1", default)).ReturnsAsync(0);

        await Assert.ThrowsAsync<PortalException>(() => accounts.SetRoles("u1", [2]));
        await Assert.ThrowsAsync<PortalException>(() => accounts.SetDisabled("u1", true));
        await Assert.ThrowsAsync<PortalException>(() => accounts.Delete("u1"));

        users.Setup(u => u.CountOtherAdmins("u1", default)).ReturnsAsync(1);
        await accounts.Delete("u1");
        users.Verify(u => u.Delete("u1", default), Times.Once);
        connections.Verify(c => c.RevokeUser("u1", null));
    }

    [Fact]
    public async Task WithLocalAdminOnNoAccountHasToBeAnAdministrator()
    {
        users.Setup(u => u.Find("u1", default)).ReturnsAsync(Make.User());
        users.Setup(u => u.Roles("u1", default)).ReturnsAsync([new Role { Id = 1, Name = "Admin" }]);

        await accounts.Delete("u1");

        Assert.True(await accounts.IsLocalAdminEnabled());
        users.Verify(u => u.Delete("u1", default), Times.Once);
    }

    [Fact]
    public async Task LocalAdminTurnsOffOnlyWhenAnAdministratorCanSignIn()
    {
        await Assert.ThrowsAsync<PortalException>(() => accounts.SetLocalAdmin(false));
        settings.Verify(s => s.Set(It.IsAny<string>(), It.IsAny<string?>(), default), Times.Never);

        users.Setup(u => u.CountOtherAdmins(string.Empty, default)).ReturnsAsync(1);
        await accounts.SetLocalAdmin(false);
        settings.Verify(s => s.Set("local_admin", "off", default));
        await accounts.SetLocalAdmin(true);
        settings.Verify(s => s.Set("local_admin", null, default));
    }

    [Fact]
    public async Task TheAdminRoleCannotBeChanged()
    {
        await Assert.ThrowsAsync<PortalException>(() => accounts.RenameRole(1, "x"));
        await Assert.ThrowsAsync<PortalException>(() => accounts.DeleteRole(1));
        await Assert.ThrowsAsync<PortalException>(() => accounts.SetGrants(1, []));
    }

    [Fact]
    public async Task RolesNeedDistinctNames()
    {
        await Assert.ThrowsAsync<PortalException>(() => accounts.AddRole("editors"));
        await Assert.ThrowsAsync<PortalException>(() => accounts.AddRole("a,b"));
        await accounts.RenameRole(2, "editors");
        await accounts.AddRole(" Readers ");

        roles.Verify(r => r.Add("Readers", default));
        roles.Verify(r => r.Rename(2, "editors", default));
    }

    [Fact]
    public async Task ChangingRightsEndsOpenConnectionsOfMembers()
    {
        await accounts.SetGrants(2, []);
        await accounts.DeleteRole(2);

        connections.Verify(c => c.RevokeUser("u1", null), Times.Exactly(2));
    }

    [Fact]
    public async Task ChangingThePasswordKeepsOnlyThisSession()
    {
        users.Setup(u => u.Find("u1", default)).ReturnsAsync(Make.User());
        passwords.Setup(p => p.Verify("hash", "current")).Returns(true);
        passwords.Setup(p => p.Hash("new password 123")).Returns("new");

        await Assert.ThrowsAsync<PortalException>(() => accounts.ChangePassword("u1", "wrong", "new password 123", "s1"));
        await accounts.ChangePassword("u1", "current", "new password 123", "s1");

        users.Verify(u => u.Save(It.Is<User>(user => user.PasswordHash == "new"), default));
        sessions.Verify(s => s.DeleteAll("u1", "s1", default));
        connections.Verify(c => c.RevokeUser("u1", "s1"));
    }

    [Fact]
    public async Task OversizedInputIsNotRememberedOrHashed()
    {
        await Assert.ThrowsAsync<PortalException>(() => accounts.SignIn(new string('a', 1000), "x", "1.1.1.1"));
        await Assert.ThrowsAsync<PortalException>(() => accounts.SignIn("a@b.com", new string('x', 1000), "1.1.1.1"));

        throttle.VerifyNoOtherCalls();
        passwords.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task GuessingTheCurrentPasswordIsLimited()
    {
        throttle.Setup(t => t.IsAllowed("change:u1", "s1")).Returns(false);

        PortalException refused = await Assert.ThrowsAsync<PortalException>(() => accounts.ChangePassword("u1", "current", "new password 123", "s1"));

        Assert.Contains("Too many", refused.Message);
        users.Verify(u => u.Save(It.IsAny<User>(), default), Times.Never);
    }

    [Fact]
    public async Task ALinkSetsThePasswordOnce()
    {
        tokens.Setup(t => t.Find("abc", default)).ReturnsAsync("u1");
        users.Setup(u => u.Find("u1", default)).ReturnsAsync(Make.User(password: null));
        passwords.Setup(p => p.Hash("new password 123")).Returns("new");
        passwords.Setup(p => p.Problem("short")).Returns("Too short.");

        await Assert.ThrowsAsync<PortalException>(() => accounts.UseLink("abc", "short"));
        await Assert.ThrowsAsync<PortalException>(() => accounts.UseLink("other", "new password 123"));
        await accounts.UseLink("abc", "new password 123");

        tokens.Verify(t => t.Delete("u1", default), Times.Once);
        sessions.Verify(s => s.DeleteAll("u1", null, default));
    }

    [Theory]
    [InlineData("Sam", true, "Sam", true)]
    [InlineData("Samantha", true, "Samantha", false)]
    [InlineData("Samantha", false, "Samantha", true)]
    public async Task AVerificationIsOfTheNameItsOwnerHad(string name, bool own, string saved, bool verified)
    {
        users.Setup(u => u.Find("u1", default)).ReturnsAsync(Make.User() with { Name = "Sam", IsVerified = true });

        await accounts.SetName("u1", $" {name} ", own);

        users.Verify(u => u.Save(It.Is<User>(user => user.Name == saved && user.IsVerified == verified), default));
    }

    [Fact]
    public async Task OnlyAWaitingAccountIsApproved()
    {
        users.Setup(u => u.Find("u1", default)).ReturnsAsync(Make.User());
        await Assert.ThrowsAsync<PortalException>(() => accounts.Approve("u1"));

        users.Setup(u => u.Find("u1", default)).ReturnsAsync(Make.User() with { IsPending = true, IsDisabled = true });
        await accounts.Approve("u1");

        users.Verify(u => u.Save(It.Is<User>(user => !user.IsPending && !user.IsDisabled), default), Times.Once);
        mail.Verify(m => m.Queue(It.Is<OutgoingMail>(message => message.To == "u1@example.test"), default));
    }

    [Fact]
    public async Task ANewAddressIsConfirmedByMailAndAnothersIsNotGivenAway()
    {
        users.Setup(u => u.Find("u1", default)).ReturnsAsync(Make.User());
        passwords.Setup(p => p.Verify("hash", "current")).Returns(true);
        await Assert.ThrowsAsync<PortalException>(() => accounts.RequestEmail("u1", "new@example.test", "current", "s1"));

        mail.Setup(m => m.Settings(It.IsAny<CancellationToken>())).ReturnsAsync(new MailSettings { Host = "h", Port = 25, Security = "none", User = string.Empty, FromAddress = "portal@example.test" });
        await Assert.ThrowsAsync<PortalException>(() => accounts.RequestEmail("u1", "u1@example.test", "current", "s1"));
        users.Setup(u => u.FindByEmail("taken@example.test", default)).ReturnsAsync(Make.User("u2"));
        await accounts.RequestEmail("u1", "taken@example.test", "current", "s1");
        mail.Verify(m => m.Queue(It.IsAny<OutgoingMail>(), default), Times.Never);

        emails.Setup(e => e.Create("u1", "new@example.test", default)).ReturnsAsync("abc");
        await accounts.RequestEmail("u1", "new@example.test", "current", "s1");

        mail.Verify(m => m.Queue(It.Is<OutgoingMail>(message => message.To == "new@example.test" && message.Text!.Contains("/email?token=abc")), default));
        mail.Verify(m => m.Queue(It.Is<OutgoingMail>(message => message.To == "u1@example.test"), default));
        users.Verify(u => u.Save(It.IsAny<User>(), default), Times.Never);
    }

    [Fact]
    public async Task DeletingOnesOwnAccountNeedsThePasswordAndGivesUpInvites()
    {
        users.Setup(u => u.Find("u1", default)).ReturnsAsync(Make.User());
        passwords.Setup(p => p.Verify("hash", "current")).Returns(true);

        await Assert.ThrowsAsync<PortalException>(() => accounts.DeleteOwn("u1", "wrong", "s1"));
        users.Verify(u => u.Delete("u1", default), Times.Never);
        await accounts.DeleteOwn("u1", "current", "s1");

        invites.Verify(i => i.Release("u1", default));
        users.Verify(u => u.Delete("u1", default), Times.Once);
        connections.Verify(c => c.RevokeUser("u1", null));
    }

    [Fact]
    public async Task MakingAnAdminResetsAnExistingAccount()
    {
        users.Setup(u => u.FindByEmail("u1@example.test", default)).ReturnsAsync(Make.User() with { IsDisabled = true });
        passwords.Setup(p => p.Hash("new password 123")).Returns("new");

        await accounts.MakeAdmin("u1@example.test", "new password 123");

        users.Verify(u => u.Save(It.Is<User>(user => !user.IsDisabled && user.PasswordHash == "new"), default));
        users.Verify(u => u.SetRoles("u1", It.Is<IReadOnlyCollection<long>>(ids => ids.Contains(1)), default));
    }
}
