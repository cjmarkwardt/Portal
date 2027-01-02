namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Sends the work in a change's copy to Dev as a commit, with only what Dev lacks of it. What is made ready to send
/// stays until Dev has it, so that it still gets there when the runner or Dev is stopped in between.
/// </summary>
internal interface IWorkPusher
{
    /// <summary>Sends the work as it is now.</summary>
    /// <param name="client">Talks to Dev.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="request">The change.</param>
    /// <param name="cancellation">Cancels the sending.</param>
    /// <returns>The commit Dev has now, or null when nothing differs from what the work started from.</returns>
    Task<string?> Push(IDevClient client, string jobId, MakePush request, CancellationToken cancellation = default);

    /// <summary>Sends what an earlier job on the change could not, and tells Dev of it; what Dev no longer takes is given up.</summary>
    /// <param name="client">Talks to Dev.</param>
    /// <param name="jobId">The job that begins.</param>
    /// <param name="suite">The suite.</param>
    /// <param name="changeId">The change.</param>
    /// <param name="cancellation">Cancels the sending.</param>
    /// <returns>A task that completes once nothing is left to send.</returns>
    Task Recover(IDevClient client, string jobId, SuiteRef suite, string changeId, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="worker">The local worker.</param>
internal sealed class WorkPusher(ILocalWorker worker) : IWorkPusher
{
    private readonly int atOnce = 4;

    /// <inheritdoc />
    public async Task<string?> Push(IDevClient client, string jobId, MakePush request, CancellationToken cancellation = default)
    {
        PushMade made = await worker.Send(request, cancellation);
        if (made.Commit is null || made.Size == 0)
        {
            return made.Commit;
        }

        try
        {
            await Deliver(client, jobId, request.Suite, request.ChangeId, made, cancellation);
        }
        catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.BadRequest && !request.IsFromStart)
        {
            // Dev may have lost what was pushed before, on which this one builds.
            return await Push(client, jobId, request with { IsFromStart = true }, cancellation);
        }

        return made.Commit;
    }

    /// <inheritdoc />
    public async Task Recover(IDevClient client, string jobId, SuiteRef suite, string changeId, CancellationToken cancellation = default)
    {
        PushMade left = await worker.Send(new FindPush { Suite = suite, ChangeId = changeId }, cancellation);
        if (left.Commit is null)
        {
            return;
        }

        try
        {
            await Deliver(client, jobId, suite, changeId, left, cancellation);
            await client.Send(new ReportJob { JobId = jobId, Pushed = left.Commit }, cancellation);
        }
        catch (HttpRequestException exception) when (exception.StatusCode is not null)
        {
            await worker.Send(new EndPush { Suite = suite, ChangeId = changeId }, cancellation);
        }
    }

    // Dev started again between a push and its large files no longer knows that it asked for them, so it gets the push anew.
    private async Task Deliver(IDevClient client, string jobId, SuiteRef suite, string changeId, PushMade made, CancellationToken cancellation)
    {
        try
        {
            await Send(client, jobId, suite, changeId, made, cancellation);
        }
        catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            await Send(client, jobId, suite, changeId, made, cancellation);
        }
    }

    private async Task Send(IDevClient client, string jobId, SuiteRef suite, string changeId, PushMade made, CancellationToken cancellation)
    {
        PushReceived received = await client.Write<PushReceived>(
            $"{DevRoutes.RunnerPush}{jobId}?commit={made.Commit}",
            made.Commit![..32],
            made.Size,
            (offset, length, token) => worker.Read(new ReadPart { Suite = suite, ChangeId = changeId, Id = made.Commit, Offset = offset, Length = length }, token),
            cancellation);
        await Parallel.ForEachAsync(received.Wanted, new ParallelOptions { MaxDegreeOfParallelism = atOnce, CancellationToken = cancellation }, async (file, token) =>
            await client.Write<Done>(
                $"{DevRoutes.RunnerLfs}{jobId}/{made.ProductId}/{file.Id}",
                file.Id[..32],
                file.Size,
                (offset, length, inner) => worker.Read(new ReadPart { Suite = suite, ProductId = made.ProductId, Id = file.Id, Offset = offset, Length = length }, inner),
                token));
        await worker.Send(new EndPush { Suite = suite, ChangeId = changeId, Commit = made.Commit }, cancellation);
    }
}
