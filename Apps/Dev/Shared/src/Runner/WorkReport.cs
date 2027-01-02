namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What ended work said of itself, as far as it was asked to.
/// </summary>
public sealed record WorkReport
{
    /// <summary>Why it rejects the change it was to merge, or null when it does not.</summary>
    public string? Rejection { get; init; }

    /// <summary>The change's title.</summary>
    public string? Title { get; init; }

    /// <summary>The names of the change's labels, or null when it chose none.</summary>
    public IReadOnlyList<string>? Labels { get; init; }

    /// <summary>The kind of line the change belongs on, or null for the one it is on.</summary>
    public string? Line { get; init; }
}
