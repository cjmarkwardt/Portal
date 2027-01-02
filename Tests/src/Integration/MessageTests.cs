namespace Markwardt.Portal.Tests.Integration;

/// <summary>
/// What accounts may and may not do with messages.
/// </summary>
public sealed class MessageTests
{
    [Fact]
    public async Task AMessageIsBetweenItsTwoSidesAndOnlyItsSenderTakesItBack()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        (string sam, Browser samBrowser) = await portal.Person("Sam");
        (string lee, Browser leeBrowser) = await portal.Person("Lee");
        (string _, Browser kim) = await portal.Person("Kim");
        using Browser first = samBrowser, second = leeBrowser, third = kim;

        Assert.False((await portal.Write(samBrowser, lee, "Hello\nthere")).IsError);
        Assert.Equal(1, (await leeBrowser.Read<JsonElement>($"{portal.Url}/_portal/me")).GetProperty("messages").GetInt32());
        ConversationRow row = Assert.Single((await leeBrowser.Read<MessagesView>($"{portal.Url}/_portal/messages")).Conversations);
        Assert.Equal(("Sam", "Hello there", 1), (row.Person.Name, row.Text, row.Unread));
        MessageRow message = Assert.Single((await portal.Conversation(leeBrowser, sam)).Messages);
        Assert.Equal(("Hello\nthere", false), (message.Text, message.Mine));
        await leeBrowser.Do($"{portal.Url}/_portal/messages/with/{sam}/read");
        Assert.Equal(0, (await leeBrowser.Read<JsonElement>($"{portal.Url}/_portal/me")).GetProperty("messages").GetInt32());

        // Nobody else sees it, an administrator neither, and only its sender deletes it.
        Assert.Empty((await portal.Conversation(kim, sam)).Messages);
        Assert.Empty((await portal.Conversation(admin, sam)).Messages);
        Assert.Empty((await kim.Read<MessagesView>($"{portal.Url}/_portal/messages")).Conversations);
        foreach (Browser other in new[] { leeBrowser, kim, admin })
        {
            Assert.Contains("Only the sender", (await other.Delete($"{portal.Url}/_portal/messages/{message.Id}")).Message);
        }

        foreach (Browser other in new[] { samBrowser, kim, admin })
        {
            Assert.Contains("you received", (await other.Post($"{portal.Url}/_portal/messages/{message.Id}/report")).Message);
        }

        Assert.False((await samBrowser.Delete($"{portal.Url}/_portal/messages/{message.Id}")).IsError);
        Assert.Empty((await portal.Conversation(leeBrowser, sam)).Messages);

        // Nothing is sent to oneself, to nobody, or without anything to say, and there is a length.
        Assert.Contains("cannot be messaged", (await portal.Write(samBrowser, sam, "me")).Message);
        Assert.Contains("cannot be messaged", (await portal.Write(samBrowser, "nobody", "you")).Message);
        Assert.Contains("Write something", (await portal.Write(samBrowser, lee, "   ")).Message);
        Assert.Contains("at most", (await portal.Write(samBrowser, lee, new string('a', 8001))).Message);

