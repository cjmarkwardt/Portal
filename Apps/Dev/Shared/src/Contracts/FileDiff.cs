namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What a change altered in one file.
/// </summary>
public sealed record FileDiff
{
    /// <summary>The <see cref="ChangedFile.Version" /> it is of, empty when the change does not alter the file.</summary>
    public string Version { get; init; } = "";

    /// <summary>The unified diff, or null when binary or too big.</summary>
    public string? Text { get; init; }
}
