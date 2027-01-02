namespace Markwardt.Portal.Tests.Integration;

/// <summary>
/// Downloading what is held of an account, deleting it, and the Privacy and Terms pages that say so.
/// </summary>
public sealed class AccountDataTests
{
    [Fact]
    public async Task ADownloadHoldsOnesOwnAndWhatModulesHoldAndNobodyElses()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        (string sam, Browser samBrowser) = await portal.Person("Sam");
        (string lee, Browser leeBrowser) = await portal.Person("Lee");
        (string kim, Browser kimBrowser) = await portal.Person("Kim");
        using Browser first = samBrowser, second = leeBrowser, third = kimBrowser;
        await portal.Write(samBrowser, lee, "from sam");
        await portal.Write(leeBrowser, sam, "from lee");
        string file = await portal.Attach(samBrowser, lee, "mine.txt", 7);
        await portal.Write(samBrowser, lee, "with a file", file);
        await portal.Write(kimBrowser, lee, "from kim to lee");
        await samBrowser.Do($"{portal.Url}/_portal/messages/contacts/{lee}");
        INoticeStore notices = portal.Services.GetRequiredService<INoticeStore>();
        await notices.Add(new() { UserId = sam, Module = "dev", Kind = "needs", Thing = "change:1", Title = "A notice of sam's", Text = "x", Path = "changes/1" });
        await notices.Choose(sam, "dev", "activity", true);

        using HttpResponseMessage response = await samBrowser.Http.GetAsync($"{portal.Url}/_portal/account/data");
        Assert.Equal("application/zip", response.Content.Headers.ContentType?.MediaType);
        using ZipArchive zip = new(new MemoryStream(await response.Content.ReadAsByteArrayAsync()));
        string Text(string name)
        {
            using StreamReader reader = new(zip.GetEntry(name)!.Open());
            return reader.ReadToEnd();
        }

        Assert.Contains("sam@example.test", Text("account.json"));
        Assert.Contains("from sam", Text("messages.json"));
        Assert.Contains("A notice of sam", Text("notices.json"));
        Assert.Contains("activity", Text("notice-preferences.json"));
        Assert.Contains("from lee", Text("messages.json"));
        Assert.Contains("Lee", Text("contacts.json"));
        Assert.Equal(7, zip.GetEntry($"files/{file}/mine.txt")!.Length);
        Assert.Equal($"kept of {sam}", Text("modules/fixture/kept.txt"));
        string everything = string.Concat(zip.Entries.Where(entry => entry.Name.EndsWith(".json", StringComparison.Ordinal)).Select(entry => Text(entry.FullName)));
        Assert.DoesNotContain("from kim", everything);
        Assert.DoesNotContain("lee@example.test", everything);
        Assert.DoesNotContain("password", everything, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("address", everything, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Matches(@"^my-data-\d{4}-\d{2}-\d{2}\.zip$", response.Content.Headers.ContentDisposition?.FileName);
        Assert.False(Directory.Exists(Path.Combine(portal.Config.DataFolder, "exports")));
    }

    [Fact]
    public async Task ADownloadThatFailsOnceBegunIsCutOffAndOnlyOneIsMadeAtATime()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        (string sam, Browser samBrowser) = await portal.Person("Sam");
        (string lee, Browser leeBrowser) = await portal.Person("Lee");
        using Browser first = samBrowser, second = leeBrowser;
        await portal.Write(samBrowser, lee, "from sam");
        await portal.Write(leeBrowser, sam, "from lee");
        string file = await portal.Attach(samBrowser, lee, "mine.txt", 7);
        await portal.Write(samBrowser, lee, "with a file", file);
        string address = $"{portal.Url}/_portal/account/data";
        IDataExport export = portal.Services.GetRequiredService<IDataExport>();

        // Refused properly while another is under way, and nothing of it is begun.
        TaskCompletionSource going = new();
        TaskCompletionSource begun = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Mock<Stream> slow = new();
        slow.SetupGet(stream => stream.CanWrite).Returns(true);
        slow.Setup(stream => stream.WriteAsync(It.IsAny<ReadOnlyMemory<byte>>(), It.IsAny<CancellationToken>())).Returns(() =>
        {
            begun.TrySetResult();
            return new ValueTask(going.Task);
        });
        Task writing = export.Write(sam, () => slow.Object);
        await begun.Task.WaitAsync(TimeSpan.FromSeconds(30));
        (HttpStatusCode status, string body) = await samBrowser.Call(address);
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains("already being made", body);
        Assert.Equal(HttpStatusCode.OK, (await leeBrowser.Call(address)).Status);
        going.SetResult();
        await writing;
        slow.Verify(stream => stream.Write(It.IsAny<byte[]>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never);

        File.SetUnixFileMode(portal.Stored(file), UnixFileMode.None);
        await Assert.ThrowsAsync<HttpRequestException>(() => samBrowser.Http.GetByteArrayAsync(address));

        // What was sent has no end that makes it a zip, and the next one can be made.
        using MemoryStream cut = new();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => export.Write(sam, () => cut));
        Assert.True(cut.Length > 0);
        Assert.Throws<InvalidDataException>(() => new ZipArchive(new MemoryStream(cut.ToArray())));
        File.SetUnixFileMode(portal.Stored(file), UnixFileMode.UserRead | UnixFileMode.UserWrite);
        Assert.Equal(HttpStatusCode.OK, (await samBrowser.Call(address)).Status);
        await Assert.ThrowsAsync<PortalException>(() => export.Write("nobody", () => throw new InvalidOperationException("Begun.")));
    }

