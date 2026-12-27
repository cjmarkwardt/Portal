namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The events as kept on disk.
/// </summary>
internal sealed record EventFile
{
    /// <summary>The highest number given.</summary>
    public long Last { get; init; }

    /// <summary>The events not handled yet.</summary>
    public IReadOnlyList<WorkerEvent> Events { get; init; } = [];
}
