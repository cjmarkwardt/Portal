namespace Markwardt.Portal.Dev.Tests;

/// <summary>A registered runner a test stands in for.</summary>
internal sealed class RunnerRig(Rig rig, string id)
{
    public string Id => id;

    /// <summary>The jobs and controls the polls have brought.</summary>
    public List<RunnerJob> Taken { get; } = [];

    public static async Task<RunnerRig> Register(Rig rig, string user, string name = "Laptop", string? machine = null, bool isReady = true)
    {
        string code = (await rig.Send(user, new CreatePairing())).Code;
        PairResult paired = await rig.Get<IRunnerService>().Pair(new() { Code = code, MachineId = machine ?? name, ComputerName = name, Platform = "linux", IsIsolationReady = isReady });
        return new(rig, paired.ComputerId);
    }

    public async Task<RunnerJobs> Poll(params string[] active)
    {
        RunnerJobs jobs = await rig.Get<IRunnerService>().Poll(id, Rig.AppUrl, new() { Version = rig.RunnerVersion, IsIsolationReady = true, ActiveJobIds = active });
        Taken.AddRange(jobs.Jobs);
        return jobs;
    }

    /// <summary>Says which engines cannot be used, and which of them for want of their provider's tool.</summary>
    public Task Tell(IReadOnlyList<string> unready, params string[] outdated)
        => rig.Get<IRunnerService>().Poll(id, Rig.AppUrl, new() { Version = rig.RunnerVersion, IsIsolationReady = true, Engines = -1, Unready = unready, Outdated = outdated });

    /// <summary>Takes the next question, with as many polls as that needs, and answers it.</summary>
    public async Task<RunnerQuery> Answer(Func<RunnerQuery, ReportAnswer> answer)
    {
        RunnerJobs jobs = await Poll();
        while (jobs.Queries.Count == 0)
        {
            jobs = await Poll();
        }

        RunnerQuery query = Assert.Single(jobs.Queries);
        rig.Get<IRunnerAsks>().Answer(id, answer(query));
        return query;
    }

    public Task<RunnerQuery> Offer()
        => Answer(query => new() { QueryId = query.Id, Models = new() { Models = [new() { Name = "sonnet", Efforts = ["low", "high"] }] } });

    /// <summary>Adds an engine of the user on this runner.</summary>
    public async Task<string> Engine(string user, string name = "Mine")
        => (await rig.Send(user, new SaveEngine { RunnerId = id, Engine = new() { Id = "", Name = name, Provider = ProviderKind.Claude } })).Id;
}
