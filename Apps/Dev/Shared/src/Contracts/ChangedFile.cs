namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A file a change altered.
/// </summary>
public sealed record ChangedFile
{
    /// <summary>The path.</summary>
    public required string Path { get; init; }

    /// <summary>added, modified, deleted or renamed.</summary>
    public required string Status { get; init; }

    /// <summary>Lines added.</summary>
    public int Added { get; init; } = 0;

    /// <summary>Lines removed.</summary>
    public int Removed { get; init; } = 0;

    /// <summary>The unified diff, or null when binary or too big.</summary>
    public string? Diff { get; init; }

    /// <summary>Whether it is binary.</summary>
    public bool IsBinary { get; init; } = false;
}
