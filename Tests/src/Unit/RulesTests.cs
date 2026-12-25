namespace Markwardt.Portal.Tests.Unit;

public sealed class RulesTests
{
    [Theory]
    [InlineData("/open", true)]
    [InlineData("/OPEN", true)]
    [InlineData("/share", true)]
    [InlineData("/share/abc", true)]
    [InlineData("/shared", false)]
    [InlineData("/open/more", false)]
    [InlineData("/share/../admin", false)]
    [InlineData("/share/%2fadmin", false)]
    [InlineData("/share//admin", false)]
    [InlineData("/share\\admin", false)]
    public void PublicPathsOpenOnlyWhatIsListed(string path, bool expected)
        => Assert.Equal(expected, PublicPaths.Matches(["/open", "/share/*"], path));

    [Theory]
    [InlineData("notes", true)]
    [InlineData("a-1", true)]
    [InlineData("-a", false)]
    [InlineData("a-", false)]
    [InlineData("a.b", false)]
    [InlineData("A", false)]
    [InlineData("", false)]
    public void SubdomainsAreOneDnsLabel(string name, bool expected)
        => Assert.Equal(expected, Subdomain.IsValid(name));

    [Theory]
    [InlineData("a@b.com", true)]
    [InlineData("a@localhost", true)]
    [InlineData("a@b@c", false)]
    [InlineData("a b@c.com", false)]
    [InlineData("<a@b.com>", false)]
    [InlineData("a@b.com\r\nBcc: x@y.com", false)]
    [InlineData("nobody", false)]
    public void EmailAddressesAreSingleAndPlain(string text, bool expected)
        => Assert.Equal(expected, EmailAddress.IsValid(text));

    [Theory]
    [InlineData("1.1.0", "1.0.0", true)]
    [InlineData("1.10.0", "1.9.0", true)]
    [InlineData("1.0.0", "1.0.0", false)]
    [InlineData("0.9.0", "1.0.0", false)]
    [InlineData(null, "1.0.0", false)]
    [InlineData("nightly-2", "nightly-1", true)]
    public void NewerVersionsAreOffered(string? latest, string installed, bool expected)
        => Assert.Equal(expected, ReleaseVersion.IsNewer(latest, installed));

    [Theory]
    [InlineData("1.0.0", true)]
    [InlineData("../x", false)]
    [InlineData("1..0", false)]
    [InlineData("a/b", false)]
    public void VersionsThatNameFoldersAreSafe(string version, bool expected)
        => Assert.Equal(expected, ReleaseVersion.IsSafe(version));

    [Theory]
    [InlineData("/a?b=1", "/a?b=1")]
    [InlineData("//evil.test", "/")]
    [InlineData("/\\evil.test", "/")]
    [InlineData("https://evil.test", "/")]
    [InlineData(null, "/")]
    public void ReturnAddressesStayOnTheSite(string? path, string expected)
        => Assert.Equal(expected, LocalPath.Of(path));

    [Theory]
    [InlineData("owner/name", true)]
    [InlineData("owner/..", false)]
    [InlineData("owner", false)]
    [InlineData("owner/name/more", false)]
    public void RepositoriesAreOwnerAndName(string repository, bool expected)
        => Assert.Equal(expected, ReleaseSource.IsRepository(repository));

    [Theory]
    [InlineData("https://github.com/owner/name", "owner/name")]
    [InlineData(" https://www.GitHub.com/Owner/my.app.git ", "Owner/my.app")]
    [InlineData("github.com/owner/name/", "owner/name")]
    [InlineData("http://github.com/owner/name/releases/tag/v1.0.0", "owner/name")]
    [InlineData("https://github.com/owner/name?tab=readme#top", "owner/name")]
    [InlineData("owner/name", "owner/name")]
    [InlineData("https://gitlab.com/owner/name", null)]
    [InlineData("https://github.com.evil.test/owner/name", null)]
    [InlineData("https://github.com/owner", null)]
    [InlineData("github.com/owner", null)]
    [InlineData("https://github.com/owner/..", null)]
    [InlineData("", null)]
    public void ARepositoryIsNamedByItsAddress(string entered, string? expected)
        => Assert.Equal(expected, ReleaseSource.RepositoryOf(entered));

