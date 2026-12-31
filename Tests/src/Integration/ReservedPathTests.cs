namespace Markwardt.Portal.Tests.Integration;

/// <summary>
/// What the portal answers under its reserved path, on its own host and on a module's: who is looking, avatars and people.
/// </summary>
public sealed class ReservedPathTests
{
    [Fact]
    public async Task EveryHostSaysWhoIsLooking()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        await portal.Account("sam@example.test", "Sam");
        using Browser sam = await portal.SignedIn("sam@example.test");
        string app = portal.AppUrl("open");

        using Browser visitor = portal.Browser();
        JsonElement unknown = await visitor.Read<JsonElement>($"{portal.Url}/_portal/me");
        Assert.Equal((false, "/login"), (unknown.GetProperty("signedIn").GetBoolean(), unknown.GetProperty("signInUrl").GetString()));
        unknown = await visitor.Read<JsonElement>($"{app}/_portal/me");
        Assert.Equal((false, "/_portal/signin", string.Empty), (unknown.GetProperty("signedIn").GetBoolean(), unknown.GetProperty("signInUrl").GetString(), unknown.GetProperty("email").GetString()));

        using HttpRequestMessage navigation = new(HttpMethod.Get, $"{app}/");
        navigation.Headers.Add("Sec-Fetch-Dest", "document");
        navigation.Headers.Accept.ParseAdd("text/html");
        await sam.Send(navigation);
        foreach (string host in (string[])[portal.Url, app])
        {
            JsonElement me = await sam.Read<JsonElement>($"{host}/_portal/me");
            Assert.Equal(
                ("Sam", "sam@example.test", $"{portal.Url}/account", $"{portal.Url}/messages", $"{portal.Url}/logout", 0),
                (me.GetProperty("name").GetString(), me.GetProperty("email").GetString(), me.GetProperty("accountUrl").GetString(),
                    me.GetProperty("messagesUrl").GetString(), me.GetProperty("signOutUrl").GetString(), me.GetProperty("messages").GetInt32()));
        }