    [Fact]
    public async Task DeletingAnAccountKeepsWhatItWroteUnlessAskedNotTo()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        await portal.SetUpMail();
        (string sam, Browser samBrowser) = await portal.Person("Sam");
        (string lee, Browser leeBrowser) = await portal.Person("Lee");
        (string kim, Browser kimBrowser) = await portal.Person("Kim");
        using Browser first = samBrowser, second = leeBrowser, third = kimBrowser;
        IDatabase database = portal.Services.GetRequiredService<IDatabase>();
        string data = portal.Services.GetRequiredService<IAppFolders>().Data("fixture");
        foreach ((string id, Browser browser) in new[] { (sam, samBrowser), (kim, kimBrowser) })
        {
            await portal.Write(browser, lee, $"words of {id}");
            await portal.Write(leeBrowser, id, "reply");
            await portal.Write(browser, lee, string.Empty, await portal.Attach(browser, lee));
            await browser.Do($"{portal.Url}/_portal/messages/contacts/{lee}");
            await leeBrowser.Do($"{portal.Url}/_portal/messages/blocks/{id}");
            await browser.Do($"{portal.Url}/_portal/notices/push", new PushRequest { Endpoint = $"https://push.example.test/{id}", P256dh = new string('A', 87), Auth = new string('A', 22) });
        }

        await portal.Services.GetRequiredService<IMailService>().Queue(new OutgoingMail { To = "sam@example.test", Subject = "to sam", Text = "x" });
        IReadOnlyList<string> samFiles = await database.Query("SELECT id FROM message_files WHERE user_id = $id", row => row.GetString(0), [("$id", sam)]);
        IReadOnlyList<string> kimFiles = await database.Query("SELECT id FROM message_files WHERE user_id = $id", row => row.GetString(0), [("$id", kim)]);
        Assert.Contains($"keeps something of {sam}", Assert.Single((await samBrowser.Read<DeletionView>($"{portal.Url}/_portal/account/deletion")).Warnings));
        Assert.Contains("wrong", (await samBrowser.Post($"{portal.Url}/_portal/account/delete", new DeleteAccountRequest { Password = "a wrong password" })).Message);

        await samBrowser.Do($"{portal.Url}/_portal/account/delete", new DeleteAccountRequest { Password = portal.Password });

        Assert.Equal(HttpStatusCode.Unauthorized, (await samBrowser.Call($"{portal.Url}/_portal/messages")).Status);
        ConversationView kept = await portal.Conversation(leeBrowser, sam);
        Assert.Equal(("Deleted User", true, false), (kept.Person.Name, kept.Person.IsDeleted, kept.CanSend));
        Assert.Contains(kept.Messages, message => message.Text == $"words of {sam}");
        Assert.All(samFiles, file => Assert.True(File.Exists(portal.Stored(file))));
        foreach (string table in new[] { "message_contacts", "message_blocks", "message_written", "message_strangers", "message_uploads", "push_subscriptions", "sessions", "notices", "notice_choices" })
        {
            string column = table is "message_contacts" or "message_blocks" or "message_written" or "message_strangers" ? "user_id = $id OR other_id = $id" : "user_id = $id";
            Assert.Equal(0, await database.Scalar<long>($"SELECT COUNT(*) FROM {table} WHERE {column}", [("$id", sam)]));
        }

        Assert.Equal(0, await database.Scalar<long>("SELECT COUNT(*) FROM mail WHERE recipient = 'sam@example.test'"));
        Assert.Contains($"{sam} False", await File.ReadAllTextAsync(Path.Combine(data, "deleted")));

        // An administrator deletes for someone, with what they wrote.
        await admin.Do($"{portal.Url}/_portal/admin/users/{kim}/delete", new DeleteAccountRequest { WithContent = true });
        Assert.DoesNotContain((await portal.Conversation(leeBrowser, kim)).Messages, message => !message.Mine);
        Assert.All(kimFiles, file => Assert.False(File.Exists(portal.Stored(file))));
        Assert.Contains($"{kim} True", await File.ReadAllTextAsync(Path.Combine(data, "deleted")));
        Assert.Equal([(sam, false), (kim, true)], (await portal.Services.GetRequiredService<IDeletionList>().All()).Select(record => (record.UserId, record.WithContent)));

