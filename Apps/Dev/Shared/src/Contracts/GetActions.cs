namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Gets the actions of a line, a release or a change's checkpoint, for who sees the files.
/// </summary>
public sealed record GetActions : IRequest<ActionList>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>Of the newest state of a line.</summary>
    public string? LineId { get; init; }

    /// <summary>Of a release.</summary>
    public string? ReleaseId { get; init; }

    /// <summary>Of a change's checkpoint.</summary>
    public string? ChangeId { get; init; }
}
