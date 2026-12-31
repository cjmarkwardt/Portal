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
        Access access = new() { Held = [HeldRole.Admin] };

        Assert.True(access.CanOpen(Make.Manifest()));
        Assert.True(access.CanVerify);
        Assert.Equal(["edit"], access.Permissions(Make.Manifest("notes", "edit")));
    }

    [Fact]
    public void ARoleOfAModuleCountsThereAlone()
    {
        PortalManifest notes = Make.Manifest("notes", "edit", "purge") with { Roles = [new ManifestRole { Id = "writer", Name = "Writer", Permissions = ["edit"] }] };
        Access access = new() { Held = [new HeldRole("notes", "writer"), new HeldRole("other", "boss")] };

        Assert.True(access.CanOpen(notes));
        Assert.Equal(["edit"], access.Permissions(notes));
        Assert.Equal(["Writer"], access.RoleNames(notes));
        Assert.False(access.CanOpen(Make.Manifest("other")));
        Assert.False(access.IsAdmin);
        Assert.False(access.CanVerify);

        // An open module is for every account.
        Assert.True(access.CanOpen(Make.Manifest("third") with { Open = true }));
    }

    [Fact]
    public void AClosedModuleThatDeclaresNoRolesHasOneForUsingIt()
    {
        Assert.Equal(["access"], Make.Manifest().OfferedRoles.Select(role => role.Id));
        Assert.Empty((Make.Manifest() with { Open = true }).OfferedRoles);
        Assert.True(new Access { Held = [new HeldRole("notes", "access")] }.CanOpen(Make.Manifest()));
        Assert.Empty(new Access { Held = [new HeldRole("notes", "access")] }.Permissions(Make.Manifest("notes", "edit")));
    }

    [Fact]
    public void OneWhoCannotSignInIsDescribedWithoutRights()
    {
        Access access = new() { Held = [HeldRole.Admin] };

        PortalUser disabled = access.Describe(Make.User() with { Name = "Sam", IsDisabled = true }, Make.Manifest("notes", "edit"));

        Assert.Equal(("Sam", true, false), (disabled.Name, disabled.IsDisabled, disabled.IsAdmin));
        Assert.Empty(disabled.Roles);
        Assert.False(disabled.Can("edit"));
    }

    [Theory]
    [InlineData("  Sam   Lee ", "Sam Lee")]
    [InlineData("Zoe\u0308", "Zo\u00EB")]
    public void NamesAreTidied(string given, string kept)
        => Assert.Equal(kept, PersonName.Of(given));

    [Theory]
    [InlineData("a\nb")]
    [InlineData("Sam\u200B")]
    [InlineData("Sam\u202Emas")]
    [InlineData("\u3164")]
    [InlineData("\uE000")]
    public void NamesThatShowOtherwiseThanTheyAreAreRefused(string given)
        => Assert.Throws<PortalException>(() => PersonName.Of(given));

    [Theory]
    [InlineData("Sam", "sam", true)]
    [InlineData("Sam", "\uFF33\uFF41\uFF4D", true)]
    [InlineData("Sam", "Sam\uFE0F", true)]
    [InlineData("Sam", "Sim", false)]
    public void NamesThatLookTheSameAreOneName(string first, string second, bool same)
        => Assert.Equal(same, PersonName.Key(first) == PersonName.Key(second));

    [Fact]
    public async Task AddressesAreHashedByTheNetworkTheyCome()
    {
        Mock<ISettingsStore> settings = new();
        AddressHasher hasher = new(settings.Object);
        await hasher.Load();

        Assert.Equal(hasher.Hash(IPAddress.Parse("2001:db8:1:2::1")), hasher.Hash(IPAddress.Parse("2001:db8:1:2:ffff::9")));
        Assert.NotEqual(hasher.Hash(IPAddress.Parse("2001:db8:1:2::1")), hasher.Hash(IPAddress.Parse("2001:db8:1:3::1")));
        Assert.Equal(hasher.Hash(IPAddress.Parse("192.0.2.1")), hasher.Hash(IPAddress.Parse("::ffff:192.0.2.1")));
        Assert.NotEqual(hasher.Hash(IPAddress.Parse("192.0.2.1")), hasher.Hash(IPAddress.Parse("192.0.2.2")));
        settings.Verify(s => s.Set("address.key", It.IsAny<string>(), default), Times.Once);
    }

    [Theory]
    [InlineData(16, 16, "image/png")]
    [InlineData(300, 200, "image/png")]
    public void APictureSaysItsSize(int width, int height, string type)
        => Assert.Equal(new Picture(type, width, height), Picture.Read(Pictures.Png(width, height)));

    [Theory]
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg' width='32' height='32'/>")]
    [InlineData("GIF89a........................................................")]
    [InlineData("RIFF\u0016\0\0\0WEBPVP8X\n\0\0\0\u0002\0\0\0\u001F\0\0\u001F\0\0")]
    public void OtherFilesAreNotPictures(string content)
        => Assert.Null(Picture.Read(Encoding.ASCII.GetBytes(content)));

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
    [InlineData("""{"id":"notes","name":"Notes","publicPaths":["/s/*"],}""", true)]
    [InlineData("""{"id":"Notes","name":"Notes"}""", false)]
    [InlineData("""{"id":"notes","name":" "}""", false)]
    [InlineData("""{"id":"notes","name":"Notes","publicPaths":["/*/x"]}""", false)]
    [InlineData("""{"id":"notes","name":"Notes","permissions":[{"id":"access","name":"A"}]}""", false)]
    [InlineData("""{"id":"notes","name":"Notes","settings":[{"id":"a","name":"A"},{"id":"a","name":"B"}]}""", false)]
    [InlineData("""{"id":"notes","name":"Notes","settings":null}""", false)]
    [InlineData("""{"name":"Notes"}""", false)]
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
