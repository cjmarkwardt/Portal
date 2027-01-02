namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Starting and steering jobs.
/// </summary>
/// <param name="queue">The jobs.</param>
/// <param name="events">What happened.</param>
/// <param name="sandbox">Says whether work is isolated.</param>
/// <param name="journals">Waits for what was asked of journals.</param>
internal sealed class JobRequests(IJobQueue queue, IEventLog events, ISandbox sandbox, IJournalDesk journals) : IRequestGroup
{
    /// <inheritdoc />
    public void Register(IRoutes routes)
    {
        routes.Add<StartJob>((request, cancellation) => queue.Add(new JobRecord { Work = request }, cancellation));
        routes.Add<RunScript>((request, cancellation) => queue.Add(new JobRecord { Script = request }, cancellation));
        routes.Add<CancelJob>((request, cancellation) => queue.Cancel(request.JobId, cancellation));
        routes.Add<PauseJob>((request, cancellation) => queue.Pause(request.JobId, request.Hard, cancellation));
        routes.Add<SendToJob>((request, cancellation) => queue.Send(request, cancellation));
        routes.Add<AnswerImage>((request, _) =>
        {
            queue.Answer(request);
            return Task.CompletedTask;
        });
        routes.Add<AnswerJournal>((request, _) =>
        {
            journals.Answer(request);
            return Task.CompletedTask;
        });
        routes.Add<GetEvents, WorkerEvents>((request, cancellation) => events.After(request.After, cancellation));
        routes.Add<GetStatus, WorkerStatus>((_, _) => Task.FromResult(new WorkerStatus { JobIds = queue.Ids, IsIsolated = sandbox.IsIsolated }));
    }
}
