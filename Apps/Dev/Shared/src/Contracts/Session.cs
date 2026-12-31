namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What the web app needs to know first.
/// </summary>
public sealed record Session
{
    /// <summary>The viewer, or null for a visitor.</summary>
    public Me? User { get; init; }

    /// <summary>Whether the viewer may create suites.</summary>
    public bool CanCreateSuites { get; init; } = false;

    /// <summary>Gets the lower role the user has taken on, if any.</summary>
    public AssumedRole? Assumed { get; init; }
}
