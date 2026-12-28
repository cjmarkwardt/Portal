namespace Markwardt.Portal.Dev.Shared;

/// <summary>Has the AI suggest new labels and edits of those there are, which nothing changes by itself.</summary>
public sealed record SuggestLabels : IRequest<LabelSuggestions>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The product whose labels are asked about, or null for the suite's.</summary>
    public string? ProductId { get; init; }
}
