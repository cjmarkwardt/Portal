namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Changes of some states, shown together and asked for a page at a time.
/// </summary>
public sealed record ChangeGroup
{
    /// <summary>The states, or none for all.</summary>
    public IReadOnlyList<ChangeState> States { get; init; } = [];

    /// <summary>How many of the newest to give, or null for all.</summary>
    public int? Take { get; init; }
}
