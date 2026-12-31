namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// A ref of a <see cref="GitView" />: the name a client sees and where it points, set one of LineId, ChangeId and
/// Commit. One whose line, change or commit the repository does not have is left out.
/// </summary>
public sealed record GitRef
{
    /// <summary>The full name, under <c>refs/heads/</c> or <c>refs/tags/</c>.</summary>
    public required string Name { get; init; }

    /// <summary>The line whose newest commit it is.</summary>
    public string? LineId { get; init; }

    /// <summary>The change whose checkpoint it is.</summary>
    public string? ChangeId { get; init; }

    /// <summary>The commit.</summary>
    public string? Commit { get; init; }
}
