namespace Markwardt.Portal.Dev.Tests;

/// <summary>What a local worker tells of a job: the events given, one at a time, and then nothing.</summary>
internal sealed class ScriptedFeed(params WorkerEvent[] events) : IWorkerFeed
{
    private int told;

    public async Task<IReadOnlyList<WorkerEvent>> Next(string jobId, CancellationToken cancellation = default)
    {
        if (told == events.Length)
        {
            await Task.Delay(Timeout.Infinite, cancellation);
        }

        return [events[told++]];
    }
}
