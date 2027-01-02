namespace Markwardt.Portal.Dev.Worker.Tests;

/// <summary>What the AI asks of journals, on its way through the worker.</summary>
public sealed class JournalDeskTests
{
    [Fact]
    public async Task ACallIsReportedAndGetsItsOwnAnswer()
    {
        List<WorkerEvent> reported = [];
        Mock<IEventLog> events = new();
        events.Setup(item => item.Add(It.IsAny<WorkerEvent>())).Callback<WorkerEvent>(reported.Add).Returns(Task.CompletedTask);
        JournalDesk desk = new(events.Object);
        JournalCall first = new() { Id = "1", Action = JournalAction.Read };
        JournalCall second = new() { Id = "2", Action = JournalAction.Open, NoteId = "a" };

        Task<JournalAnswer> one = desk.Ask("job", first);
        Task<JournalAnswer> two = desk.Ask("other", second);
        desk.Answer(new() { CallId = "2", Answer = new() { Text = "Two" } });
        desk.Answer(new() { CallId = "1", Answer = new() { Problem = "One" } });
        desk.Answer(new() { CallId = "3", Answer = new() });

        Assert.Equal(("One", "Two"), ((await one).Problem, (await two).Text));
        Assert.Equal([("job", first), ("other", second)], reported.Select(item => (item.JobId, item.Journal!)));
        Assert.All(reported, item => Assert.Equal(WorkerEventKind.Journal, item.Kind));
    }

    [Fact]
    public async Task ACallEndsWithItsWork()
    {
        using CancellationTokenSource stop = new();
        Task<JournalAnswer> waiting = new JournalDesk(Mock.Of<IEventLog>(item => item.Add(It.IsAny<WorkerEvent>()) == Task.CompletedTask)).Ask("job", new() { Id = "1", Action = JournalAction.Read }, stop.Token);

        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
    }
}
