namespace Markwardt.Portal.Dev.Tests;

/// <summary>What reporters and visitors are and are not shown.</summary>
public sealed class SightTests
{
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
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Secretqueue afterwards.", Queue = true });
        await rig.Send("developer", new SavePrompt { ChangeId = id, Text = "Secretprepared for later." });
        return id;
    }

    private static string Json<T>(T value)
        => JsonSerializer.Serialize(value, DevJson.Options);

    [Fact]
    public async Task AReporterSeesTheDiscussionAndNothingOfTheAiWork()
    {
        await using Rig rig = await Rig.Create();
        string id = await Worked(rig);

        ChangeView change = await rig.Change(id, "reporter");

        Assert.Equal("The list does not sort.", change.Report);
        Assert.Empty(change.Thread);
        Assert.Empty(change.Prepared);
        Assert.Empty(change.Queued);
        Assert.Null(change.Activity);
        Assert.Null(change.Loop);
        Assert.DoesNotContain("Secret", Json(change), StringComparison.Ordinal);
        Assert.DoesNotContain(PermissionKeys.SeeWork, change.Can);
        Assert.DoesNotContain("Secret", Json(await rig.Send("reporter", new ListChanges { SuiteId = rig.SuiteId })), StringComparison.Ordinal);
        Assert.Empty((await rig.Send("reporter", new ListChanges { SuiteId = rig.SuiteId, Text = "Secretwork" })).Changes);
        Assert.Empty((await rig.Send("reporter", new Search { SuiteId = rig.SuiteId, Text = "Secret" })).Results);
        Assert.NotEmpty((await rig.Send("developer", new Search { SuiteId = rig.SuiteId, Text = "Secret" })).Results);
    }

    [Fact]
    public async Task AReporterSeesThatWorkStoppedButNotWhy()
    {
        await using Rig rig = await Rig.Create();
        string id = await Worked(rig);
        RigJob job = rig.Job(id);
        rig.Worker.Emit(job.JobId, WorkerEventKind.Started);
        rig.Worker.Emit(job.JobId, WorkerEventKind.Failed, item => item with { Text = "Secretreason", Commit = "c", HasChanges = true });
        await rig.Pump();

        ChangeView developer = await rig.Change(id, "developer");
        ChangeView reporter = await rig.Change(id, "reporter");

        Assert.Contains("Secretreason", Json(developer), StringComparison.Ordinal);
        Assert.Equal(developer.Summary.State, reporter.Summary.State);
        Assert.Null(reporter.Pause);
        Assert.Null(reporter.FailureReason);
        Assert.DoesNotContain("Secret", Json(reporter), StringComparison.Ordinal);
        Assert.DoesNotContain("Secret", Json(await rig.Send("reporter", new GetNotifications())), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Source.Developers, false)]
    [InlineData(Source.Members, true)]
    public async Task AReporterSeesFilesOnlyWhereTheSourceIncludesThem(Source source, bool sees)
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new SetProductAccess { ProductId = rig.ProductId, Source = source });
        ListFiles list = new() { Target = new() { ProductId = rig.ProductId, LineId = rig.LineId }, Path = "" };

        ProductView product = await rig.Send("reporter", new GetProduct { ProductId = rig.ProductId });

        Assert.Equal(sees, product.Can.Contains(PermissionKeys.SeeFiles));
        if (sees)
        {
            await rig.Send("reporter", list);
        }
        else
        {
            await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", list));
        }
    }

    [Fact]
    public async Task AVisitorOfAPublicSuiteSeesNoChanges()
    {
        await using Rig rig = await Rig.Create();
        string id = await Worked(rig);
        await rig.Send("owner", new SetProductAccess { ProductId = rig.ProductId, Visibility = Visibility.Open, Source = Source.Everyone });

        Assert.NotEmpty((await rig.Send(null, new ListSuites())).Suites);
        await Assert.ThrowsAsync<DevException>(() => rig.Send(null, new GetChange { ChangeId = id }));
        Assert.Empty((await rig.Send(null, new ListChanges { SuiteId = rig.SuiteId })).Changes);
        Assert.DoesNotContain((await rig.Send(null, new Search { SuiteId = rig.SuiteId, Text = "list" })).Results, result => result.Kind == "change");
    }

    [Fact]
    public async Task AVisitorOfAPrivateSuiteSeesNothingOfIt()
    {
        await using Rig rig = await Rig.Create();

        Assert.Empty((await rig.Send(null, new ListSuites())).Suites);
        Assert.Empty((await rig.Send("outsider", new ListSuites())).Suites);
        await Assert.ThrowsAsync<DevException>(() => rig.Send(null, new GetSuite { SuiteId = rig.SuiteId }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new GetProduct { ProductId = rig.ProductId }));
    }

    [Fact]
    public async Task MakingASuitePrivateNarrowsEveryoneToMembers()
    {
        await using Rig rig = await Rig.Create();
        SaveSuiteSettings save = new() { SuiteId = rig.SuiteId, Name = "Suite", Visibility = Visibility.Public, Source = Source.Everyone, StatusMinutes = 5 };
        await rig.Send("owner", save);

        await rig.Send("owner", save with { Visibility = Visibility.Private });

        Assert.Equal(Source.Members, (await rig.Send("owner", new GetSuiteSettings { SuiteId = rig.SuiteId })).Source);
        await Assert.ThrowsAsync<DevException>(() => rig.Send(null, new GetProduct { ProductId = rig.ProductId }));
    }

    [Fact]
    public async Task NobodyIsShownAnEmailAddressAndCommitsCarryTheAccountIdentifier()
    {
        await using Rig rig = await Rig.Create();
        rig.Rename("reporter", "");
        string id = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Fix it." });
        await rig.Send("reporter", new AddComment { ChangeId = id, Text = "Seen it too." });
        await rig.Complete(id);
        await rig.Send("developer", new UpdateCheckpoint { ChangeId = id });

        Assert.DoesNotContain("@example.test", Json(await rig.Send("owner", new GetMembers { SuiteId = rig.SuiteId })), StringComparison.Ordinal);
        Assert.DoesNotContain("@example.test", Json(await rig.Change(id, "owner")), StringComparison.Ordinal);
        Assert.All(rig.Worker.Of<Checkpoint>().SelectMany(request => request.Credits), credit => Assert.Equal(credit.Name, credit.Email));
        Assert.DoesNotContain("@example.test", Json(rig.Worker.Of<Checkpoint>()), StringComparison.Ordinal);
    }
}
