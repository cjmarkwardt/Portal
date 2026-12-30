namespace Markwardt.Portal.Dev;

/// <summary>What one piece of work is started with.</summary>
internal sealed record WorkRequest
{
    /// <summary>Gets the prompt.</summary>
    public required string Text { get; init; }

    /// <summary>Gets who it is for.</summary>
    public required string UserId { get; init; }

    /// <summary>Gets the files attached to it.</summary>
    public IReadOnlyList<string> AttachmentIds { get; init; } = [];

    /// <summary>Gets a value indicating whether it continues interrupted work.</summary>
    public bool Continue { get; init; }

    /// <summary>Gets what goes first when work waits: the lower.</summary>
    public int Priority { get; init; }
}
