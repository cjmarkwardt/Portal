namespace Markwardt.Portal.Dev.Tests;

/// <summary>Changes go with the source: whoever may see it reads them, and only reads.</summary>
public sealed class SourceReadingTests
{
    private static readonly string theirs = "203.0.113.7";

    private static string Json<T>(T value)
        => JsonSerializer.Serialize(value, DevJson.Options);

    // A change with a discussion, and AI work and prompts whose text all holds "Secret".
    private static async Task<string> Worked(Rig rig)
    {
        string id = (await rig.Send("developer", new AddChange
        {
            ProductId = rig.ProductId,
            LineId = rig.LineId,
            Discussion = "The list does not sort.",
            Prompt = "Secretwork on the sorting.",
            Start = true,
        })).Id;
        await rig.Send("developer", new AddComment { ChangeId = id, Text = "Seen on the second page too." });
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Secretqueue afterwards.", Queue = true });
        await rig.Send("developer", new SavePrompt { ChangeId = id, Text = "Secretprepared for later." });
        return id;
    }

    private static Task<Done> Open(Rig rig, Visibility visibility, Source source = Source.Everyone)
        => rig.Send("owner", new SetProductAccess { ProductId = rig.ProductId, Visibility = visibility, Source = source });

    // Not signed in, and signed in without a role where the product does not take reports from anyone.
    [Theory]
    [InlineData(null, Visibility.Public)]
    [InlineData(null, Visibility.Open)]
    [InlineData("outsider", Visibility.Public)]
    public async Task WhoHasTheSourceAloneReadsChangesAndNothingOfTheAiWork(string? user, Visibility visibility)
    {
        await using Rig rig = await Rig.Create();
        string id = await Worked(rig);
        await Open(rig, visibility);

        ChangeView change = await rig.Send(user, new GetChange { ChangeId = id });

        Assert.Equal("The list does not sort.", change.Report);
        Assert.Equal("Seen on the second page too.", Assert.Single(change.Comments).Text);
        Assert.Equal(new[] { PermissionKeys.Download, PermissionKeys.SeeChanges, PermissionKeys.SeeFiles }.Order(), change.Can.Order());
        Assert.Empty(change.Thread);
        Assert.Empty(change.Prepared);
        Assert.Empty(change.Queued);
        Assert.Null(change.Pause);
        Assert.Null(change.Loop);
        Assert.Null(change.Activity);
        Assert.Null(change.Agent);
        Assert.Empty(change.Agents);
        Assert.Null(change.FailureReason);
        Assert.False(change.Summary.Unread);
        Assert.False(change.CanEditReport);
        Assert.False(change.CanSetMode);
        Assert.False(change.CanBanReporter);
        Assert.Equal((false, false, false), (change.Comments[0].CanEdit, change.Comments[0].CanDelete, change.Comments[0].CanBan));
        Assert.DoesNotContain("Secret", Json(change), StringComparison.Ordinal);

        ChangeList list = await rig.Send(user, new ListChanges { SuiteId = rig.SuiteId });
        Assert.Equal(id, Assert.Single(list.Changes).Id);
        Assert.DoesNotContain("Secret", Json(list), StringComparison.Ordinal);
        Assert.Empty((await rig.Send(user, new ListChanges { SuiteId = rig.SuiteId, Text = "Secretwork" })).Changes);
        Assert.Contains((await rig.Send(user, new Search { SuiteId = rig.SuiteId, Text = "sort" })).Results, result => result.Kind == "change");
        Assert.Empty((await rig.Send(user, new Search { SuiteId = rig.SuiteId, Text = "Secret" })).Results);
        await rig.Send(user, new GetChangedFiles { ChangeId = id });
        await rig.Send(user, new GetFileDiff { ChangeId = id, Path = "a.cs" });
        ResolvedAddress found = await rig.Send(user, new ResolveAddress { Path = change.Summary.Address });
        Assert.Equal((AddressKind.Change, id), (found.Kind, found.Id));
        Assert.Equal(id, (await rig.Send(user, new ResolveAddress { Path = $"_/changes/{id}" })).Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("outsider")]
    public async Task WhoHasTheSourceAloneWritesNothing(string? user)
    {
        await using Rig rig = await Rig.Create();
        string id = await Worked(rig);
        await Open(rig, Visibility.Public);
        string comment = (await rig.Change(id)).Comments[0].Id;
        string before = Json(await rig.Change(id));

        Func<Task>[] writes =
        [
            () => rig.Send(user, new AddComment { ChangeId = id, Text = "Mine." }),
            () => rig.Send(user, new EditComment { ChangeId = id, CommentId = comment, Text = "Mine." }),
            () => rig.Send(user, new DeleteComment { ChangeId = id, CommentId = comment }),
            () => rig.Send(user, new SetFollowing { ChangeId = id, Followed = true }),
            () => rig.Send(user, new MarkSeen { ChangeId = id }),
            () => rig.Send(user, new SetTitle { ChangeId = id, Title = "Mine." }),
            () => rig.Send(user, new CancelChange { ChangeId = id }),
            () => rig.Send(user, new SetAuto { ChangeId = id, AutoComplete = true, AutoMerge = true }),
            () => rig.Send(user, new SendPrompt { ChangeId = id, Text = "Mine." }),
            () => rig.Send(user, new SavePrompt { ChangeId = id, Text = "Mine." }),
            () => rig.Send(user, new SendReport { ProductId = rig.ProductId, Discussion = "Mine." }),
            () => rig.Send(user, new RunAction { ProductId = rig.ProductId, Name = "Play", ChangeId = id }),
        ];

        foreach (Func<Task> write in writes)
        {
            await Assert.ThrowsAsync<DevException>(write);
        }

        Assert.Equal(before, Json(await rig.Change(id)));
    }

    [Theory]
    [InlineData(null, Visibility.Open, Source.Members)]
    [InlineData(null, Visibility.Open, Source.Developers)]
    [InlineData("outsider", Visibility.Public, Source.Members)]
    [InlineData(null, Visibility.Private, Source.Everyone)]
    [InlineData("outsider", Visibility.Private, Source.Everyone)]
    public async Task WhoLacksTheSourceGainsNothing(string? user, Visibility visibility, Source source)
    {
        await using Rig rig = await Rig.Create();
        string id = await Worked(rig);
        await Open(rig, visibility, source);

        await NothingOfChanges(rig, user, id);
    }

    [Theory]
    [InlineData("outsider")]
    [InlineData(null)]
    public async Task ABannedAccountOrAddressReadsNothing(string? user)
    {
        await using Rig rig = await Rig.Create();
        string id = await Worked(rig);
        await Open(rig, Visibility.Public);
        await rig.From("outsider", theirs, new GetChange { ChangeId = id });

        await rig.Send("manager", new BanUser { SuiteId = rig.SuiteId, UserId = "outsider" });

        await Assert.ThrowsAsync<DevException>(() => rig.From(user, theirs, new GetChange { ChangeId = id }));
        await Assert.ThrowsAsync<DevException>(() => rig.From(user, theirs, new GetChangedFiles { ChangeId = id }));
        await Assert.ThrowsAsync<DevException>(() => rig.From(user, theirs, new GetFileDiff { ChangeId = id, Path = "a.cs" }));
        await Assert.ThrowsAsync<DevException>(() => rig.From(user, theirs, new ResolveAddress { Path = $"_/changes/{id}" }));
        if (user is not null)
        {
            await NothingOfChanges(rig, user, id);
        }
    }

    // Roles read what they did before; where the source is open, it adds nothing to what their role does.
    [Theory]
    [InlineData("reporter", false, false)]
    [InlineData("developer", true, true)]
    [InlineData("manager", true, true)]
    [InlineData("owner", true, true)]
    public async Task EveryRoleSeesAndDoesWhatItsRoleSays(string user, bool seesWork, bool addsChanges)
    {
        await using Rig rig = await Rig.Create();
        string id = await Worked(rig);
        await Open(rig, Visibility.Public);

        ChangeView change = await rig.Change(id, user);

        Assert.Contains(PermissionKeys.Report, change.Can);
        Assert.Equal(seesWork, change.Can.Contains(PermissionKeys.SeeWork));
        Assert.Equal(seesWork, change.Thread.Count > 0);
        Assert.Equal(addsChanges, change.Can.Contains(PermissionKeys.AddChanges));
        Assert.True(change.Summary.Unread || user == "developer");
        await rig.Send(user, new AddComment { ChangeId = id, Text = "Mine." });
        await rig.Send(user, new SetFollowing { ChangeId = id, Followed = true });
    }

    [Fact]
    public async Task UnpublishedReleasesStayWithThoseWhoTakePart()
    {
        await using Rig rig = await Rig.Create();
        await rig.Merged();
        string release = (await rig.Send("manager", new MakeRelease { LineId = rig.LineId })).Id;
        await rig.Ran(false, isBroken: true);
        await Open(rig, Visibility.Public);

        Assert.Empty((await rig.Send(null, new GetProduct { ProductId = rig.ProductId })).Releases);
        Assert.Empty((await rig.Send("outsider", new GetLine { LineId = rig.LineId })).Releases);
        await Assert.ThrowsAsync<DevException>(() => rig.Send(null, new GetRelease { ReleaseId = release }));
        Assert.NotEmpty((await rig.Send("reporter", new GetProduct { ProductId = rig.ProductId })).Releases);
    }

    [Fact]
    public async Task WhoFollowedAndNowOnlyReadsIsToldNothingMore()
    {
        await using Rig rig = await Rig.Create();
        string id = await Worked(rig);
        await Open(rig, Visibility.Open);
        await rig.Send("outsider", new SetFollowing { ChangeId = id, Followed = true });
        await rig.Send("developer", new AddComment { ChangeId = id, Text = "While open." });
        Assert.NotEmpty(rig.Notices.Of("outsider"));

        await Open(rig, Visibility.Public);
        rig.Notices.Clear();
        await rig.Send("developer", new AddComment { ChangeId = id, Text = "Afterwards." });
        await rig.Send("developer", new AddComment { ChangeId = id, Text = "Once more." });

        Assert.Empty(rig.Notices.Of("outsider"));
        Assert.Equal(4, (await rig.Send("outsider", new GetChange { ChangeId = id })).Comments.Count);
    }

    private static async Task NothingOfChanges(Rig rig, string? user, string id)
    {
        await Assert.ThrowsAsync<DevException>(() => rig.Send(user, new GetChange { ChangeId = id }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send(user, new GetChangedFiles { ChangeId = id }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send(user, new GetFileDiff { ChangeId = id, Path = "a.cs" }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send(user, new ResolveAddress { Path = $"_/changes/{id}" }));
        try
        {
            Assert.Empty((await rig.Send(user, new ListChanges { SuiteId = rig.SuiteId })).Changes);
            Assert.DoesNotContain((await rig.Send(user, new Search { SuiteId = rig.SuiteId, Text = "sort" })).Results, result => result.Kind == "change");
        }
        catch (DevException)
        {
            // A suite that is not there for them refuses the list outright.
        }
    }
}
