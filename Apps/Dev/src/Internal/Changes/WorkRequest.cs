namespace Markwardt.Portal.Dev;

/// <summary>A prompt about to become work.</summary>
internal sealed record WorkRequest
{
    /// <summary>The text.</summary>
    public required string Text { get; init; }

    /// <summary>What goes first when work waits: 0 what someone just started, 1 what was queued, 2 a change cycle's.</summary>
    public int Priority { get; init; }

    /// <summary>Whose authority it has.</summary>
    public required string UserId { get; init; }

    /// <summary>Attached files.</summary>
    public IReadOnlyList<string> AttachmentIds { get; init; } = [];

    /// <summary>A model for this work.</summary>
    public string? Model { get; init; }

    /// <summary>An effort for this work.</summary>
    public string? Effort { get; init; }

    /// <summary>Whether it continues interrupted work, and so is not added to the thread.</summary>
    public bool Continue { get; init; }
}
