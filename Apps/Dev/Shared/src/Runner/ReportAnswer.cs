namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A runner's answer to what it was asked.
/// </summary>
public sealed record ReportAnswer : IRequest<Done>
{
    /// <summary>The question.</summary>
    public required string QueryId { get; init; }

    /// <summary>The models.</summary>
    public ModelList? Models { get; init; }

    /// <summary>How the sign-in is.</summary>
    public ProviderState? Account { get; init; }

    /// <summary>What is used of the subscription.</summary>
    public IReadOnlyList<UsageWindow> Usage { get; init; } = [];

    /// <summary>Why it could not be answered.</summary>
    public string? Problem { get; init; }

    /// <summary>The AI's answer.</summary>
    public string? Text { get; init; }

    /// <summary>The tokens it took.</summary>
    public long Tokens { get; init; } = 0;

    /// <summary>The images made, as base64.</summary>
    public IReadOnlyList<string> Images { get; init; } = [];
}
