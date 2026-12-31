namespace Markwardt.Portal.Tests.Integration;

public sealed class PasskeyTests
{
    [Fact]
    public async Task APasskeyIsAddedByProvingWhoOneIsAndThenSignsIn()
    {
        await using TestPortal portal = await TestPortal.Start();
        await portal.Account("sam@example.test");
        using Browser sam = await portal.SignedIn("sam@example.test");
        using Authenticator key = new(portal.Url);
        string passkeys = $"{portal.Url}/_portal/account/passkeys";

        Assert.Contains("wrong", (await sam.Post($"{passkeys}/begin", new PasswordRequest { Password = "a wrong password" })).Message);
        await Add(portal, sam, key);
        PasskeyRow row = Assert.Single(await sam.Read<List<PasskeyRow>>(passkeys));
        Assert.Equal((key.Id, "Passkey"), (row.Id, row.Name));
        await sam.Do($"{passkeys}/{row.Id}/name", new NameRequest { Name = "Phone" });
        Assert.Equal("Phone", Assert.Single(await sam.Read<List<PasskeyRow>>(passkeys)).Name);

        using Browser other = portal.Browser();
        PasskeyAnswer answer = key.Sign(await Options(portal, other));
        await other.Do($"{portal.Url}/_portal/session/passkey", new PasskeySignInRequest { Passkey = answer });
        Assert.Equal("sam@example.test", (await other.Read<MeView>($"{portal.Url}/_portal/viewer")).Email);

        // An answer counts once.
        using Browser replay = portal.Browser();
        Assert.Equal(HttpStatusCode.Unauthorized, (await replay.Call($"{portal.Url}/_portal/session/passkey", new PasskeySignInRequest { Passkey = answer })).Status);

        // It takes the place of the password where that is asked for.
        string next = "a brand new password";
        PasskeyAnswer proof = key.Sign(await ProveWho(portal, sam));
        await sam.Do($"{portal.Url}/_portal/account/password", new NewPasswordRequest { Passkey = proof, Password = next, Again = next });
        using Browser changed = await portal.SignedIn("sam@example.test", next);

        await sam.Delete($"{passkeys}/{row.Id}");
        Assert.Empty(await sam.Read<List<PasskeyRow>>(passkeys));
        Assert.Equal(HttpStatusCode.Unauthorized, (await replay.Call($"{portal.Url}/_portal/session/passkey", new PasskeySignInRequest { Passkey = key.Sign(await Options(portal, replay)) })).Status);
    }

    [Fact]
    public async Task APasskeyIsTakenAtAModulesAddressAsAtThePortalsOwn()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        await portal.Account("sam@example.test");
        using Browser sam = await portal.SignedIn("sam@example.test");
        using Authenticator key = new(portal.Url);
        await Add(portal, sam, key);
        string app = portal.AppUrl("fixture");

        using Browser other = portal.Browser();
        key.Origin = app;
        PasskeyAnswer answer = key.Sign(await Challenge(other, $"{app}/_portal/passkey/options", new { }));
        await other.Do($"{app}/_portal/session/passkey", new PasskeySignInRequest { Passkey = answer });

