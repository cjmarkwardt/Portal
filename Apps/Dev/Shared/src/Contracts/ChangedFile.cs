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

    /// <summary>What its difference is of, which is another once the change alters it otherwise.</summary>
    public string Version { get; init; } = "";

    /// <summary>Whether it is binary.</summary>
    public bool IsBinary { get; init; } = false;
}