    [Fact]
    public void HtmlEncodesEverythingThatIsNotHtml()
    {
        Html inner = Html.Of($"<b>{"<x>"}</b>");
        Assert.Equal("<p>&lt;script&gt;<b>&lt;x&gt;</b><b>&lt;x&gt;</b>5</p>", Html.Of($"<p>{"<script>"}{inner}{new List<Html> { inner }}{5}</p>").Value);
    }

    [Fact]
    public void PortalCookiesNeverReachOrComeFromApps()
    {
        PortalCookies cookies = new(Make.Config());

        Assert.Equal("__Host-portal_app", cookies.App);
        Assert.Equal("theme=dark; other=1", cookies.Without("__Host-portal_app=secret; theme=dark; portal_session=x; other=1"));
        Assert.Null(cookies.Confine("__Host-portal_app=forged; Path=/"));
        Assert.Equal("a=1; Path=/", cookies.Confine("a=1; Domain=example.test; Path=/"));
    }

    [Fact]
    public void AdministratorsPassEveryCheck()
    {
        Access access = new() { IsAdmin = true };

        Assert.True(access.CanOpen("notes"));
        Assert.Equal(["edit"], access.Permissions(Make.Manifest("notes", "edit")));
    }

    [Fact]
    public void PermissionsOfOtherAppsDoNotCount()
    {
        Access access = new() { Grants = [new Grant("notes", Grant.Access), new Grant("other", "edit")] };

        Assert.True(access.CanOpen("notes"));
        Assert.False(access.CanOpen("other"));
        Assert.Empty(access.Permissions(Make.Manifest("notes", "edit")));
    }

    [Fact]
    public async Task AccessFollowsTheRolesHeld()
    {
        Mock<IUserStore> users = new();
        Mock<IRoleStore> roles = new();
        users.Setup(store => store.Roles("u1", default)).ReturnsAsync([new Role { Id = 5, Name = "Editors" }]);
        roles.Setup(store => store.UserGrants("u1", default)).ReturnsAsync([new Grant("notes", "edit")]);

        Access access = await new AccessService(users.Object, roles.Object).For("u1");

        Assert.False(access.IsAdmin);
        Assert.Equal(["Editors"], access.Roles);
        Assert.Single(access.Grants);
    }

    [Fact]
    public void GuessingIsSlowedPerAccountAndAddress()
    {
        FakeTime time = new();
        LoginThrottle throttle = new(time);
        for (int attempt = 0; attempt < 5; attempt++)
        {
            Assert.True(throttle.IsAllowed("a@b.com", "1.2.3.4"));
            throttle.Fail("a@b.com", "1.2.3.4");
        }

        Assert.False(throttle.IsAllowed("A@B.com ", "1.2.3.4"));
        Assert.True(throttle.IsAllowed("a@b.com", "5.6.7.8"));
        time.Advance(TimeSpan.FromMinutes(16));
        Assert.True(throttle.IsAllowed("a@b.com", "1.2.3.4"));
    }

    [Fact]
    public void StrangersCannotLockOutAFamiliarAddress()
    {
        LoginThrottle throttle = new(new FakeTime());
        throttle.Succeed("a@b.com", "1.2.3.4");
        for (int address = 0; address < 60; address++)
        {
            throttle.Fail("a@b.com", $"10.0.0.{address}");
        }

        Assert.False(throttle.IsAllowed("a@b.com", "9.9.9.9"));
        Assert.True(throttle.IsAllowed("a@b.com", "1.2.3.4"));
    }

    [Fact]
    public void Ipv6AddressesOfOneNetworkCountTogether()
    {
        LoginThrottle throttle = new(new FakeTime());
        for (int host = 1; host <= 30; host++)
        {
            throttle.Fail($"user{host}@b.com", $"2001:db8:1:2::{host}");
        }

        Assert.False(throttle.IsAllowed("other@b.com", "2001:db8:1:2::ffff"));
        Assert.True(throttle.IsAllowed("other@b.com", "2001:db8:1:3::1"));
    }

    [Fact]
    public void PasswordsNeedTwelveCharactersAndVerify()
    {
        Passwords passwords = new();
        string hash = passwords.Hash("correct horse battery");

        Assert.NotNull(passwords.Problem("eleven-char"));
        Assert.Null(passwords.Problem("twelve-chars"));
        Assert.NotNull(passwords.Problem(new string('x', 201)));
        Assert.True(passwords.Verify(hash, "correct horse battery"));
        Assert.False(passwords.Verify(hash, "wrong horse battery"));
        Assert.False(passwords.Verify(null, "correct horse battery"));
        Assert.False(passwords.Verify(hash, new string('x', 201)));
    }

