namespace Markwardt.Portal.Tests.Unit;

public sealed class AccountServiceTests
{
    private readonly Mock<IUserStore> users = new();
    private readonly Mock<IRoleStore> roles = new();
    private readonly Mock<ISessionStore> sessions = new();
    private readonly Mock<ITokenStore> tokens = new();
    private readonly Mock<ICodes> codes = new();
    private readonly Mock<IInviteStore> members = new();
    private readonly Mock<IInviteService> invites = new();
    private readonly Mock<IPasskeyStore> passkeys = new();
    private readonly Mock<INameRegistry> names = new();
    private readonly Mock<ISignUpPolicy> signUp = new();
    private readonly Mock<IAccountGate> gate = new();
    private readonly Mock<IPasswords> passwords = new();
    private readonly Mock<ILoginThrottle> throttle = new();
    private readonly Mock<IMailService> mail = new();
    private readonly Mock<IConnectionRegistry> connections = new();
    private readonly Mock<IAccountHooks> hooks = new();
    private readonly Mock<IAccountDeletion> deletion = new();
    private readonly Mock<IAccessService> access = new();
    private readonly Mock<ISettingsStore> settings = new();
    private readonly AccountService accounts;

    public AccountServiceTests()
    {
        throttle.Setup(t => t.IsAllowed(It.IsAny<string>(), It.IsAny<string>())).Returns(true);
        throttle.Setup(t => t.Begin(It.IsAny<string>(), It.IsAny<string>())).Returns(Mock.Of<IDisposable>());
        roles.Setup(r => r.Held(It.IsAny<string>(), default)).ReturnsAsync([]);
        access.Setup(a => a.For(It.IsAny<string>(), default)).ReturnsAsync(new Access { Held = [] });
        gate.Setup(g => g.Enter(It.IsAny<CancellationToken>())).ReturnsAsync(Mock.Of<IDisposable>());
        signUp.Setup(s => s.Settings(It.IsAny<CancellationToken>())).ReturnsAsync(new SignUpSettings());
        signUp.Setup(s => s.AllowsAddressChange(It.IsAny<string>())).Returns(true);
        passwords.Setup(p => p.Verify("hash", "current")).Returns(true);
        passwords.Setup(p => p.Hash("new password 123")).Returns("new");
        codes.SetupGet(c => c.Lifetime).Returns(TimeSpan.FromMinutes(10));
        codes.Setup(c => c.Issue(It.IsAny<CodePurpose>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CodeSubject?>(), default))
            .ReturnsAsync(new IssuedCode { Secret = "browser", Code = "123456" });
        accounts = new(users.Object, roles.Object, sessions.Object, tokens.Object, codes.Object, members.Object, invites.Object, passkeys.Object, names.Object, signUp.Object, gate.Object, passwords.Object, throttle.Object, mail.Object, connections.Object, hooks.Object, deletion.Object, Mock.Of<INoticeStore>(), Mock.Of<INoticeKinds>(), access.Object, new ModuleCatalog([]), settings.Object, Mock.Of<IMaintenance>(), Make.Config());
    }

    [Fact]
    public async Task SigningInNeedsTheRightPasswordAndAConfirmedAccountThatIsEnabled()
    {
        User user = Make.User();
        users.Setup(u => u.FindByEmail(user.Email, default)).ReturnsAsync(user);
        sessions.Setup(s => s.Create(user.Id, default)).ReturnsAsync("cookie");

        Assert.Equal("cookie", await accounts.SignIn(user.Email, "current", "1.1.1.1"));
        PortalException wrong = await Assert.ThrowsAsync<PortalException>(() => accounts.SignIn(user.Email, "wrong", "1.1.1.1"));

        // Nothing tells a wrong password from an account that is disabled, unconfirmed or not there at all.
        foreach (User? other in new User?[] { user with { IsDisabled = true }, user with { IsUnconfirmed = true }, null })
        {
            users.Setup(u => u.FindByEmail(user.Email, default)).ReturnsAsync(other);
            Assert.Equal(wrong.Message, (await Assert.ThrowsAsync<PortalException>(() => accounts.SignIn(user.Email, "current", "1.1.1.1"))).Message);
        }

        sessions.Verify(s => s.Create(user.Id, default), Times.Once);
    }

