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
        RunnerJobs jobs = await rig.Get<IRunnerService>().Poll(id, Rig.AppUrl, new() { Version = "1", IsIsolationReady = true, ActiveJobIds = active });
        Taken.AddRange(jobs.Jobs);
        return jobs;
    }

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

    /// <summary>Adds a local engine of the user on this runner.</summary>
    public async Task<string> Engine(string user, string name = "Mine")
    {
        Task<IdResult> saving = rig.Send(user, new SaveLocalEngine
        {
            RunnerId = id,
            Engine = new() { Id = "", Name = name, Provider = ProviderKind.Claude, IsLocal = true, Models = [new() { Name = "sonnet", Efforts = ["low"] }] },
        });
        await Offer();
        return (await saving).Id;
    }
}