        Assert.False((await portal.Local().Read<JsonElement>($"{portal.Config.LocalUrl}/_portal/me")).GetProperty("signedIn").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await sam.Get($"{portal.Url}/_portal/nothing")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await sam.Get($"{app}/_portal/nothing")).Status);
    }

    [Fact]
    public async Task PeopleAreShownByNameAndOnlyAdministratorsAndVerifiersMarkThem()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        string sam = await portal.Account("sam@example.test", "Sam");
        await portal.Account("vera@example.test", "Vera", HeldRole.Verifier);
        using Browser member = await portal.SignedIn("sam@example.test");
        using Browser verifier = await portal.SignedIn("vera@example.test");
        using Browser visitor = portal.Browser();
        await visitor.Do($"{portal.Url}/api/signup", new SignUpRequest { Name = "Una", Email = "una@example.test", Password = portal.Password });
        string waiting = (await admin.Read<UsersView>($"{portal.Url}/api/admin/users")).Users.Single(user => user.Email == "una@example.test").Id;

        (HttpStatusCode status, string body) = await visitor.Call($"{portal.Url}/_portal/people?ids={sam},{waiting},nobody");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.DoesNotContain("@", body);
        JsonElement person = Assert.Single(JsonDocument.Parse(body).RootElement.EnumerateArray().ToList());
        Assert.Equal(("Sam", false, JsonValueKind.Null), (person.GetProperty("name").GetString(), person.GetProperty("canVerify").GetBoolean(), person.GetProperty("messageUrl").ValueKind));
        Assert.True((await verifier.Read<JsonElement>($"{portal.Url}/_portal/people?ids={sam}"))[0].GetProperty("canVerify").GetBoolean());
        Assert.Equal($"{portal.Url}/messages?to={sam}", (await verifier.Read<JsonElement>($"{portal.Url}/_portal/people?ids={sam}"))[0].GetProperty("messageUrl").GetString());

        string verify = $"{portal.Url}/_portal/people/{sam}/verify";
        VerifyRequest mark = new() { Verified = true, Name = "Sam" };
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.Call(verify, mark)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.Call(verify, mark)).Status);
        foreach ((string? origin, bool header) in new (string?, bool)[] { ("http://evil.test", true), (portal.AppUrl("open"), true), (null, true), (portal.Url, false) })
        {
            using HttpRequestMessage forged = new(HttpMethod.Post, verify) { Content = JsonContent.Create(mark) };
            if (origin is not null)
            {
                forged.Headers.Add("Origin", origin);
            }

            if (header)
            {
                forged.Headers.Add("X-Portal", "1");
            }

            Assert.Equal(HttpStatusCode.BadRequest, (await verifier.Send(forged)).Status);
        }

        Assert.Contains("name changed", (await verifier.Post(verify, mark with { Name = "Sim" })).Message);
        Assert.False((await member.Read<MeView>($"{portal.Url}/api/me")).IsVerified);
        Assert.Equal(HttpStatusCode.OK, (await verifier.Call(verify, mark)).Status);
        Assert.True((await member.Read<MeView>($"{portal.Url}/api/me")).IsVerified);

        // A module's host takes it too, from its own pages alone.
        string app = portal.AppUrl("open");
        using HttpRequestMessage navigation = new(HttpMethod.Get, $"{app}/");
        navigation.Headers.Add("Sec-Fetch-Dest", "document");
        navigation.Headers.Accept.ParseAdd("text/html");
        await verifier.Send(navigation);
        Assert.Equal(HttpStatusCode.OK, (await verifier.Call($"{app}/_portal/people/{sam}/verify", mark with { Verified = false })).Status);
        Assert.False((await member.Read<MeView>($"{portal.Url}/api/me")).IsVerified);
        Assert.Equal(HttpStatusCode.Forbidden, (await verifier.Call($"{portal.Url}/api/admin/users")).Status);
    }

    [Fact]
    public async Task OnlyASmallSquarePictureBecomesAnAvatar()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        string id = await portal.Account("sam@example.test", "Sam");
        using Browser sam = await portal.SignedIn("sam@example.test");
        string upload = $"{portal.Url}/api/account/avatar";

        byte[] large = [.. Pictures.Png(64, 64), .. new byte[200 * 1024]];
        foreach (byte[] wrong in new[] { Encoding.UTF8.GetBytes("<svg onload='alert(1)'/>"), Pictures.Png(64, 32), Pictures.Png(8, 8), Pictures.Png(1024, 1024), large, [] })
        {
            Assert.NotEqual(HttpStatusCode.OK, await Upload(portal, sam, upload, wrong));
        }

        Assert.Null((await sam.Read<MeView>($"{portal.Url}/api/me")).Avatar);
        using Browser visitor = portal.Browser();
        Assert.NotEqual(HttpStatusCode.OK, await Upload(portal, visitor, upload, Pictures.Png(64, 64)));
        Assert.Equal(HttpStatusCode.OK, await Upload(portal, sam, upload, Pictures.Png(64, 64)));
        string version = (await sam.Read<MeView>($"{portal.Url}/api/me")).Avatar!;

        foreach (string host in (string[])[portal.Url, portal.AppUrl("open"), portal.AppUrl("fixture")])
        {
            using HttpResponseMessage picture = await visitor.Http.GetAsync($"{host}/_portal/avatar/{id}?v={version}");
            Assert.Equal((HttpStatusCode.OK, "image/png"), (picture.StatusCode, picture.Content.Headers.ContentType!.MediaType));
            Assert.Equal(Pictures.Png(64, 64), await picture.Content.ReadAsByteArrayAsync());
            Assert.Contains("default-src 'none'", picture.Headers.GetValues("Content-Security-Policy").Single());
            Assert.Equal("nosniff", picture.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.True(picture.Headers.CacheControl!.MaxAge > TimeSpan.FromDays(1));
        }

        await admin.Do($"{portal.Url}/api/admin/users/{id}/avatar/remove");
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.Get($"{portal.Url}/_portal/avatar/{id}?v={version}")).Status);
    }

    private static async Task<HttpStatusCode> Upload(TestPortal portal, Browser browser, string url, byte[] content)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, url) { Content = new ByteArrayContent(content) };
        request.Headers.Add("X-Portal", "1");
        request.Headers.Add("Origin", portal.Url);
        return (await browser.Send(request)).Status;
    }
}