    [Fact]
    public async Task ThrottledOrOversizedSignInIsNotEvenTried()
    {
        await Assert.ThrowsAsync<PortalException>(() => accounts.SignIn(new string('a', 1000), "x", "1.1.1.1"));
        await Assert.ThrowsAsync<PortalException>(() => accounts.SignIn("a@b.com", new string('x', 1000), "1.1.1.1"));
        throttle.VerifyNoOtherCalls();

        throttle.Setup(t => t.Begin(It.IsAny<string>(), It.IsAny<string>())).Returns((IDisposable?)null);
        await Assert.ThrowsAsync<PortalException>(() => accounts.SignIn("a@b.com", "x", "1.1.1.1"));
        passwords.Verify(p => p.Verify(It.IsAny<string?>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ResetByMailIsNotForAdministratorsDisabledAccountsOrStrangers()
    {
        User admin = Make.User("admin");
        User disabled = Make.User("disabled") with { IsDisabled = true };
        User member = Make.User("member");
        foreach (User user in new[] { admin, disabled, member })
        {
            users.Setup(u => u.FindByEmail(user.Email, default)).ReturnsAsync(user);
        }

        roles.Setup(r => r.Held("admin", default)).ReturnsAsync([HeldRole.Admin]);
        mail.Setup(m => m.Settings(It.IsAny<CancellationToken>())).ReturnsAsync(Mail());

        // Each gets a secret all the same, so that the answer does not tell them apart.
        foreach (string email in new[] { admin.Email, disabled.Email, "who@example.test" })
        {
            Assert.Equal("browser", await accounts.RequestReset(email, "1.1.1.1"));
            codes.Verify(c => c.Issue(CodePurpose.Password, email, "1.1.1.1", null, null, default));
        }

        mail.Verify(m => m.Queue(It.IsAny<OutgoingMail>(), default), Times.Never);
        await accounts.RequestReset(member.Email, "1.1.1.1", "earlier");
        codes.Verify(c => c.Issue(CodePurpose.Password, member.Email, "1.1.1.1", "earlier", It.Is<CodeSubject>(subject => subject.UserId == "member"), default));
        mail.Verify(m => m.Queue(It.Is<OutgoingMail>(message => message.To == member.Email && message.Text!.Contains("123456")), default), Times.Once);

        users.Setup(u => u.Find("disabled", default)).ReturnsAsync(disabled);
        await Assert.ThrowsAsync<PortalException>(() => accounts.MakeLink("disabled"));
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    public async Task APasswordLinkTakesPasskeysFromAnAccountThatWasNotConfirmed(bool unconfirmed, bool unproven, bool removed)
    {
        tokens.Setup(t => t.Find("abc", default)).ReturnsAsync("u1");
        users.Setup(u => u.Find("u1", default)).ReturnsAsync(Make.User() with { IsUnconfirmed = unconfirmed, IsUnproven = unproven });

        await accounts.UseLink("abc", "new password 123");

        users.Verify(u => u.Save(It.Is<User>(user => user.PasswordHash == "new" && user.IsConfirmed), default));
        passkeys.Verify(p => p.DeleteAll("u1", default), removed ? Times.Once : Times.Never);
        hooks.Verify(h => h.ForgetDevices("u1", default), removed ? Times.Once : Times.Never);
        tokens.Verify(t => t.Delete("u1", default));
        codes.Verify(c => c.End("u1", default));
        sessions.Verify(s => s.DeleteAll("u1", null, default));
    }

    [Fact]
    public async Task ALinkThatIsNotOneSetsNothing()
    {
        passwords.Setup(p => p.Problem("short")).Returns("Too short.");
        tokens.Setup(t => t.Find("abc", default)).ReturnsAsync("u1");

        await Assert.ThrowsAsync<PortalException>(() => accounts.UseLink("abc", "short"));
        await Assert.ThrowsAsync<PortalException>(() => accounts.UseLink("other", "new password 123"));
        users.Setup(u => u.Find("u1", default)).ReturnsAsync(Make.User() with { IsDisabled = true });
        await Assert.ThrowsAsync<PortalException>(() => accounts.UseLink("abc", "new password 123"));

        users.Verify(u => u.Save(It.IsAny<User>(), default), Times.Never);
    }

    [Fact]
    public async Task AResetByCodeDoesWhatOneByLinkDoes()
    {
        codes.Setup(c => c.Take(CodePurpose.Password, "browser", "123456", "1.1.1.1", null, default)).ReturnsAsync(new CodeSubject { UserId = "u1" });
        users.Setup(u => u.Find("u1", default)).ReturnsAsync(Make.User());

        await accounts.ResetPassword("browser", "123456", "new password 123", "1.1.1.1");

        users.Verify(u => u.Save(It.Is<User>(user => user.PasswordHash == "new" && user.IsConfirmed), default));
        tokens.Verify(t => t.Delete("u1", default));
        codes.Verify(c => c.End("u1", default));
        sessions.Verify(s => s.DeleteAll("u1", null, default));
        connections.Verify(c => c.RevokeUser("u1", null));
    }

    [Fact]
    public async Task APasswordThatIsRefusedDoesNotUseUpTheCode()
    {
        passwords.Setup(p => p.Problem("short")).Returns("Too short.");

        await Assert.ThrowsAsync<PortalException>(() => accounts.ResetPassword("browser", "123456", "short", "1.1.1.1"));

        codes.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ACodeConfirmsTheAccountItWasMadeFor()
    {
        codes.Setup(c => c.Take(CodePurpose.Register, "browser", "123456", "1.1.1.1", null, default)).ReturnsAsync(new CodeSubject { UserId = "u1" });

        // One replaced by registering again is gone.
        await Assert.ThrowsAsync<PortalException>(() => accounts.ConfirmByCode("browser", "123456", "1.1.1.1"));
        users.Verify(u => u.Save(It.IsAny<User>(), default), Times.Never);

        users.Setup(u => u.Find("u1", default)).ReturnsAsync(Make.User() with { IsUnconfirmed = true });
        await accounts.ConfirmByCode("browser", "123456", "1.1.1.1");

        users.Verify(u => u.Save(It.Is<User>(user => !user.IsUnconfirmed), default));
        invites.Verify(i => i.Confirmed("u1", default));
    }

    [Fact]
    public async Task TheLastAdministratorStaysWhileLocalAdminIsOff()
    {
        settings.Setup(s => s.Get("local_admin", default)).ReturnsAsync("off");
        users.Setup(u => u.Find("u1", default)).ReturnsAsync(Make.User());
        roles.Setup(r => r.Held("u1", default)).ReturnsAsync([HeldRole.Admin]);
        users.Setup(u => u.CountOtherAdmins("u1", default)).ReturnsAsync(0);

        await Assert.ThrowsAsync<PortalException>(() => accounts.SetRoles("u1", [HeldRole.Verifier]));
        await Assert.ThrowsAsync<PortalException>(() => accounts.SetDisabled("u1", true));
        await Assert.ThrowsAsync<PortalException>(() => accounts.Delete("u1"));
        hooks.Verify(h => h.SetDisabled(It.IsAny<string>(), It.IsAny<bool>(), default), Times.Never);

        users.Setup(u => u.CountOtherAdmins("u1", default)).ReturnsAsync(1);
        await accounts.Delete("u1");
        deletion.Verify(d => d.Erase("u1", false, default), Times.Once);
        deletion.Verify(d => d.Tell(CancellationToken.None), Times.Once);
        connections.Verify(c => c.RevokeUser("u1", null));
    }

    [Fact]
    public async Task DisablingSignsOutEverywhereAndTellsTheModules()
    {
        users.Setup(u => u.Find("u1", default)).ReturnsAsync(Make.User());

        await accounts.SetDisabled("u1", true);

        users.Verify(u => u.Save(It.Is<User>(user => user.IsDisabled), default));
        tokens.Verify(t => t.Delete("u1", default));
        codes.Verify(c => c.End("u1", default));
        sessions.Verify(s => s.DeleteAll("u1", null, default));
        connections.Verify(c => c.RevokeUser("u1", null));
        hooks.Verify(h => h.SetDisabled("u1", true, default));
    }

    [Fact]
    public async Task OnlyRolesThereAreCanBeGiven()
    {
        users.Setup(u => u.Find("u1", default)).ReturnsAsync(Make.User());

        await Assert.ThrowsAsync<PortalException>(() => accounts.SetRoles("u1", [new HeldRole("nothing", "boss")]));
        await accounts.SetRoles("u1", [HeldRole.Verifier]);

        roles.Verify(r => r.Set("u1", It.Is<IReadOnlyCollection<HeldRole>>(held => held.Single() == HeldRole.Verifier), It.IsAny<IReadOnlyCollection<string>>(), default), Times.Once);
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
    public async Task ChangingThePasswordTakesProofAndKeepsOnlyThisSession()
    {
        users.Setup(u => u.Find("u1", default)).ReturnsAsync(Make.User());

        await Assert.ThrowsAsync<PortalException>(() => accounts.ChangePassword("u1", new Proof { Password = "wrong" }, "new password 123", "s1"));
        await Assert.ThrowsAsync<PortalException>(() => accounts.ChangePassword("u1", new Proof { PasskeyOwner = "u2" }, "new password 123", "s1"));
        users.Verify(u => u.Save(It.IsAny<User>(), default), Times.Never);
        await accounts.ChangePassword("u1", new Proof { PasskeyOwner = "u1" }, "new password 123", "s1");

        users.Verify(u => u.Save(It.Is<User>(user => user.PasswordHash == "new"), default));
        sessions.Verify(s => s.DeleteAll("u1", "s1", default));
        connections.Verify(c => c.RevokeUser("u1", "s1"));
    }

    [Fact]
    public async Task GuessingTheCurrentPasswordIsLimited()
    {
        throttle.Setup(t => t.Begin("change:u1", "s1")).Returns((IDisposable?)null);

        PortalException refused = await Assert.ThrowsAsync<PortalException>(() => accounts.ChangePassword("u1", new Proof { Password = "current" }, "new password 123", "s1"));

        Assert.Contains("Too many", refused.Message);
        users.Verify(u => u.Save(It.IsAny<User>(), default), Times.Never);
    }

    [Theory]
    [InlineData("Sam", true)]
    [InlineData("Samantha", false)]
    public async Task AVerificationIsOfTheNameItWasGivenTo(string name, bool verified)
    {
        users.Setup(u => u.Find("u1", default)).ReturnsAsync(Make.User() with { Name = "Sam", IsVerified = true });

        await accounts.SetName("u1", $" {name} ");

        users.Verify(u => u.Save(It.Is<User>(user => user.Name == name && user.IsVerified == verified), default));
    }

    [Fact]
    public async Task ATakenNameIsRefusedAndAnotherNameIsNotVerifiedByMistake()
    {
        users.Setup(u => u.Find("u1", default)).ReturnsAsync(Make.User() with { Name = "Sam" });
        names.Setup(n => n.IsTaken("Lee", "u1", "u1@example.test", default)).ReturnsAsync(true);

        await Assert.ThrowsAsync<PortalException>(() => accounts.SetName("u1", "Lee"));
        await Assert.ThrowsAsync<PortalException>(() => accounts.SetVerified("u1", true, "Sim"));
        users.Verify(u => u.Save(It.IsAny<User>(), default), Times.Never);
    }

    [Fact]
    public async Task ANewAddressIsConfirmedByCodeAndWhetherItIsTakenDoesNotShow()
    {
        users.Setup(u => u.Find("u1", default)).ReturnsAsync(Make.User());
        Proof proof = new() { Password = "current" };
        await Assert.ThrowsAsync<PortalException>(() => accounts.RequestEmail("u1", "new@example.test", proof, "s1", "1.1.1.1"));

        mail.Setup(m => m.Settings(It.IsAny<CancellationToken>())).ReturnsAsync(Mail());
        await Assert.ThrowsAsync<PortalException>(() => accounts.RequestEmail("u1", "u1@example.test", proof, "s1", "1.1.1.1"));
        users.Setup(u => u.FindByEmail("taken@example.test", default)).ReturnsAsync(Make.User("u2"));
        Assert.Equal("browser", await accounts.RequestEmail("u1", "taken@example.test", proof, "s1", "1.1.1.1"));
        codes.Verify(c => c.Issue(CodePurpose.Email, "u1", "1.1.1.1", null, null, default));

        // The old address is warned either way, and the taken one hears nothing.
        mail.Verify(m => m.Queue(It.Is<OutgoingMail>(message => message.To == "u1@example.test"), default), Times.Once);
        mail.Verify(m => m.Queue(It.Is<OutgoingMail>(message => message.To == "taken@example.test"), default), Times.Never);

        Assert.Equal("browser", await accounts.RequestEmail("u1", "new@example.test", proof, "s1", "1.1.1.1"));

        codes.Verify(c => c.Issue(CodePurpose.Email, "u1", "1.1.1.1", null, It.Is<CodeSubject?>(subject => subject != null && subject.Email == "new@example.test" && subject.Session == "s1"), default));
        mail.Verify(m => m.Queue(It.Is<OutgoingMail>(message => message.To == "new@example.test" && message.Text!.Contains("123456")), default));
        users.Verify(u => u.Save(It.IsAny<User>(), default), Times.Never);
    }

    [Fact]
    public async Task WithoutConfirmationANewAddressIsTakenAtOnceAndShownAsUnproven()
    {
        signUp.Setup(s => s.Settings(It.IsAny<CancellationToken>())).ReturnsAsync(new SignUpSettings { ConfirmsEmail = false });
        users.Setup(u => u.Find("u1", default)).ReturnsAsync(Make.User() with { Name = "Sam", IsVerified = true });

        Assert.Null(await accounts.RequestEmail("u1", "new@example.test", new Proof { Password = "current" }, "s1", "1.1.1.1"));

        users.Verify(u => u.Save(It.Is<User>(user => user.Email == "new@example.test" && user.IsUnproven && !user.IsVerified), default));
    }

    [Fact]
    public async Task DeletingOnesOwnAccountTakesProofAndGivesUpInvites()
    {
        users.Setup(u => u.Find("u1", default)).ReturnsAsync(Make.User());

        await Assert.ThrowsAsync<PortalException>(() => accounts.DeleteOwn("u1", new Proof { Password = "wrong" }, "s1"));
        deletion.Verify(d => d.Erase(It.IsAny<string>(), It.IsAny<bool>(), default), Times.Never);
        await accounts.DeleteOwn("u1", new Proof { Password = "current" }, "s1", withContent: true);

        members.Verify(i => i.Release("u1", default));
        deletion.Verify(d => d.Erase("u1", true, default), Times.Once);
        connections.Verify(c => c.RevokeUser("u1", null));
    }

    [Fact]
    public async Task MakingAnAdministratorResetsAnExistingAccount()
    {
        users.Setup(u => u.FindByEmail("u1@example.test", default)).ReturnsAsync(Make.User() with { IsDisabled = true });

        await accounts.MakeAdmin("u1@example.test", "new password 123");

        users.Verify(u => u.Save(It.Is<User>(user => !user.IsDisabled && user.PasswordHash == "new"), default));
        roles.Verify(r => r.Set("u1", It.Is<IReadOnlyCollection<HeldRole>>(held => held.Contains(HeldRole.Admin)), It.IsAny<IReadOnlyCollection<string>>(), default));
    }

    private MailSettings Mail()
        => new() { Host = "h", Port = 25, Security = "none", User = string.Empty, FromAddress = "portal@example.test" };
}
