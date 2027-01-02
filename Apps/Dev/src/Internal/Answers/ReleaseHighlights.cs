namespace Markwardt.Portal.Dev;

/// <summary>What the AI says is new in a release.</summary>
internal sealed record ReleaseHighlights
{
    /// <summary>What is new.</summary>
    [Description("What is new, one short sentence each, without a bullet in front.")]
    public required IReadOnlyList<string> Highlights { get; init; }
}