        // Once neither side is there, nothing of a conversation is.
        await admin.Do($"{portal.Url}/_portal/admin/users/{lee}/delete", new DeleteAccountRequest());
        Assert.Equal(0, await database.Scalar<long>("SELECT COUNT(*) FROM messages WHERE sender_id = $id AND recipient_id = $lee", [("$id", sam), ("$lee", lee)]));
        Assert.Equal(0, await database.Scalar<long>("SELECT COUNT(*) FROM messages WHERE recipient_id = $id AND sender_id = $lee", [("$id", sam), ("$lee", lee)]));
    }

    [Fact]
    public async Task AModuleThatWasNotRunningHearsOfADeletionWhenItStarts()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        string sam = await portal.Account("sam@example.test", "Sam");
        string data = portal.Services.GetRequiredService<IAppFolders>().Data("fixture");
        await admin.Do($"{portal.Url}/_portal/admin/modules/fixture/disable");

        await admin.Do($"{portal.Url}/_portal/admin/users/{sam}/delete", new DeleteAccountRequest { WithContent = true });
        Assert.False(File.Exists(Path.Combine(data, "deleted")));

        await admin.Do($"{portal.Url}/_portal/admin/modules/fixture/enable");
        Assert.Equal($"{sam} True\n", await File.ReadAllTextAsync(Path.Combine(data, "deleted")));
        await portal.Services.GetRequiredService<IModuleHost>().CatchUp();
        Assert.Equal($"{sam} True\n", await File.ReadAllTextAsync(Path.Combine(data, "deleted")));
    }

    [Fact]
    public async Task WhatARestoreBringsBackIsDeletedAgain()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        IDeletionList list = portal.Services.GetRequiredService<IDeletionList>();
        IUserStore users = portal.Services.GetRequiredService<IUserStore>();
        IDatabase database = portal.Services.GetRequiredService<IDatabase>();
        using TempFolder backups = new();
        await list.KeepCopy(backups.File(string.Empty));
        (string sam, Browser samBrowser) = await portal.Person("Sam");
        (string lee, Browser leeBrowser) = await portal.Person("Lee");
        using Browser first = samBrowser, second = leeBrowser;
        User before = (await users.Find(sam))!;

        await admin.Do($"{portal.Url}/_portal/admin/users/{sam}/delete", new DeleteAccountRequest { WithContent = true });
        Assert.Equal(sam, Assert.Single(await list.Read(backups.File(string.Empty))).UserId);

        // As a backup from before would: the account and its message are back, and the database's list is not.
        await database.Execute("DELETE FROM deletions");
        await users.Add(before);
        await database.Execute("INSERT INTO messages(sender_id, recipient_id, text, created) VALUES($sam, $lee, 'back again', 0)", [("$sam", sam), ("$lee", lee)]);
        await list.Merge(await list.Read(backups.File(string.Empty)));
        await portal.Services.GetRequiredService<IAccountDeletion>().Replay();

        Assert.Null(await users.Find(sam));
        Assert.Equal(0, await database.Scalar<long>("SELECT COUNT(*) FROM messages"));
        Assert.Equal(2, (await File.ReadAllLinesAsync(Path.Combine(portal.Services.GetRequiredService<IAppFolders>().Data("fixture"), "deleted"))).Length);
    }

    [Fact]
    public async Task AnyoneReadsThePrivacyAndTermsPagesAndOnlyAdministratorsChangeThem()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        using Browser visitor = portal.Browser();
        (string _, Browser samBrowser) = await portal.Person("Sam");
        using Browser first = samBrowser;

        Assert.Equal("/privacy", (await visitor.Get($"{portal.Url}/privacy")).Address.AbsolutePath);
        Assert.Equal("/terms", (await visitor.Get($"{portal.Url}/terms")).Address.AbsolutePath);
        LegalView privacy = await visitor.Read<LegalView>($"{portal.Url}/_portal/pages/privacy");
        Assert.Contains("portal.test", privacy.Text);
        Assert.Contains("AI providers", privacy.Text);
        Assert.Null(privacy.Contact);
        Assert.Contains("terms", (await visitor.Read<LegalView>($"{portal.Url}/_portal/pages/terms")).Text);

        string legal = $"{portal.Url}/_portal/admin/legal";
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.Call(legal)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await samBrowser.Call(legal, new LegalSettingsView { Privacy = "mine" })).Status);
        LegalSettingsView drafts = await admin.Read<LegalSettingsView>(legal);
        Assert.Contains("not an email", (await admin.Post(legal, drafts with { Contact = "nobody" })).Message);
        await admin.Do(legal, drafts with { Contact = "help@example.test", Terms = "New terms of {site}." });
        Assert.Equal(("New terms of portal.test.", "help@example.test"), (await visitor.Read<LegalView>($"{portal.Url}/_portal/pages/terms")) switch { var page => (page.Text, page.Contact) });

        // The draft itself is not kept, so that a later one takes its place.
        ISettingsStore settings = portal.Services.GetRequiredService<ISettingsStore>();
        Assert.Null(await settings.Get("legal.privacy"));
        await admin.Do(legal, drafts with { Terms = string.Empty });
        Assert.Null(await settings.Get("legal.terms"));
    }
}
