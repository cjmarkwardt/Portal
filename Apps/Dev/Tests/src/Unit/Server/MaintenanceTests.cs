namespace Markwardt.Portal.Dev.Tests;

/// <summary>That Dev rests while the portal is in maintenance and goes on afterwards.</summary>
public sealed class MaintenanceTests
{
    [Fact]
    public async Task WorkUnderWayIsPausedAndGoesOnAfterwards()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        string job = rig.Job(change).JobId;

        Task entering = rig.Get<IPortalModuleHooks>().EnterMaintenance();
        await rig.Serve(Task.Delay(200));
        Assert.Contains(rig.Runner.Pauses, pause => pause.JobId == job);
        rig.Worker.Emit(job, WorkerEventKind.Paused, item => item with { Commit = "half", HasChanges = true });
        await rig.Pump();
        await entering;
        rig.InMaintenance = true;

        Assert.Equal(ChangeState.Paused, rig.Store.Suite(rig.SuiteId)!.Changes.Find(change)!.State);
        DevException refused = await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new AddComment { ChangeId = change, Text = "Now?" }));
        Assert.Equal(503, refused.Status);
        rig.Time.Pass(TimeSpan.FromDays(2));
        await rig.Tick();
        Assert.Single(rig.Runner.Jobs, item => item.Kind == JobKind.Work);
        Assert.Empty(rig.Worker.Of<BackUpSuite>());

        rig.InMaintenance = false;
        await rig.Tick();

        Assert.Equal(2, rig.Runner.Jobs.Count(item => item.Kind == JobKind.Work));
        Assert.Equal(ChangeState.Working, (await rig.Change(change)).Summary.State);
    }
}
