namespace Markwardt.Portal.Dev.Tests;

/// <summary>Work under way while the runner, its worker or the portal is started again, against real ones.</summary>
public sealed class RestartFlowTests
{
    private readonly string prompt = "write one.txt 1\nstatus going\nsleep 4\nwrite two.txt 2";

    [Fact]
    public async Task WorkGoesOnFromItsUnsentFilesAfterTheRunnerRestarts()
    {
        await using LiveRig live = await LiveRig.Create();
        string change = await live.Rig.Report();
        await live.Rig.Send("developer", new SendPrompt { ChangeId = change, Text = prompt });
        await live.Status(change, "going");
        string first = (await Job(live, change))!;

        // What was only just handed out may still be on its way to the runner.
        live.Rig.Time.Pass(TimeSpan.FromMinutes(2));
        await live.RestartRunner();
        await live.Until(async () =>
        {
            await live.Rig.Tick();
            return await Job(live, change) is { } job && job != first;
        }, "the work to be handed out again");
        ChangeView done = await live.Until(change, ChangeState.Ready);

        Assert.Equal(("1", "2"), (await live.Read("one.txt", change), await live.Read("two.txt", change)));
        Assert.Contains(done.Thread, entry => entry.Text.Contains("The runner stopped before the work ended.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WorkWhoseWorkerAloneStoppedGoesOnAsTheSameJob()
    {
        await using LiveRig live = await LiveRig.Create();
        string change = await live.Rig.Report();
        await live.Rig.Send("developer", new SendPrompt { ChangeId = change, Text = prompt });
        await live.Status(change, "going");
        string? first = await Job(live, change);

        await live.RestartRunnerWorker();
        string? second = await Job(live, change);
        await live.Until(change, ChangeState.Ready);

        Assert.Equal(first, second);
        Assert.Equal(("1", "2"), (await live.Read("one.txt", change), await live.Read("two.txt", change)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WorkGoesOnWhenThePortalRestarts(bool isRunnerToo)
    {
        await using LiveRig live = await LiveRig.Create();
        string change = await live.Rig.Report();
        await live.Rig.Send("developer", new SendPrompt { ChangeId = change, Text = prompt });
        await live.Status(change, "going");
        string first = (await Job(live, change))!;

        live.Rig.Time.Pass(TimeSpan.FromMinutes(2));
        await live.RestartPortal();
        if (isRunnerToo)
        {
            await live.RestartRunner();
            await live.Until(async () =>
            {
                await live.Rig.Tick();
                return await Job(live, change) is { } job && job != first;
            }, "the work to be handed out again");
        }

        ChangeView done = await live.Until(change, ChangeState.Ready);

        Assert.Equal(("1", "2"), (await live.Read("one.txt", change), await live.Read("two.txt", change)));
        Assert.Equal(isRunnerToo, done.Thread.Any(entry => entry.Text.Contains("The runner stopped before the work ended.", StringComparison.Ordinal)));
    }

    private Task<string?> Job(LiveRig live, string change)
        => live.Rig.Store.Run(() => live.Rig.Store.Suite(live.Rig.SuiteId)!.Changes.Find(change)!.JobId);
}
