namespace Markwardt.Portal.Dev.Shared;

/// <summary>What the AI suggests for labels.</summary>
public sealed record LabelSuggestions
{
    /// <summary>The suggestions.</summary>
    public IReadOnlyList<LabelSuggestion> Items { get; init; } = [];
}
