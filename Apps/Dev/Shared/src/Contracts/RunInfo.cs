namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A run of an action.
/// </summary>
public sealed record RunInfo
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The product whose action it is.</summary>
    public required string ProductId { get; init; }

    /// <summary>The action's name.</summary>
    public required string ActionName { get; init; }

    /// <summary>Who ran it.</summary>
    public required Person User { get; init; }

    /// <summary>What it ran on, in words.</summary>
    public required string Target { get; init; }

    /// <summary>Whether on the server.</summary>
    public required bool IsRemote { get; init; }

    /// <summary>When.</summary>
    public required DateTimeOffset Time { get; init; }

    /// <summary>Where it is.</summary>
    public required RunState State { get; init; }

    /// <summary>What a runner is doing for it, while it is unfinished.</summary>
    public string? Activity { get; init; }

    /// <summary>How far that is, in percent, when it can be told.</summary>
    public int? Progress { get; init; }

    /// <summary>Why it failed.</summary>
    public string? Problem { get; init; }

    /// <summary>What it printed, when the viewer may see it.</summary>
    public required string Output { get; init; }

    /// <summary>What it handed back.</summary>
    public IReadOnlyList<RunFile> Files { get; init; } = [];

    /// <summary>When it last printed something or went on to another step, while it runs.</summary>
    public DateTimeOffset? PrintedAt { get; init; }

    /// <summary>Whether whoever asks may stop it.</summary>
    public bool CanStop { get; init; } = false;
}
