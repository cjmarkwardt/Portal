namespace Markwardt.Portal.Dev;

/// <summary>The title and labels the AI gives a change from its report.</summary>
internal sealed record ChangeDescription
{
    /// <summary>The title.</summary>
    [Description("The title, or null when none is asked for.")]
    public string? Title { get; init; }

    /// <summary>The names of the labels.</summary>
    [Description("The names of the labels, or null when none are asked for.")]
    public IReadOnlyList<string>? Labels { get; init; }
}