        Assert.True((await other.Read<MeView>($"{portal.Url}/_portal/viewer")).SignedIn);
    }

    [Fact]
    public async Task APasskeyAnswerThatIsNotAsAskedIsRefused()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        string id = await portal.Account("sam@example.test");
        await portal.Account("lee@example.test");
        using Browser sam = await portal.SignedIn("sam@example.test");
        using Browser lee = await portal.SignedIn("lee@example.test");
        using Authenticator key = new(portal.Url);
        await Add(portal, sam, key);
        using Browser visitor = portal.Browser();

        async Task Refused(Action<Authenticator> wrong)
        {
            (key.Origin, key.Site, key.VerifiesUser) = (portal.Url, "portal.test", true);
            wrong(key);
            Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.Call($"{portal.Url}/_portal/session/passkey", new PasskeySignInRequest { Passkey = key.Sign(await Options(portal, visitor)) })).Status);
        }

        // Another page, such as another program's subdomain or a look-alike, another site, and nobody asked who holds it.
        await Refused(answer => answer.Origin = portal.AppUrl("another-program"));
        await Refused(answer => answer.Origin = "http://portal.portal.evil");
        await Refused(answer => answer.Site = "evil.test");
        await Refused(answer => answer.VerifiesUser = false);
        (key.Origin, key.Site, key.VerifiesUser) = (portal.Url, "portal.test", true);

        // Someone else's passkey does not prove who one is, and a challenge is of the one it was given to.
        using Authenticator own = new(portal.Url);
        await Add(portal, lee, own);
        Assert.Contains("not accepted", (await lee.Post($"{portal.Url}/_portal/account/delete", new PasswordRequest { Passkey = key.Sign(await ProveWho(portal, lee)) })).Message);
        PasskeyChallenge sams = await ProveWho(portal, sam);
        Assert.True((await lee.Post($"{portal.Url}/_portal/account/delete", new PasswordRequest { Passkey = own.Sign(sams) })).IsError);
        Assert.True((await lee.Post($"{portal.Url}/_portal/account/delete", new PasswordRequest { Passkey = own.Sign(await Options(portal, visitor)) })).IsError);
        using Authenticator third = new(portal.Url);
        PasskeyChallenge registration = await Begin(portal, sam);
        Assert.True((await lee.Post($"{portal.Url}/_portal/account/passkeys", new AddPasskeyRequest { Passkey = third.Create(registration), Name = "Theirs" })).IsError);
        Assert.Single(await lee.Read<List<PasskeyRow>>($"{portal.Url}/_portal/account/passkeys"));

        // Another's passkey is not theirs to rename or remove.
        await lee.Delete($"{portal.Url}/_portal/account/passkeys/{key.Id}");
        Assert.Single(await sam.Read<List<PasskeyRow>>($"{portal.Url}/_portal/account/passkeys"));

        await admin.Do($"{portal.Url}/_portal/admin/users/{id}/disable");
        await Refused(_ => { });
    }

    [Fact]
    public async Task AResetByCodeRemovesThePasskeysOfAnAccountThatWasNeverConfirmed()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        await admin.Do($"{portal.Url}/_portal/admin/signup", new SignUpView { ConfirmsEmail = false, MailLimit = 50, AddressLimit = 5 });
        using Browser maker = portal.Browser();
        await maker.Do($"{portal.Url}/_portal/signup", new SignUpRequest { Name = "Squatter", Email = "owner@example.test", Password = portal.Password });
        using Authenticator key = new(portal.Url);
        await Add(portal, maker, key);

        await portal.SetUpMail();
        using Browser owner = portal.Browser();
        await owner.Do($"{portal.Url}/_portal/forgot", new EmailRequest { Email = "owner@example.test" });
        await owner.Do($"{portal.Url}/_portal/forgot/code", new ResetRequest { Code = await portal.Smtp.Code("owner@example.test"), Password = "the owners own password", Again = "the owners own password" });

        Assert.False((await maker.Read<MeView>($"{portal.Url}/_portal/viewer")).SignedIn);
        Assert.Equal(HttpStatusCode.Unauthorized, (await maker.Call($"{portal.Url}/_portal/session/passkey", new PasskeySignInRequest { Passkey = key.Sign(await Options(portal, maker)) })).Status);
    }

    private static async Task<PasskeyChallenge> Options(TestPortal portal, Browser browser)
        => await Challenge(browser, $"{portal.Url}/_portal/passkey/options", new { });

    private static async Task<PasskeyChallenge> ProveWho(TestPortal portal, Browser browser)
        => await Challenge(browser, $"{portal.Url}/_portal/account/passkeys/confirm", new { });

    private static async Task<PasskeyChallenge> Begin(TestPortal portal, Browser browser)
        => await Challenge(browser, $"{portal.Url}/_portal/account/passkeys/begin", new PasswordRequest { Password = portal.Password });

    private static async Task<PasskeyChallenge> Challenge(Browser browser, string url, object body)
    {
        (HttpStatusCode status, string text) = await browser.Call(url, body);
        Assert.True(status == HttpStatusCode.OK, $"{status}: {text}");
        return JsonSerializer.Deserialize<PasskeyChallenge>(text, JsonSerializerOptions.Web)!;
    }

    private static async Task Add(TestPortal portal, Browser browser, Authenticator key)
        => await browser.Do($"{portal.Url}/_portal/account/passkeys", new AddPasskeyRequest { Passkey = key.Create(await Begin(portal, browser)), Name = string.Empty });
}
