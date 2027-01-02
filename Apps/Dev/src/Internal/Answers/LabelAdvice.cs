namespace Markwardt.Portal.Dev;

/// <summary>The labels the AI suggests.</summary>
internal sealed record LabelAdvice
{
    /// <summary>The suggestions.</summary>
    [Description("The suggestions, none where the labels already serve.")]
    public required IReadOnlyList<AdvisedLabel> Labels { get; init; }
}
