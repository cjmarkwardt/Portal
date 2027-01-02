namespace Markwardt.Portal.Dev.Tests;

/// <summary>A worker that records what it is asked and reports what a test tells it to.</summary>
internal sealed class FakeWorker : IWorkerClient
{
    private readonly object gate = new();
    private readonly List<WorkerEvent> events = [];
    private long number;

    /// <summary>Everything asked of it, in order.</summary>
    public List<object> Requests { get; } = [];

    /// <summary>Answers of a test's own, by the request's type.</summary>
    public Dictionary<Type, Func<object, object>> Answers { get; } = new()
    {
        [typeof(ApplyWork)] = _ => new CheckpointResult { Commit = "applied", HasChanges = true },
        [typeof(Checkpoint)] = _ => new CheckpointResult { Commit = "checkpoint", HasChanges = true },
        [typeof(MoveChange)] = _ => new ChangeMoved { Moved = true },
        [typeof(LandFix)] = _ => new ChangeMoved { Moved = true },
        [typeof(GetHead)] = _ => new TextResult { Text = "head" },
        [typeof(ReadActions)] = _ => new ActionsFile { Build = "Scripts/Build.cs" },
    };

    /// <summary>What the worker is slow with: requests of the type are only answered once its task ends.</summary>
    public Dictionary<Type, Task> Held { get; } = [];

    /// <summary>The requests of one type.</summary>
    public IReadOnlyList<T> Of<T>()
    {
        lock (gate)
        {
            return [.. Requests.OfType<T>()];
        }
    }

    /// <summary>Takes the events of jobs that are not the worker's, saying whether it did.</summary>
    public Func<WorkerEvent, bool>? Elsewhere { get; set; }

    /// <summary>Reports something of a job.</summary>
    public void Emit(string jobId, WorkerEventKind kind, Func<WorkerEvent, WorkerEvent>? with = null)
    {
        WorkerEvent item = new() { Number = 0, JobId = jobId, Kind = kind };
        item = with?.Invoke(item) ?? item;
        if (Elsewhere?.Invoke(item) == true)
        {
            return;
        }

        lock (gate)
        {
            events.Add(item with { Number = ++number });
        }
    }

    /// <inheritdoc />
    public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellation = default)
    {
        lock (gate)
        {
            if (request is GetEvents after)
            {
                return Task.FromResult((TResponse)(object)new WorkerEvents { Events = [.. events.Where(item => item.Number > after.After)] });
            }

            Requests.Add(request);
            return Held.TryGetValue(request.GetType(), out Task? held) ? Later(held, () => Answer(request)) : Task.FromResult(Answer(request));
        }
    }

    /// <summary>The content of the files the worker streams, by the git object.</summary>
    public Dictionary<string, byte[]> Contents { get; } = [];

    /// <inheritdoc />
    public Task<Stream> Read(ReadSource request, CancellationToken cancellation = default)
    {
        lock (gate)
        {
            Requests.Add(request);
            return Task.FromResult<Stream>(new MemoryStream((Contents.GetValueOrDefault(request.Object) ?? [])[(int)request.Offset..]));
        }
    }

    /// <inheritdoc />
    public Task<Stream> Download(ReadTreeFile request, CancellationToken cancellation = default)
    {
        lock (gate)
        {
            Requests.Add(request);
            return Task.FromResult<Stream>(new MemoryStream(Contents.GetValueOrDefault(request.Path) ?? "file"u8.ToArray()));
        }
    }

    /// <inheritdoc />
    public Task<Stream> Zip(ZipTree request, CancellationToken cancellation = default)
    {
        lock (gate)
        {
            Requests.Add(request);
            return Task.FromResult<Stream>(new MemoryStream("zip"u8.ToArray()));
        }
    }

    /// <summary>What git is answered with.</summary>
    public byte[] Served { get; set; } = [];

    /// <summary>The views git was asked of.</summary>
    public List<GitView> Views { get; } = [];

    /// <inheritdoc />
    public async Task<Stream> Serve(GitView view, Stream? request, CancellationToken cancellation = default)
    {
        if (request is not null)
        {
            await request.CopyToAsync(Stream.Null, cancellation);
        }

        lock (gate)
        {
            Views.Add(view);
        }

        return new MemoryStream(Served);
    }

    private TResponse Answer<TResponse>(IRequest<TResponse> request)
        => Answers.TryGetValue(request.GetType(), out Func<object, object>? answer)
            ? (TResponse)answer(request)
            : (TResponse)Activator.CreateInstance(typeof(TResponse))!;

    private async Task<TResponse> Later<TResponse>(Task held, Func<TResponse> answer)
    {
        await held;
        return answer();
    }
}
