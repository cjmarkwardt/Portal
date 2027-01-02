namespace Markwardt.Portal.Dev;

/// <summary>A label the AI suggests to add or edit.</summary>
internal sealed record AdvisedLabel
{
    /// <summary>The label to edit.</summary>
    [Description("The current name of the label to edit, or null for a new one.")]
    public string? Edits { get; init; }

    /// <summary>The name.</summary>
    [Description("The name it is to have, a word or two.")]
    public required string Name { get; init; }

    /// <summary>The color.</summary>
    [Description("The color it is to have, as #rrggbb.")]
    public required string Color { get; init; }

    /// <summary>Why.</summary>
    [Description("Why, in one short sentence.")]
    public required string Reason { get; init; }
}
