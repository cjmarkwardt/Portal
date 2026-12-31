namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Saves name, access, and status interval.
/// </summary>
public sealed record SaveSuiteSettings : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>Who sees products.</summary>
    public required Visibility Visibility { get; init; }

    /// <summary>Who gets the source of products.</summary>
    public required Source Source { get; init; }

    /// <summary>Reports a day by someone with no role; -1 for no limit.</summary>
    public int ReportLimit { get; init; } = 5;

    /// <summary>Comments a day by someone with no role; -1 for no limit.</summary>
    public int CommentLimit { get; init; } = 20;

    /// <summary>Days after which a merged or cancelled change is compacted; 0 for never.</summary>
    public int CompactDays { get; init; } = 30;

    /// <summary>Minutes between status updates.</summary>
    public required int StatusMinutes { get; init; }
}
