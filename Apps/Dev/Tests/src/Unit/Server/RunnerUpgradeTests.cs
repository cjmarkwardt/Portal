namespace Markwardt.Portal.Dev.Tests;

/// <summary>
/// A runner from before this version polls in its own words and reads the answer by its own shape, which is how it
/// hears of a newer version and updates itself.
/// </summary>
public sealed class RunnerUpgradeTests
{
    [Fact]
    public async Task ARunnerFromBeforeIsStillToldOfTheNewVersion()
    {
        await using Rig rig = await Rig.Create();
        RunnerRig runner = await RunnerRig.Register(rig, "developer");
        PollJobs poll = JsonSerializer.Deserialize<PollJobs>("""{"version":"0.1.47","isIsolationReady":true,"activeJobIds":[],"machineId":"Laptop","engines":1}""", DevJson.Options)!;

        RunnerJobs answer = await rig.Get<IRunnerService>().Poll(runner.Id, Rig.AppUrl, poll);
        Before read = JsonSerializer.Deserialize<Before>(JsonSerializer.Serialize(answer with { Url = "https://new.example/" }, DevJson.Options), DevJson.Options)!;

        Assert.NotEqual(poll.Version, read.Version);
        Assert.EndsWith($"{DevRoutes.RunnerDownload}linux", read.DownloadUrl, StringComparison.Ordinal);
        Assert.False(read.IsUnregistered);
    }

    // The answer as a 0.1 runner declared it.
    private sealed record Before
    {
        public IReadOnlyList<RunnerJob> Jobs { get; init; } = [];

        public IReadOnlyList<RunnerQuery> Queries { get; init; } = [];

        public required string Version { get; init; }

        public required string DownloadUrl { get; init; }

        public bool IsUnregistered { get; init; } = false;
    }
}