    [Fact]
    public void SignInCodesWorkOnceAndBriefly()
    {
        FakeTime time = new();
        AuthorizationCodes codes = new(time);
        AuthorizationCode code = new("u1", "s1", "notes", "state");
        string first = codes.Issue(code);
        string late = codes.Issue(code);

        Assert.Equal(code, codes.Redeem(first));
        Assert.Null(codes.Redeem(first));
        time.Advance(TimeSpan.FromMinutes(2));
        Assert.Null(codes.Redeem(late));
    }

    [Fact]
    public void LostRightsEndOpenConnections()
    {
        ConnectionRegistry registry = new();
        List<string> ended = [];
        registry.Register("u1", "s1", () => ended.Add("first"));
        registry.Register("u1", "s2", () => ended.Add("second"));
        registry.Register("u2", "s3", () => ended.Add("third")).Dispose();

        registry.RevokeUser("u1", "s2");
        registry.RevokeUser("u2");
        Assert.Equal(["first"], ended);
        registry.RevokeSession("s2");
        Assert.Equal(["first", "second"], ended);
    }

    [Theory]
    [InlineData("""{"id":"notes","name":"Notes","entry":"Notes.dll","publicPaths":["/s/*"],}""", true)]
    [InlineData("""{"id":"Notes","name":"Notes","entry":"Notes.dll"}""", false)]
    [InlineData("""{"id":"notes","name":" ","entry":"Notes.dll"}""", false)]
    [InlineData("""{"id":"notes","name":"Notes","entry":"../Notes.dll"}""", false)]
    [InlineData("""{"id":"notes","name":"Notes","entry":"Notes.dll","publicPaths":["/*/x"]}""", false)]
    [InlineData("""{"id":"notes","name":"Notes","entry":"Notes.dll","permissions":[{"id":"access","name":"A"}]}""", false)]
    [InlineData("""{"id":"notes","name":"Notes","entry":"Notes.dll","settings":[{"id":"a","name":"A"},{"id":"a","name":"B"}]}""", false)]
    [InlineData("""{"id":"notes","name":"Notes","entry":"Notes.dll","settings":null}""", false)]
    [InlineData("""{"name":"Notes","entry":"Notes.dll"}""", false)]
    [InlineData("null", false)]
    public void ManifestsAreChecked(string json, bool valid)
    {
        if (valid)
        {
            Assert.Equal("notes", PortalManifest.Parse(json).Id);
        }
        else
        {
            Assert.Throws<FormatException>(() => PortalManifest.Parse(json));
        }
    }

    [Fact]
    public void IdentitySurvivesTheTripToTheApp()
    {
        PortalIdentity identity = new()
        {
            PortalUrl = "https://portal.example.test",
            AppUrl = "https://notes.example.test",
            User = new PortalUser { Id = "u1", Email = "zoë@example.test", Permissions = ["edit"] },
            Apps = [new PortalAppLink { Name = "Notes", Url = "https://notes.example.test" }],
        };

        PortalIdentity? read = PortalIdentity.Decode(identity.Encode());

        Assert.Equal("zoë@example.test", read!.User!.Email);
        Assert.True(read.User.Can("edit"));
        Assert.False(read.User.Can("delete"));
        Assert.Null(PortalIdentity.Decode("not base64!"));
        Assert.Null(PortalIdentity.Decode(null));
    }

    [Fact]
    public void ConfigIsCheckedAndExpanded()
    {
        PortalConfig config = new PortalConfig { Domain = "Example.Test.", DataFolder = "~/data", PublicPort = 8443 }.Resolve();

        Assert.Equal("example.test", config.Domain);
        Assert.StartsWith("/", config.DataFolder);
        Assert.DoesNotContain("~", config.DataFolder);
        Assert.Equal("https://portal.example.test:8443", config.PortalUrl);
        Assert.Throws<FormatException>(() => new PortalConfig { Scheme = "ftp" }.Resolve());
        Assert.Throws<FormatException>(() => new PortalConfig { Port = 6000, LocalPort = 6000 }.Resolve());
        Assert.Throws<FormatException>(() => new PortalConfig { PortalSubdomain = "a.b" }.Resolve());
    }
}
