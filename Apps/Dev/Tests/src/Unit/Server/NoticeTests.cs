namespace Markwardt.Portal.Dev.Tests;

/// <summary>Who Dev tells of what, and under which kind, which each user turns on or off in the portal.</summary>
public sealed class NoticeTests
{
    [Fact]
    public void EveryKindSentIsDeclaredAndOnlyWhatMattersStartsOn()
    {
        IReadOnlyList<ManifestNoticeKind> kinds = new DevModule().Manifest.NoticeKinds;

        Assert.Equal(["needs", "started", "backups"], kinds.Where(kind => kind.StartsOn).Select(kind => kind.Id));
        Assert.Equal(["reports", "activity"], kinds.Where(kind => !kind.StartsOn).Select(kind => kind.Id));
    }

    [Fact]
    public async Task OnlyWhoeverStartedWorkIsToldHowItEnded()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Report("manager");
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Fix it." });
        rig.Notices.Clear();

        await rig.Complete(id);

        (string user, PortalNotice notice) = Assert.Single(rig.Notices.Sent);
        Assert.Equal(("developer", "started", $"change:{id}", "The work is done", $"_/changes/{id}"), (user, notice.Kind, notice.Thing, notice.Text, notice.Path));
        Assert.Equal(rig.SuiteId, notice.Scope);
        Assert.False(notice.IsAsked);
    }

    [Fact]
    public async Task WorkThatFailsOrThatSomeoneElsePausesIsTold()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Fix it." });
        RigJob job = rig.Job(id);
        rig.Worker.Emit(job.JobId, WorkerEventKind.Started);
        await rig.Pump();
        rig.Notices.Clear();

        await rig.Send("owner", new PauseWork { ChangeId = id, Mode = PauseMode.Soft });

        PortalNotice paused = Assert.Single(rig.Notices.Of("developer"));
        Assert.Equal(("needs", "Paused by owner"), (paused.Kind, paused.Text));
        Assert.Contains("owner", paused.Names);
        Assert.Empty(rig.Notices.Of("owner"));

        rig.Worker.Emit(job.JobId, WorkerEventKind.Failed, item => item with { Text = "It broke.", Commit = "c", HasChanges = true });
        await rig.Pump();

        PortalNotice failed = Assert.Single(rig.Notices.Of("developer"));
        Assert.Equal(("started", "The work failed"), (failed.Kind, failed.Text));
    }

    [Fact]
    public async Task OnlyTheFollowButtonFollowsAndFollowersAskForWhatHappens()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Reported();
        await rig.Send("developer", new OpenChange { ChangeId = id });
        await rig.Send("developer", new AddComment { ChangeId = id, Text = "Looking." });
        Assert.False((await rig.Change(id, "reporter")).Summary.Followed);
        Assert.False((await rig.Change(id, "developer")).Summary.Followed);
        await rig.Send("manager", new SetFollowing { ChangeId = id, Followed = true });
        rig.Notices.Clear();

        await rig.Send("developer", new AddComment { ChangeId = id, Text = "Found it." });

        Assert.Equal((false, "developer commented", "activity"), rig.Notices.Of("reporter").Select(item => (item.IsAsked, item.Text, item.Kind)).Single());
        Assert.True(Assert.Single(rig.Notices.Of("manager")).IsAsked);
        Assert.Empty(rig.Notices.Of("developer"));

        await rig.Send("manager", new SetFollowing { ChangeId = id, Followed = false });
        rig.Notices.Clear();
        await rig.Send("developer", new CancelChange { ChangeId = id });

        Assert.Equal("Cancelled", Assert.Single(rig.Notices.Of("reporter")).Text);
        Assert.Empty(rig.Notices.Of("manager"));
    }

    [Fact]
    public async Task AMergeIsToldToWhoeverStartedItAsTheirsAndToTheMakerAsActivity()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Report("manager");
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Fix it." });
        await rig.Complete(id);
        await rig.Send("developer", new SetComplete { ChangeId = id, Complete = true });
        await rig.Send("developer", new MergeChange { ChangeId = id });
        rig.Notices.Clear();

        await rig.Complete(id, JobKind.Merge);

        Assert.Equal(("started", "Merged"), rig.Notices.Of("developer").Select(item => (item.Kind, item.Text)).Single());
        Assert.Equal(("activity", "Merged"), rig.Notices.Of("manager").Select(item => (item.Kind, item.Text)).Single());
    }

    [Fact]
    public async Task ReportsToTriageAreOneNoticeOfTheProductWithACount()
    {
        await using Rig rig = await Rig.Create();
        string first = await rig.Reported();
        string second = await rig.Reported(text: "Another thing.");

        PortalNotice waiting = Assert.Single(rig.Notices.Of("developer"), item => item.Kind == "reports");
        Assert.Equal(($"reports:{rig.ProductId}", "2 reports to triage", $"_/products/{rig.ProductId}"), (waiting.Thing, waiting.Text, waiting.Path));
        Assert.DoesNotContain(rig.Notices.Of("reporter"), item => item.Kind == "reports");

        await rig.Send("developer", new OpenChange { ChangeId = first });
        Assert.Contains(rig.Notices.Of("developer"), item => item.Kind == "reports");
        await rig.Send("developer", new CancelChange { ChangeId = second });
        Assert.DoesNotContain(rig.Notices.Of("developer"), item => item.Kind == "reports");
    }

    [Fact]
    public async Task LosingAccessTakesBackWhatWasToldOfTheSuite()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Report();
        await rig.Send("manager", new AddComment { ChangeId = id, Text = "One." });
        Assert.NotEmpty(rig.Notices.Of("developer"));

        await rig.Send("owner", new RemoveMember { SuiteId = rig.SuiteId, UserId = "developer" });

        Assert.Empty(rig.Notices.Of("developer"));
    }

    [Fact]
    public async Task WhatDevKeptForNoticesOfItsOwnIsDeleted()
    {
        await using Rig rig = await Rig.Create();
        IDatabase database = rig.Get<IDatabase>();
        string file = Path.Combine(rig.Folder, "data", "dev.db");
        await database.Save(file, [new() { Kind = "notification", Id = "n", Json = """{"id":"n"}""" }, new() { Kind = "subscription", Id = "s", Json = """{"id":"s"}""" }]);

        await rig.Get<IPortalModuleHooks>().Settled();

        Documents<System.Text.Json.Nodes.JsonObject> notifications = new("notification", _ => "");
        Documents<System.Text.Json.Nodes.JsonObject> subscriptions = new("subscription", _ => "");
        await database.Load(file, [notifications, subscriptions]);
        Assert.Equal((0, 0), (notifications.Count, subscriptions.Count));
    }
}