        // Another site cannot send in a visitor's name.
        using HttpRequestMessage forged = new(HttpMethod.Post, $"{portal.Url}/_portal/messages/with/{lee}") { Content = JsonContent.Create(new SendMessageRequest { Text = "forged" }) };
        forged.Headers.Add("Origin", "http://evil.test");
        forged.Headers.Add("X-Portal", "1");
        Assert.Equal(HttpStatusCode.BadRequest, (await samBrowser.Send(forged)).Status);
        Assert.Empty((await portal.Conversation(leeBrowser, sam)).Messages);
    }

    [Fact]
    public async Task VisitorsAndLocalAdminReachNoMessagesOrNotices()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser visitor = portal.Browser();
        using Browser local = portal.Local();
        (string Method, string Path)[] routes = [.. portal.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText is { } route && (route.StartsWith("/_portal/messages", StringComparison.Ordinal) || route.StartsWith("/_portal/notices", StringComparison.Ordinal)
                || route.StartsWith("/_portal/account", StringComparison.Ordinal) || route == "/_portal/screen"))
            .SelectMany(endpoint => endpoint.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods, (endpoint, method) => (method, endpoint.RoutePattern.RawText!))];
        Assert.True(routes.Length > 30, routes.Length.ToString());

        foreach ((string method, string route) in routes)
        {
            string path = route.Replace("{id:long}", "1").Replace("{id}", "x");
            using HttpRequestMessage request = new(new HttpMethod(method), $"{portal.Url}{path}");
            request.Headers.Add("Origin", portal.Url);
            request.Headers.Add("X-Portal", "1");
            if (method == "POST")
            {
                request.Content = JsonContent.Create(new { });
            }

            Assert.True((await visitor.Send(request)).Status == HttpStatusCode.Unauthorized, $"{method} {path}");

            // The local port serves only the home and administration.
            using HttpRequestMessage here = new(new HttpMethod(method), $"http://localhost:{portal.Config.LocalPort}{path}");
            (HttpStatusCode status, string body, _) = await local.Send(here);
            Assert.True(status == HttpStatusCode.Forbidden, $"{method} {path}: {status} {body}");
        }
    }

    [Fact]
    public async Task PeopleArePickedByNameAloneAndThoseNotToBeWrittenToAreLeftOut()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        (string sam, Browser samBrowser) = await portal.Person("Sam");
        using Browser first = samBrowser;
        string lee = await portal.Account("secret.address@example.test", "Lee Zed");
        string ann = await portal.Account("ann@example.test", "Ann");
        string off = await portal.Account("off@example.test", "Off");
        await portal.Services.GetRequiredService<IUserStore>().Add(new User { Id = "unconfirmed", Email = "new@example.test", Name = "New One", PasswordHash = "x", IsUnconfirmed = true });
        await admin.Do($"{portal.Url}/_portal/admin/users/{off}/disable");

        string people = $"{portal.Url}/_portal/messages/people";
        // The administrator has no name yet, so there is nothing to pick them by.
        Assert.Equal(["Ann", "Lee Zed"], (await samBrowser.Read<IReadOnlyList<MessagePerson>>(people)).Select(person => person.Name));
        Assert.Equal("Lee Zed", Assert.Single(await samBrowser.Read<IReadOnlyList<MessagePerson>>($"{people}?query=zED")).Name);
        foreach (string query in new[] { "secret", "example.test", "new", "off", "sam", "%", "_" })
        {
            Assert.DoesNotContain(await samBrowser.Read<IReadOnlyList<MessagePerson>>($"{people}?query={Uri.EscapeDataString(query)}"), person => person.Id == lee || person.Id == off || person.Id == sam || person.Id == "unconfirmed");
        }

        Assert.DoesNotContain("@", (await samBrowser.Call(people)).Body);

        // Contacts come first.
        await samBrowser.Do($"{portal.Url}/_portal/messages/contacts/{lee}");
        MessagePerson top = (await samBrowser.Read<IReadOnlyList<MessagePerson>>(people))[0];
        Assert.Equal((lee, true), (top.Id, top.IsContact));
        Assert.Equal(lee, Assert.Single((await samBrowser.Read<MessagesView>($"{portal.Url}/_portal/messages")).Contacts).Id);

        Assert.Contains("cannot be messaged", (await portal.Write(samBrowser, off, "hello")).Message);
        Assert.Contains("cannot be messaged", (await portal.Write(samBrowser, "unconfirmed", "hello")).Message);
        Assert.Contains("no such account", (await samBrowser.Post($"{portal.Url}/_portal/messages/contacts/unconfirmed")).Message);
        Assert.False((await portal.Write(samBrowser, ann, "hello")).IsError);
    }

    [Fact]
    public async Task ABlockedAccountCannotSendUntilUnblocked()
    {
        await using TestPortal portal = await TestPortal.Start();
        (string sam, Browser samBrowser) = await portal.Person("Sam");
        (string lee, Browser leeBrowser) = await portal.Person("Lee");
        using Browser first = samBrowser, second = leeBrowser;
        Assert.False((await portal.Write(samBrowser, lee, "one")).IsError);

        await leeBrowser.Do($"{portal.Url}/_portal/messages/blocks/{sam}");

        Assert.Contains("cannot be messaged", (await portal.Write(samBrowser, lee, "two")).Message);
        Assert.Contains("Unblock", (await portal.Write(leeBrowser, sam, "two")).Message);
        Assert.False((await portal.Conversation(samBrowser, lee)).CanSend);
        Assert.DoesNotContain(await leeBrowser.Read<IReadOnlyList<MessagePerson>>($"{portal.Url}/_portal/messages/people"), person => person.Id == sam);
        Assert.Equal(0, (await leeBrowser.Read<JsonElement>($"{portal.Url}/_portal/me")).GetProperty("messages").GetInt32());

        // Only the one who blocked takes it back.
        await samBrowser.Delete($"{portal.Url}/_portal/messages/blocks/{lee}");
        Assert.Contains("cannot be messaged", (await portal.Write(samBrowser, lee, "two")).Message);
        await leeBrowser.Delete($"{portal.Url}/_portal/messages/blocks/{sam}");
        Assert.False((await portal.Write(samBrowser, lee, "two")).IsError);
    }

    [Fact]
    public async Task FilesGoOnlyToThoseWhoWroteBackAndExpireAfterAWeek()
    {
        FakeTime time = new();
        await using TestPortal portal = await TestPortal.Start(time);
        using Browser admin = await portal.Admin();
        (string sam, Browser samBrowser) = await portal.Person("Sam");
        (string lee, Browser leeBrowser) = await portal.Person("Lee");
        (string kim, Browser kimBrowser) = await portal.Person("Kim");
        using Browser first = samBrowser, second = leeBrowser, third = kimBrowser;

        Assert.Contains("write back", (await portal.Upload(samBrowser, lee, "a.txt", 10)).Body);
        Assert.False((await portal.Write(samBrowser, lee, "hello")).IsError);
        Assert.False((await portal.Conversation(samBrowser, lee)).CanAttach);
        Assert.False((await portal.Write(leeBrowser, sam, "hi")).IsError);
        Assert.True((await portal.Conversation(samBrowser, lee)).CanAttach);
        Assert.Equal(HttpStatusCode.BadRequest, (await portal.Upload(samBrowser, lee, "a.txt", 10, own: false)).Status);
        Assert.Contains("empty", (await portal.Upload(samBrowser, lee, "a.txt", 0)).Body);

        // Saving the sender as a contact is enough as well.
        Assert.False((await portal.Write(samBrowser, kim, "hello")).IsError);
        await kimBrowser.Do($"{portal.Url}/_portal/messages/contacts/{sam}");
        await portal.Attach(samBrowser, kim);

        // One taken off before sending goes at once, and only its uploader takes it off.
        string dropped = await portal.Attach(samBrowser, lee);
        await leeBrowser.Delete($"{portal.Url}/_portal/messages/files/{dropped}");
        Assert.True(File.Exists(portal.Stored(dropped)));
        Assert.Equal(HttpStatusCode.BadRequest, (await leeBrowser.Call($"{portal.Url}/_portal/messages/files/{dropped}")).Status);
        await samBrowser.Delete($"{portal.Url}/_portal/messages/files/{dropped}");
        Assert.False(File.Exists(portal.Stored(dropped)));
        Assert.Contains("no longer there", (await portal.Write(samBrowser, lee, "see", dropped)).Message);

        string file = await portal.Attach(samBrowser, lee, "../../etc/pass\rwd.html", 1000);
        // Nobody else can send it.
        Assert.Contains("no longer there", (await portal.Write(leeBrowser, sam, "mine now", file)).Message);
        Assert.False((await portal.Write(samBrowser, lee, string.Empty, file)).IsError);
        MessageFileRow shown = Assert.Single((await portal.Conversation(leeBrowser, sam)).Messages[^1].Files);
        Assert.Equal(("passwd.html", 1000L, false), (shown.Name, shown.Size, shown.Expired));
        using HttpResponseMessage download = await leeBrowser.Http.GetAsync($"{portal.Url}/_portal/messages/files/{file}");
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("application/octet-stream", download.Content.Headers.ContentType?.MediaType);
        Assert.Contains("sandbox", download.Headers.TryGetValues("Content-Security-Policy", out IEnumerable<string>? policy) ? string.Join(' ', policy) : string.Empty);
        Assert.Equal(1000, (await download.Content.ReadAsByteArrayAsync()).Length);

        // A download that broke off goes on from there, as long as the file is the same.
        foreach ((string tag, HttpStatusCode answered, int rest) in new[] { (download.Headers.ETag!.Tag, HttpStatusCode.PartialContent, 400), ("\"other\"", HttpStatusCode.OK, 1000) })
        {
            using HttpRequestMessage resuming = new(HttpMethod.Get, $"{portal.Url}/_portal/messages/files/{file}");
            resuming.Headers.Range = new RangeHeaderValue(600, null);
            resuming.Headers.IfRange = new RangeConditionHeaderValue(tag);
            using HttpResponseMessage resumed = await leeBrowser.Http.SendAsync(resuming);
            Assert.Equal((answered, rest), (resumed.StatusCode, (await resumed.Content.ReadAsByteArrayAsync()).Length));
        }

        foreach (Browser other in new[] { kimBrowser, admin })
        {
            Assert.Contains("no such file", (await other.Call($"{portal.Url}/_portal/messages/files/{file}")).Body);
        }

        // Deleting the message takes its file with it.
        string second2 = await portal.Attach(samBrowser, lee);
        Assert.False((await portal.Write(samBrowser, lee, "and this", second2)).IsError);
        await samBrowser.Delete($"{portal.Url}/_portal/messages/{(await portal.Conversation(samBrowser, lee)).Messages[^1].Id}");
        Assert.False(File.Exists(portal.Stored(second2)));

        time.Advance(TimeSpan.FromDays(7));
        Assert.Contains("expired", (await leeBrowser.Call($"{portal.Url}/_portal/messages/files/{file}")).Body);
        await portal.Services.GetRequiredService<IMessageCleanup>().Run();
        Assert.False(File.Exists(portal.Stored(file)));
        MessageRow left = (await portal.Conversation(leeBrowser, sam)).Messages[^1];
        Assert.True(Assert.Single(left.Files).Expired);
    }

    [Fact]
    public async Task ALargeFileIsSentInPartsAndCountedOnceWhole()
    {
        await using TestPortal portal = await TestPortal.Start();
        (string sam, Browser samBrowser) = await portal.Person("Sam");
        (string lee, Browser leeBrowser) = await portal.Person("Lee");
        using Browser first = samBrowser, second = leeBrowser;
        Assert.False((await portal.Write(samBrowser, lee, "hello")).IsError);

        Assert.Contains("write back", (await portal.Part(samBrowser, lee, 0, 5, [1, 2, 3])).Body);
        Assert.False((await portal.Write(leeBrowser, sam, "hi")).IsError);
        Assert.Contains("too large", (await portal.Part(samBrowser, lee, 0, 2000L * 1024 * 1024, [1])).Body);
        Assert.Equal("""{"received":3}""", (await portal.Part(samBrowser, lee, 0, 5, [1, 2, 3])).Body);
        Assert.Equal("""{"received":3}""", (await portal.Part(samBrowser, lee, 4, 5, [5])).Body);
        (HttpStatusCode status, string body) = await portal.Part(samBrowser, lee, 3, 5, [4, 5]);

        Assert.True(status == HttpStatusCode.OK, body);
        MessageFileRow file = JsonSerializer.Deserialize<MessageFileRow>(body, JsonSerializerOptions.Web)!;
        Assert.Equal(("big.bin", 5L), (file.Name, file.Size));
        Assert.Equal([1, 2, 3, 4, 5], await File.ReadAllBytesAsync(portal.Stored(file.Id)));
        Assert.Equal(5, await portal.Services.GetRequiredService<IDatabase>().Scalar<long>("SELECT SUM(size) FROM message_uploads", [], CancellationToken.None));
        Assert.Empty(Directory.EnumerateFiles(portal.Services.GetRequiredService<IMessageFiles>().Parts()));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(portal.Stored(file.Id)));
    }

    [Fact]
    public async Task FileLimitsCountByAccountAndByAddressAndDoNotHoldAdministrators()
    {
        FakeTime time = new();
        await using TestPortal portal = await TestPortal.Start(time);
        using Browser admin = await portal.Admin();
        await admin.Do($"{portal.Url}/_portal/admin/messaging", new MessagingSettingsView { FileDayMegabytes = 2, FileWeekMegabytes = 3, FileMegabytes = 1, StrangersADay = 10 });
        (string sam, Browser samBrowser) = await portal.Person("Sam");
        (string lee, Browser leeBrowser) = await portal.Person("Lee");
        using Browser first = samBrowser, second = leeBrowser;
        await portal.Write(samBrowser, lee, "hello");
        await portal.Write(leeBrowser, sam, "hi");
        int megabyte = 1024 * 1024;

        (HttpStatusCode status, string body) = await portal.Upload(samBrowser, lee, "big", megabyte + 1, "203.0.113.1");
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, status);
        string sent = await portal.Attach(samBrowser, lee, bytes: megabyte, address: "203.0.113.1");
        await portal.Attach(samBrowser, lee, bytes: megabyte, address: "203.0.113.2");

        // The account's day is used up, from wherever it asks, and removing gives nothing back.
        await samBrowser.Delete($"{portal.Url}/_portal/messages/files/{sent}");
        Assert.Contains("2 MB of files a day", (await portal.Upload(samBrowser, lee, "more", 10, "203.0.113.3")).Body);

        // So is the address's, whoever asks from it.
        await portal.Attach(leeBrowser, sam, bytes: megabyte, address: "203.0.113.1");
        Assert.Contains("a day", (await portal.Upload(leeBrowser, sam, "more", 10, "203.0.113.1")).Body);
        await portal.Attach(leeBrowser, sam, address: "203.0.113.4");

        time.Advance(TimeSpan.FromDays(1) + TimeSpan.FromMinutes(1));
        await portal.Attach(samBrowser, lee, bytes: megabyte, address: "203.0.113.3");
        Assert.Contains("3 MB of files a week", (await portal.Upload(samBrowser, lee, "more", 10, "203.0.113.3")).Body);

        // Administrators have none, nor a size.
        string boss = (await admin.Read<MeView>($"{portal.Url}/_portal/viewer")).Id;
        await portal.Write(admin, sam, "hello");
        await portal.Write(samBrowser, boss, "hi");
        for (int count = 0; count < 3; count++)
        {
            await portal.Attach(admin, sam, bytes: 3 * megabyte, address: "203.0.113.1");
        }

        // What is kept of addresses is their hash, and for a week.
        IDatabase database = portal.Services.GetRequiredService<IDatabase>();
        Assert.Empty(await database.Query("SELECT address FROM message_uploads WHERE address LIKE '%.%'", row => row.GetString(0)));
        time.Advance(TimeSpan.FromDays(7));
        await portal.Services.GetRequiredService<IMessageCleanup>().Run();
        Assert.Equal(0, await database.Scalar<long>("SELECT COUNT(*) FROM message_uploads"));
    }

    [Fact]
    public async Task OnlySoManyNewPeopleCanBeMessagedInADay()
    {
        FakeTime time = new();
        await using TestPortal portal = await TestPortal.Start(time);
        using Browser admin = await portal.Admin();
        await admin.Do($"{portal.Url}/_portal/admin/messaging", new MessagingSettingsView { StrangersADay = 2 });
        (string sam, Browser samBrowser) = await portal.Person("Sam");
        using Browser first = samBrowser;
        List<string> others = [];
        foreach (string name in new[] { "One", "Two", "Three", "Four" })
        {
            others.Add(await portal.Account($"{name}@example.test", name));
        }

        Assert.False((await portal.Write(samBrowser, others[0], "hello")).IsError);
        Assert.False((await portal.Write(samBrowser, others[1], "hello")).IsError);
        Assert.Contains("too many new people", (await portal.Write(samBrowser, others[2], "hello")).Message);
        Assert.False((await portal.Write(samBrowser, others[0], "again")).IsError);

        // Deleting what was sent gives nothing back.
        foreach (MessageRow message in (await portal.Conversation(samBrowser, others[0])).Messages)
        {
            await samBrowser.Delete($"{portal.Url}/_portal/messages/{message.Id}");
        }

        Assert.Contains("too many new people", (await portal.Write(samBrowser, others[2], "hello")).Message);

        // Someone who wrote to the sender, or saved them, is no stranger.
        using Browser three = await portal.SignedIn("three@example.test");
        await three.Do($"{portal.Url}/_portal/messages/contacts/{sam}");
        Assert.False((await portal.Write(samBrowser, others[2], "hello")).IsError);

        foreach (string other in others)
        {
            Assert.False((await portal.Write(admin, other, "from an administrator")).IsError);
        }

        time.Advance(TimeSpan.FromDays(1) + TimeSpan.FromMinutes(1));
        Assert.False((await portal.Write(samBrowser, others[3], "hello")).IsError);

        // It can be turned off.
        await admin.Do($"{portal.Url}/_portal/admin/messaging", new MessagingSettingsView { StrangersADay = 0 });
        Assert.False((await portal.Write(samBrowser, await portal.Account("five@example.test", "Five"), "hello")).IsError);
    }

    [Fact]
    public async Task AReportKeepsACopyUntilSettledForAMonthAtMost()
    {
        FakeTime time = new();
        await using TestPortal portal = await TestPortal.Start(time);
        using Browser admin = await portal.Admin();
        (string sam, Browser samBrowser) = await portal.Person("Sam");
        (string lee, Browser leeBrowser) = await portal.Person("Lee");
        using Browser first = samBrowser, second = leeBrowser;
        string reports = $"{portal.Url}/_portal/admin/reports";
        await portal.Write(samBrowser, lee, "private words");
        await portal.Write(leeBrowser, sam, "hi");
        string file = await portal.Attach(samBrowser, lee);
        await portal.Write(samBrowser, lee, "something nasty", file);
        long nasty = (await portal.Conversation(leeBrowser, sam)).Messages[^1].Id;

        await leeBrowser.Do($"{portal.Url}/_portal/messages/{nasty}/report");
        Assert.Contains("already", (await leeBrowser.Post($"{portal.Url}/_portal/messages/{nasty}/report")).Message);
        Assert.True((await portal.Conversation(leeBrowser, sam)).Messages[^1].Reported);
        Assert.Equal(1, (await admin.Read<MeView>($"{portal.Url}/_portal/viewer")).Reports);
        Assert.Equal(HttpStatusCode.Forbidden, (await samBrowser.Call(reports)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await leeBrowser.Call($"{reports}/1/files/{file}")).Status);

        // The sender taking it back, and even going, leaves the copy.
        await samBrowser.Delete($"{portal.Url}/_portal/messages/{nasty}");
        ReportRow report = Assert.Single(await admin.Read<IReadOnlyList<ReportRow>>(reports));
        Assert.Equal(("Sam", "Lee", "something nasty"), (report.Sender, report.Reporter, report.Text));
        Assert.DoesNotContain("private words", (await admin.Call(reports)).Body);
        await samBrowser.Do($"{portal.Url}/_portal/account/delete", new DeleteAccountRequest { Password = portal.Password, WithContent = true });
        report = Assert.Single(await admin.Read<IReadOnlyList<ReportRow>>(reports));
        Assert.Equal(("Deleted User", null, "something nasty"), (report.Sender, report.SenderId, report.Text));
        Assert.Equal(HttpStatusCode.OK, (await admin.Call($"{reports}/{report.Id}/files/{file}")).Status);

        await admin.Do($"{reports}/{report.Id}/settle");
        Assert.Empty(await admin.Read<IReadOnlyList<ReportRow>>(reports));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Call($"{reports}/{report.Id}/files/{file}")).Status);

        // One nobody settles goes after 30 days.
        (string kim, Browser kimBrowser) = await portal.Person("Kim");
        using Browser third = kimBrowser;
        await portal.Write(kimBrowser, lee, "again");
        await leeBrowser.Do($"{portal.Url}/_portal/messages/{(await portal.Conversation(leeBrowser, kim)).Messages[^1].Id}/report");
        time.Advance(TimeSpan.FromDays(31));
        await portal.Services.GetRequiredService<IMessageCleanup>().Run();
        Assert.Equal(0, await portal.Services.GetRequiredService<IDatabase>().Scalar<long>("SELECT COUNT(*) FROM message_reports"));
    }

    [Fact]
    public async Task ABrowserIsToldOfNewMessagesUntilItsSignInEnds()
    {
        List<(string Endpoint, string Payload)> sent = [];
        SemaphoreSlim arrived = new(0);
        Mock<IPushSender> sender = new();
        sender.Setup(s => s.CreateKey()).Returns("key");
        sender.Setup(s => s.PublicKey("key")).Returns("public");
        sender
            .Setup(s => s.Send(It.IsAny<PushSubscription>(), It.IsAny<ReadOnlyMemory<byte>>(), "key", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((PushSubscription to, ReadOnlyMemory<byte> payload, string _, string _, CancellationToken _) =>
            {
                sent.Add((to.Endpoint, Encoding.UTF8.GetString(payload.Span)));
                arrived.Release();
                return Task.FromResult(false);
            });
        await using TestPortal portal = await TestPortal.Start(also: services => services.AddSingleton(sender.Object));
        (string sam, Browser samBrowser) = await portal.Person("Sam");
        (string lee, Browser leeBrowser) = await portal.Person("Lee");
        using Browser first = samBrowser, second = leeBrowser;
        string push = $"{portal.Url}/_portal/notices/push";
        PushRequest browser = new() { Endpoint = "https://push.example.test/abc", P256dh = new string('A', 87), Auth = new string('A', 22) };
        Assert.Equal("public", (await leeBrowser.Read<PushKeyView>(push)).Key);

        foreach (PushRequest bad in new[]
        {
            browser with { Endpoint = "http://push.example.test/abc" }, browser with { Endpoint = "https://push.example.test:8443/abc" },
            browser with { Endpoint = "not an address" }, browser with { P256dh = "short" }, browser with { Auth = "!!!" },
        })
        {
            Assert.Contains("not a push subscription", (await leeBrowser.Post(push, bad)).Message);
        }

        await leeBrowser.Do(push, browser);
        Assert.Contains("true", (await leeBrowser.Call($"{push}/state", browser)).Body);
        Assert.Contains("false", (await samBrowser.Call($"{push}/state", browser)).Body);
        await samBrowser.Post($"{push}/off", browser);
        await portal.Write(samBrowser, lee, "secret words");
        Assert.True(await arrived.WaitAsync(TimeSpan.FromSeconds(10)));
        (string endpoint, string payload) = Assert.Single(sent);
        Assert.Equal(browser.Endpoint, endpoint);
        Assert.Contains("Sam", payload);
        Assert.DoesNotContain("secret words", payload);
        Assert.Contains($"\"tag\":\"message:{sam}\"", payload);

        // Nothing sounds for a conversation that is open.
        await leeBrowser.Do($"{portal.Url}/_portal/screen", new ScreenRequest { Tab = "tab", Things = [$"message:{sam}"] });
        await portal.Write(samBrowser, lee, "read as it comes");
        Assert.False(await arrived.WaitAsync(TimeSpan.FromSeconds(1)));

        // Signing out ends it: in again, the browser is not told until it asks to be.
        await leeBrowser.Delete($"{portal.Url}/_portal/session");
        Assert.Equal(0, await portal.Services.GetRequiredService<IDatabase>().Scalar<long>("SELECT COUNT(*) FROM push_subscriptions"));
        using Browser again = await portal.SignedIn("lee@example.test");
        Assert.Contains("false", (await again.Call($"{push}/state", browser)).Body);
        await again.Do(push, browser);
        await again.Do($"{portal.Url}/_portal/session/everywhere");
        Assert.Equal(0, await portal.Services.GetRequiredService<IDatabase>().Scalar<long>("SELECT COUNT(*) FROM push_subscriptions"));
    }
}
