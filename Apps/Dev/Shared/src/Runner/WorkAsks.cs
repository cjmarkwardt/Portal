namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What work is to say of itself when it ends, besides how it ended and a summary.
/// </summary>
public sealed record WorkAsks
{
    /// <summary>Whether it may reject the change it merges.</summary>
    public bool MayReject { get; init; } = false;

    /// <summary>The names of the labels it chooses from, none when it chooses none.</summary>
    public IReadOnlyList<string> Labels { get; init; } = [];

    /// <summary>The kinds of line the change may turn out to belong on, such as <c>major</c>, none when that is not asked.</summary>
    public IReadOnlyList<string> Lines { get; init; } = [];
}
