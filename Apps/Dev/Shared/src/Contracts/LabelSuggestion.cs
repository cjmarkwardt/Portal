namespace Markwardt.Portal.Dev.Shared;

/// <summary>A new label or an edit of one, which is taken up by saving it.</summary>
public sealed record LabelSuggestion
{
    /// <summary>The label as it would be, without an identifier when it is new.</summary>
    public required Label Label { get; init; }

    /// <summary>The label as it is, or null when the suggestion is a new one.</summary>
    public Label? Replaces { get; init; }

    /// <summary>Why it is suggested.</summary>
    public string Reason { get; init; } = "";
}
