namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What to browse; set exactly one of LineId, ReleaseId and ChangeId.
/// </summary>
public sealed record FileTarget
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The newest state of a line.</summary>
    public string? LineId { get; init; }

    /// <summary>A release.</summary>
    public string? ReleaseId { get; init; }

    /// <summary>A change's checkpoint.</summary>
    public string? ChangeId { get; init; }
}
